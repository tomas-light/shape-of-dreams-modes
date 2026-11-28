using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using Mirror;
using Mirror.FizzySteam;
using Steamworks;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DirectCoop
{
    [HarmonyPatch]
    internal static class SteamSessionPatches
    {
        private const string MemberEndpointKey = "sodDirectEndpoint";

        [HarmonyPatch(typeof(EOSManager), nameof(EOSManager.EnsureCleanEOSForJoin))]
        [HarmonyPrefix]
        private static bool SkipEosForSteamLobby(ref UniTask __result)
        {
            if (SteamSessionSettings.Current == null ||
                ManagerBase<LobbyManager>.softInstance?.service is not LobbyServiceSteam)
                return true;

            __result = UniTask.CompletedTask;
            return false;
        }

        [HarmonyPatch(typeof(DewNetworkManager), nameof(DewNetworkManager.Start))]
        [HarmonyPrefix]
        private static void PrepareSession(DewNetworkManager __instance)
        {
            var settings = SteamSessionSettings.Current;
            if (settings == null || DewNetworkManager.softInstance != __instance ||
                NetworkServer.active || NetworkClient.active)
                return;

            var lobbyManager = ManagerBase<LobbyManager>.instance;
            var steam = lobbyManager.GetComponent<LobbyServiceSteam>();
            if (lobbyManager.service != steam)
            {
                settings.PreviousService = lobbyManager.service;
                lobbyManager.SwitchService(steam);
            }

            if (settings.Endpoint != null)
            {
                UseDirectTransport(__instance);
                if (settings.IsHost)
                    __instance.maxConnections = settings.maxPlayers;
            }
            else if (__instance.TryGetComponent<FizzySteamworks>(out var fizzy))
                SetTransport(__instance, fizzy);
        }

        [HarmonyPatch(typeof(DewNetworkManager), nameof(DewNetworkManager.OnDestroy))]
        [HarmonyPostfix]
        private static void RestoreLobbyService(bool ____isThisManagerRestarting)
        {
            if (!____isThisManagerRestarting)
                RestoreLobbyService(SteamSessionSettings.Current);
        }

        private static void RestoreLobbyService(SteamSessionSettings settings)
        {
            var manager = ManagerBase<LobbyManager>.softInstance;
            if (settings?.PreviousService == null || manager == null || manager.service is not LobbyServiceSteam)
                return;

            manager.SwitchService(settings.PreviousService);
            settings.PreviousService = null;
        }

        internal static void UnloadAfterSession(Harmony patches, bool isStarting)
        {
            var settings = SteamSessionSettings.Current;
            if (settings == null || (!isStarting && SceneManager.GetActiveScene().name == "Title"))
            {
                RestoreLobbyService(settings);
                patches.UnpatchAll(patches.Id);
                return;
            }

            // A pending Steam call can resume startup. Unpatch only after the game tears down
            // the session so cancellation and authentication still cover that continuation.
            SceneManager.sceneLoaded += RestoreOnTitle;
            if (settings.Endpoint != null || !NetworkClient.isConnected)
            {
                settings.Cancelled = true;
                if (NetworkServer.active || NetworkClient.active)
                    DewNetworkManager.softInstance?.EndSession();
            }

            void RestoreOnTitle(Scene scene, LoadSceneMode mode)
            {
                if (scene.name != "Title")
                    return;

                SceneManager.sceneLoaded -= RestoreOnTitle;
                RestoreLobbyService(settings);
                patches.UnpatchAll(patches.Id);
            }
        }

        [HarmonyPatch(typeof(NetworkManager), nameof(NetworkManager.StartHost))]
        [HarmonyPrefix]
        private static void CancelHostStartup(NetworkManager __instance) => CancelStartup(__instance);

        [HarmonyPatch(typeof(NetworkManager), nameof(NetworkManager.StartClient), new Type[0])]
        [HarmonyPrefix]
        private static void CancelGuestStartup(NetworkManager __instance) => CancelStartup(__instance);

        private static void CancelStartup(NetworkManager manager)
        {
            if (manager is DewNetworkManager && SteamSessionSettings.Current?.Cancelled == true)
                throw new OperationCanceledException("Direct Co-op was unloaded while starting the lobby.");
        }

        [HarmonyPatch(typeof(LobbyServiceSteam), "HandleExternalJoinRequest")]
        [HarmonyPrefix]
        private static bool RouteSteamLobbyInvite(string address)
        {
            if (!DirectCoopMod.TryParseSteamLobby(address, out var lobby))
                return true;

            DirectCoopMod.JoinSteamLobby(lobby);
            return false;
        }

        [HarmonyPatch(typeof(LobbyServiceSteam), nameof(LobbyServiceSteam.CreateLobby), MethodType.Async)]
        [HarmonyTranspiler]
        private static IEnumerable<CodeInstruction> SelectLobbyVisibility(IEnumerable<CodeInstruction> instructions)
        {
            var original = AccessTools.Method(typeof(SteamMatchmaking), nameof(SteamMatchmaking.CreateLobby));
            var replacement = AccessTools.Method(typeof(SteamSessionPatches), nameof(CreateLobby));
            return new CodeMatcher(instructions)
                .MatchStartForward(new CodeMatch(instruction => instruction.Calls(original)))
                .ThrowIfInvalid("Steam lobby creation call not found")
                .SetOperandAndAdvance(replacement)
                .InstructionEnumeration();
        }

        private static SteamAPICall_t CreateLobby(ELobbyType type, int maxMembers) =>
            SteamMatchmaking.CreateLobby(
                SteamSessionSettings.Current is { IsHost: true, Endpoint: not null }
                    ? ELobbyType.k_ELobbyTypePrivate
                    : type,
                maxMembers);

        [HarmonyPatch(typeof(DewNetworkManager), nameof(DewNetworkManager.OnStartHost))]
        [HarmonyPostfix]
        private static void LogLobbyCapacity()
        {
            if (SteamSessionSettings.Current is not { IsHost: true, Endpoint: not null } ||
                ManagerBase<LobbyManager>.instance.service.currentLobby is not LobbyInstanceSteam lobby)
                return;

            int capacity = SteamMatchmaking.GetLobbyMemberLimit(lobby.GetCSteamId());
            Debug.Log($"[Direct Co-op] Private Steam lobby capacity: {capacity}");
        }

        [HarmonyPatch(typeof(LobbyServiceSteam), "BroadcastMessageToLobby")]
        [HarmonyPrefix]
        private static void ShareEndpoint(LobbyServiceSteam __instance, ref LobbyMessage message)
        {
            if (message.type == LobbyMessageType.GameServerAddress &&
                SteamSessionSettings.Current is { IsHost: true, Endpoint: not null } settings &&
                __instance.currentLobby is LobbyInstanceSteam lobby && lobby.isLobbyLeader)
            {
                message.payload = settings.Endpoint.ForLobby();
                CSteamID lobbyId = lobby.GetCSteamId();
                if (SteamMatchmaking.GetLobbyMemberData(lobbyId, DewSteam.steamId, MemberEndpointKey) != message.payload)
                    SteamMatchmaking.SetLobbyMemberData(lobbyId, MemberEndpointKey, message.payload);
            }
        }

        [HarmonyPatch(typeof(LobbyServiceSteam), nameof(LobbyServiceSteam.JoinGameOfCurrentLobby))]
        [HarmonyPrefix]
        private static void RestoreEndpointAfterJoining(LobbyServiceSteam __instance) => ReadOwnerEndpoint(__instance);

        [HarmonyPatch(typeof(LobbyServiceSteam), "LobbyDataUpdateCallback")]
        [HarmonyPostfix]
        private static void RestoreEndpointAfterMemberUpdate(LobbyServiceSteam __instance, LobbyDataUpdate_t param)
        {
            if (param.m_bSuccess != 0 && __instance.currentLobby is LobbyInstanceSteam lobby &&
                lobby.GetCSteamId().m_SteamID == param.m_ulSteamIDLobby)
                ReadOwnerEndpoint(__instance);
        }

        private static void ReadOwnerEndpoint(LobbyServiceSteam service)
        {
            if (SteamSessionSettings.Current is not { IsHost: false } ||
                service.currentLobby is not LobbyInstanceSteam lobby)
                return;

            CSteamID lobbyId = lobby.GetCSteamId();
            CSteamID owner = SteamMatchmaking.GetLobbyOwner(lobbyId);
            if (!owner.IsValid() || owner == DewSteam.steamId)
                return;

            string payload = SteamMatchmaking.GetLobbyMemberData(lobbyId, owner, MemberEndpointKey);
            if (DirectEndpoint.Parse(payload) != null)
                lobby.gameServerAddress = payload;
        }

        [HarmonyPatch(typeof(DewNetworkManager), nameof(DewNetworkManager.SelectClientTransport))]
        [HarmonyPrefix]
        private static bool SelectDirectTransport(DewNetworkManager __instance, LobbyInstance lobby)
        {
            var settings = SteamSessionSettings.Current;
            if (settings == null || settings.IsHost || !(lobby is LobbyInstanceSteam))
                return true;

            string payload = lobby.gameServerAddress;
            if (payload?.StartsWith(DirectEndpoint.ProtocolFamily, StringComparison.Ordinal) != true)
                return true;

            settings.Endpoint = DirectEndpoint.Parse(payload);
            if (settings.Endpoint == null)
                throw new DewException(DewExceptionType.VersionMismatch, "Direct Co-op protocol mismatch");

            settings.HostSteamId = SteamMatchmaking.GetLobbyOwner(((LobbyInstanceSteam)lobby).GetCSteamId());
            UseDirectTransport(__instance);
            __instance.networkAddress = settings.Endpoint.Address;
            Debug.Log("[Direct Co-op] Connecting via direct TCP");
            return false;
        }

        private static void UseDirectTransport(DewNetworkManager manager)
        {
            if (!manager.TryGetComponent<TelepathyTransport>(out var direct))
                direct = manager.gameObject.AddComponent<TelepathyTransport>();

            direct.Port = DirectEndpoint.Port;
            SetTransport(manager, direct);
        }

        private static void SetTransport(DewNetworkManager manager, Transport transport)
        {
            manager.transport = transport;
            Transport.active = transport;
        }

    }
}
