using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Mirror;
using UnityEngine.SceneManagement;

namespace DirectCoop
{
    [HarmonyPatch]
    internal static class LimboDecorations
    {
        private static readonly MethodInfo AddModifier = AccessTools.Method(typeof(RoomModifiers), "HandleRuntimeAddition");
        private static RoomModifiers _owner;
        private static RoomMod_Limbo_Decorator _prepared, _finished;
        private static Room _finishedRoom;

        internal static void Reset()
        {
            _owner = null;
            _prepared = _finished = null;
            _finishedRoom = null;
        }

        internal static uint SpawnForCurrentRoom()
        {
            var zone = NetworkedManagerBase<ZoneManager>.instance;
            foreach (var modifier in zone.currentNode.modifiers)
            {
                if (modifier.type != nameof(RoomMod_Limbo_Decorator)) continue;
                var owner = SingletonDewNetworkBehaviour<Room>.instance.modifiers;
                AddModifier.Invoke(owner, new object[] { modifier.id, null });
                _prepared = owner.modifierInstances.OfType<RoomMod_Limbo_Decorator>().Single(m => m.id == modifier.id);
                _owner = owner;
                CoopTrace.Event("limbo-prepare", $"actor={_prepared.netId}");
                return _prepared.netId;
            }
            return 0;
        }

        // OnRoomStartServer visits this same ID again after the combat gate opens.
        [HarmonyPrefix, HarmonyPatch(typeof(RoomModifiers), "HandleRuntimeAddition")]
        private static bool SkipPrepared(RoomModifiers __instance, int id)
        {
            if (_owner != __instance || _prepared == null || _prepared.id != id ||
                !__instance.modifierInstances.Contains(_prepared)) return true;
            _owner = null;
            _prepared = null;
            return false;
        }

        internal static bool IsFinished(uint netId) =>
            netId != 0 && _finished != null && _finished.netId == netId;

        [HarmonyPatch]
        private static class DecorationRoutine
        {
            private static MethodBase TargetMethod() => AccessTools.GetDeclaredMethods(typeof(RoomMod_Limbo_Decorator))
                .Single(m => m.Name.StartsWith("<OnCreate>", StringComparison.Ordinal) && m.ReturnType == typeof(IEnumerator));

            private static void Postfix(RoomMod_Limbo_Decorator __instance, ref IEnumerator __result)
            {
                if (SteamSessionSettings.Current != null)
                    __result = Track(__instance, __result);
            }

            private static IEnumerator Track(RoomMod_Limbo_Decorator actor, IEnumerator native)
            {
                var room = SingletonDewNetworkBehaviour<Room>.softInstance;
                // Forward each yield so the original decal finalization runs on its normal frames.
                while (native.MoveNext()) yield return native.Current;
                _finished = actor;
                _finishedRoom = room;
                CoopTrace.Event("limbo-decorated", $"actor={actor.netId}");
            }
        }

        [HarmonyPatch]
        private static class RejoinReveal
        {
            private static MethodBase TargetMethod() => AccessTools.GetDeclaredMethods(typeof(DewPlayer))
                .Single(m => m.Name.StartsWith("<TpcNotifyHeroSpawned>", StringComparison.Ordinal) && m.ReturnType == typeof(IEnumerator));

            private static void Postfix(DewPlayer __instance, ref IEnumerator __result)
            {
                if (SteamSessionSettings.Current != null && !NetworkServer.active)
                    __result = WaitForScenery(__instance, __result);
            }

            private static IEnumerator WaitForScenery(DewPlayer player, IEnumerator native)
            {
                var scene = SceneManager.GetActiveScene();
                while (player != null && NetworkClient.isConnected && !NetworkClient.isLoadingScene &&
                    SceneManager.GetActiveScene() == scene)
                {
                    var zone = NetworkedManagerBase<ZoneManager>.softInstance;
                    var room = SingletonDewNetworkBehaviour<Room>.softInstance;
                    if (room != null && zone != null && zone.currentNodeIndex >= 0 && zone.currentNodeIndex < zone.nodes.Count)
                    {
                        var node = zone.currentNode;
                        int index = node.FindModifierIndex<RoomMod_Limbo_Decorator>();
                        if (index < 0 || (_finishedRoom == room && _finished != null && _finished.id == node.modifiers[index].id))
                        {
                            yield return native;
                            yield break;
                        }
                    }
                    yield return null;
                }
            }
        }
    }
}
