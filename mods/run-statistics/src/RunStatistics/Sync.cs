using System;
using HarmonyLib;
using Mirror;
using UnityEngine;

namespace RunStatistics
{
    internal static class Sync
    {
        private static GameResultManager _manager;
        private static Actor _receiver;
        private static SyncModel _cache = new SyncModel();
        private static float _nextSend;

        internal static PlayerStats[] Get(string runId) => _cache.Get(runId, Time.realtimeSinceStartup);
        internal static PlayerStats[] FinalRows(string runId) => _cache.FinalFor(runId)?.Players;

        internal static void Clear()
        {
            Listen(null);
            _manager = null;
            _cache = new SyncModel();
            _nextSend = 0;
        }

        private static void Listen(Actor actor)
        {
            if (ReferenceEquals(_receiver, actor))
                return;
            if (_receiver != null)
                _receiver.CustomRpc_UnregisterClientMessageHandler<RunStatisticsSnapshotV1>(Receive);
            _receiver = actor;
            if (_receiver != null)
                _receiver.CustomRpc_RegisterClientMessageHandler<RunStatisticsSnapshotV1>(Receive);
        }

        private static void Receive(RunStatisticsSnapshotV1 snapshot)
        {
            var game = NetworkedManagerBase<GameManager>.softInstance;
            if (game != null && !NetworkServer.active)
                _cache.Receive(snapshot, game.runId, Time.realtimeSinceStartup);
        }

        internal static void Update()
        {
            var manager = NetworkClient.isConnected || NetworkServer.active
                ? NetworkedManagerBase<GameResultManager>.softInstance : null;
            Bind(manager);
            if (manager == null)
                return;

            if (!NetworkServer.active)
                Listen(ServerActor());
            else if (!NetworkServer.dontListen && Time.realtimeSinceStartup >= _nextSend)
                Publish(manager, false);
        }

        private static void Bind(GameResultManager manager)
        {
            if (ReferenceEquals(manager, _manager))
                return;
            Clear();
            _manager = manager;
        }

        private static Actor ServerActor()
        {
            var actors = NetworkedManagerBase<ActorManager>.softInstance;
            return actors != null ? actors.serverActor : null;
        }

        // WrapUp clears tracked before broadcasting the vanilla result. Send first
        // on the same reliable channel, then repeat for late RPC registrations.
        [HarmonyPatch(typeof(GameResultManager), nameof(GameResultManager.WrapUp))]
        private static class WrapUpPatch
        {
            private static void Prefix(GameResultManager __instance) => Publish(__instance, true);
        }

        private static void Publish(GameResultManager manager, bool final)
        {
            try
            {
                if (!NetworkServer.active || !manager.isServer)
                    return;
                Bind(manager);
                _nextSend = Time.realtimeSinceStartup + 1f;
                var game = NetworkedManagerBase<GameManager>.softInstance;
                if (game == null || string.IsNullOrEmpty(game.runId))
                    return;

                // Freeze once, including solo. Later shield events must not change the result.
                var snapshot = _cache.FinalFor(game.runId);
                if (snapshot == null && manager.tracked != null)
                {
                    var players = manager.tracked.players;
                    var rows = new PlayerStats[players.Count];
                    for (int i = 0; i < players.Count; i++)
                        rows[i] = StatsReader.Read(manager, players[i]);
                    snapshot = new RunStatisticsSnapshotV1 { RunId = game.runId, Final = final, Players = rows };
                    if (final)
                        _cache.FreezeLocal(snapshot);
                }
                if (NetworkServer.dontListen || snapshot == null || !snapshot.IsValidFor(game.runId))
                    return;

                var actor = ServerActor();
                if (actor != null && actor.isServer)
                    foreach (var part in snapshot.Parts())
                        actor.CustomRpc_SendMessageToAllClients(part);
            }
            catch (Exception ex)
            {
                // A mod failure must never prevent result registration or rewards.
                Debug.LogWarning("Run Statistics sync: " + ex.Message);
            }
        }
    }
}
