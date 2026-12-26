using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace DirectCoop
{
    [HarmonyPatch]
    internal static class RoomActivation
    {
        private static Room _prepared;
        private static Action _notifyLoaded;

        internal static void Reset()
        {
            _prepared = null;
            _notifyLoaded = null;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(Room), nameof(Room.StartRoom))]
        private static bool PrepareSpawn(Room __instance, bool ____didSetupHeroSpawnPos)
        {
            if (!RoomSync.PreparingRoom) return true;
            // StartRoom normally chooses this point immediately before activating room components.
            // Preserve the same random stream and any spawn override from the room or a save.
            if (!____didSetupHeroSpawnPos)
            {
                var points = UnityEngine.Object.FindObjectsByType<Room_HeroSpawnPos>(FindObjectsSortMode.InstanceID);
                var spawn = points[__instance.GetRoomRandom(-991).Range(0, points.Length)].transform;
                __instance.OverrideHeroSpawn(Dew.GetValidAgentPosition(spawn.position), spawn.rotation);
            }
            _prepared = __instance;
            return false;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(ZoneManager), "InvokeOnRoomLoaded")]
        private static bool DeferRoomLoaded(ZoneManager __instance, EventInfoLoadRoom info)
        {
            if (!RoomSync.PreparingRoom) return true;
            _notifyLoaded = () => AccessTools.Method(typeof(ZoneManager), "InvokeOnRoomLoaded").Invoke(__instance, new object[] { info });
            return false;
        }

        internal static void StartPreparedRoom()
        {
            var room = _prepared;
            var notify = _notifyLoaded;
            Reset();
            if (room == null) throw new InvalidOperationException("Direct Co-op lost the prepared room");
            room.StartRoom();
            notify?.Invoke();
        }

        [HarmonyPatch]
        private static class LoadNodeRoutine
        {
            private static MethodBase TargetMethod()
            {
                const BindingFlags nested = BindingFlags.Public | BindingFlags.NonPublic;
                var iterator = typeof(ZoneManager).GetNestedTypes(nested)
                    .SelectMany(t => t.GetNestedTypes(nested))
                    .Single(t => t.Name.Contains("<LoadNode>") && typeof(IEnumerator).IsAssignableFrom(t));
                return AccessTools.Method(iterator, "MoveNext");
            }

            // Insert "yield return WaitAtSpawn()" just before isInRoomTransition becomes false.
            // Keeping the native coroutine suspended here preserves its cleanup and zone event order.
            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions,
                ILGenerator generator, MethodBase original)
            {
                var code = instructions.ToList();
                // After camera placement the game yields a short delay, then sends the reveal.
                int camera = code.FindIndex(i => i.Calls(AccessTools.Method(typeof(Room), nameof(Room.SyncCameraAngle))));
                var delay = AccessTools.Constructor(typeof(WaitForSeconds), new[] { typeof(float) });
                int pause = camera < 0 ? -1 : code.FindIndex(camera + 1, i => i.opcode == OpCodes.Newobj && Equals(i.operand, delay));
                if (pause < 1 || code[pause - 1].opcode != OpCodes.Ldc_R4 || !Equals(code[pause - 1].operand, 0.15f))
                    throw new InvalidOperationException("Direct Co-op could not locate the delay before revealing the room");
                code[pause].opcode = OpCodes.Call;
                code[pause].operand = AccessTools.Method(typeof(RoomSync), nameof(RoomSync.WaitBeforeReveal));
                var wait = code.Single(i => i.Calls(AccessTools.Method(typeof(Dew), nameof(Dew.WaitForClientsReadyRoutine))));
                wait.operand = AccessTools.Method(typeof(RoomSync), nameof(RoomSync.WaitForRoomClients));
                var dispatch = code.Single(i => i.opcode == OpCodes.Switch);
                var cases = (Label[])dispatch.operand;
                var setter = AccessTools.PropertySetter(typeof(ZoneManager), nameof(ZoneManager.isInRoomTransition));
                int clear = Enumerable.Range(3, code.Count - 3)
                    .Single(i => code[i].Calls(setter) && code[i - 1].LoadsConstant(0));
                if (clear < 3 || code[clear - 2].opcode != OpCodes.Ldfld || !code[clear - 3].IsLdloc())
                    throw new InvalidOperationException("Direct Co-op could not locate the end of room placement");

                var state = AccessTools.Field(original.DeclaringType, "<>1__state");
                var current = AccessTools.Field(original.DeclaringType, "<>2__current");
                Label resume = generator.DefineLabel();
                Label vanilla = generator.DefineLabel();
                dispatch.operand = cases.Concat(new[] { resume }).ToArray();
                int insert = clear - 3;
                var check = new CodeInstruction(OpCodes.Call, AccessTools.PropertyGetter(typeof(RoomSync), nameof(RoomSync.PreparingRoom)));
                check.labels.AddRange(code[insert].labels);
                code[insert].labels.Clear();
                code[insert].labels.Add(vanilla);
                code.InsertRange(insert, new[] {
                    check, new CodeInstruction(OpCodes.Brfalse, vanilla),
                    new CodeInstruction(OpCodes.Ldarg_0),
                    new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(RoomSync), nameof(RoomSync.WaitAtSpawn))),
                    new CodeInstruction(OpCodes.Stfld, current),
                    new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldc_I4, cases.Length),
                    new CodeInstruction(OpCodes.Stfld, state), new CodeInstruction(OpCodes.Ldc_I4_1),
                    new CodeInstruction(OpCodes.Ret),
                    new CodeInstruction(OpCodes.Ldarg_0).WithLabels(resume),
                    new CodeInstruction(OpCodes.Ldc_I4_M1), new CodeInstruction(OpCodes.Stfld, state)
                });
                return code;
            }
        }
    }
}
