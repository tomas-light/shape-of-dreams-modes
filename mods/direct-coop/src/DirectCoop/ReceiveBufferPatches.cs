using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Mirror.FizzySteam;
using UnityEngine;

namespace DirectCoop
{
    [HarmonyPatch]
    internal static class ReceiveBufferPatches
    {
        private static readonly ReceiveBuffers Buffers = new ReceiveBuffers(DewNetworkStartSettings.DefaultMaxPlayers);

        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(NextClient), nameof(NextClient.ReceiveData));
            yield return AccessTools.Method(typeof(NextServer), nameof(NextServer.ReceiveData));
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var getBuffer = AccessTools.Method(typeof(ReceiveBufferPatches), nameof(ForPoll));
            var matcher = new CodeMatcher(instructions)
                .MatchStartForward(new CodeMatch(OpCodes.Newarr, typeof(IntPtr)))
                .ThrowIfInvalid("Steam receive buffer allocation not found");
            matcher.Instruction.opcode = OpCodes.Call;
            matcher.Instruction.operand = getBuffer;
            return matcher.InstructionEnumeration();
        }

        private static IntPtr[] ForPoll(int length) => SteamSessionSettings.Current == null
            ? new IntPtr[length]
            : Buffers.ForPoll(Time.frameCount, length);
    }
}
