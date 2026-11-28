using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Threading;
using HarmonyLib;
using Mirror;
using Telepathy;

namespace DirectCoop
{
    [HarmonyPatch]
    internal static class TelepathyBinding
    {
        private static readonly ConditionalWeakTable<Server, BoundListener> BoundListeners = new();

        [HarmonyPatch(typeof(TelepathyTransport), nameof(TelepathyTransport.ServerStart))]
        [HarmonyTranspiler]
        private static IEnumerable<CodeInstruction> BindBeforeStarting(IEnumerable<CodeInstruction> instructions)
        {
            var original = AccessTools.Method(typeof(Server), nameof(Server.Start));
            var replacement = AccessTools.Method(typeof(TelepathyBinding), nameof(StartServer));
            return new CodeMatcher(instructions)
                .MatchStartForward(new CodeMatch(instruction => instruction.Calls(original)))
                .ThrowIfInvalid("Telepathy server startup call not found")
                .SetInstructionAndAdvance(new CodeInstruction(OpCodes.Call, replacement))
                .InstructionEnumeration();
        }

        private static bool StartServer(Server server, int port)
        {
            if (port != DirectEndpoint.Port ||
                SteamSessionSettings.Current is not { IsHost: true, Endpoint: not null } settings)
                return server.Start(port);

            // Telepathy normally binds on a worker thread and only logs a bind failure.
            // Open the selected interface here so the game's startup can catch it.
            var listener = new TcpListener(IPAddress.Parse(settings.Endpoint.Address), port);
            try
            {
                listener.Start();
                server.listener = listener;
                BoundListeners.Add(server, new BoundListener(listener));
                if (server.Start(port))
                    return true;

                throw new InvalidOperationException("The direct TCP server was already running.");
            }
            catch
            {
                BoundListeners.Remove(server);
                listener.Stop();
                server.listener = null;
                throw;
            }
        }

        [HarmonyPatch(typeof(Server), "Listen")]
        [HarmonyTranspiler]
        private static IEnumerable<CodeInstruction> UseBoundListener(IEnumerable<CodeInstruction> instructions)
        {
            var original = AccessTools.Method(typeof(TcpListener), nameof(TcpListener.Create), new[] { typeof(int) });
            var getListener = AccessTools.Method(typeof(TelepathyBinding), nameof(GetListener));
            var start = AccessTools.Method(typeof(TcpListener), nameof(TcpListener.Start), Type.EmptyTypes);
            var startListener = AccessTools.Method(typeof(TelepathyBinding), nameof(StartListener));
            return new CodeMatcher(instructions)
                .MatchStartForward(new CodeMatch(instruction => instruction.Calls(original)))
                .ThrowIfInvalid("Telepathy TCP listener factory call not found")
                .SetOperandAndAdvance(getListener)
                .Advance(-1)
                .Insert(new CodeInstruction(OpCodes.Ldarg_0))
                .MatchStartForward(new CodeMatch(instruction => instruction.Calls(start)))
                .ThrowIfInvalid("Telepathy TCP listener start call not found")
                .SetInstructionAndAdvance(new CodeInstruction(OpCodes.Call, startListener))
                .Advance(-1)
                .Insert(new CodeInstruction(OpCodes.Ldarg_0))
                .InstructionEnumeration();
        }

        private static TcpListener GetListener(int port, Server server) =>
            BoundListeners.TryGetValue(server, out var binding) ? binding.Listener : TcpListener.Create(port);

        private static void StartListener(TcpListener listener, Server server)
        {
            // A Direct listener is already open, or has been closed during shutdown.
            // The worker must not reopen it after Server.Stop().
            if (!BoundListeners.TryGetValue(server, out _))
                listener.Start();
        }

        [HarmonyPatch(typeof(Server), "Listen")]
        [HarmonyFinalizer]
        private static void ReleaseListenerAfterLoop(Server __instance) => CloseBoundListener(__instance);

        [HarmonyPatch(typeof(Server), nameof(Server.Stop))]
        [HarmonyPrefix]
        private static void ReleaseListenerIfWorkerStopped(Server __instance)
        {
            if (!__instance.Active)
                CloseBoundListener(__instance);
        }

        private static void CloseBoundListener(Server server)
        {
            if (BoundListeners.TryGetValue(server, out var binding))
                binding.Close();
        }

        private sealed class BoundListener
        {
            private int _closed;

            public BoundListener(TcpListener listener) => Listener = listener;

            public TcpListener Listener { get; }

            public void Close()
            {
                if (Interlocked.Exchange(ref _closed, 1) == 0)
                    Listener.Stop();
            }
        }
    }
}
