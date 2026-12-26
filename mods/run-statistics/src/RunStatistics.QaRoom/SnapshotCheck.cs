using System;
using System.Collections;
using System.Reflection;
using HarmonyLib;
using Mirror;
using UnityEngine;

namespace RunStatistics.QaRoom
{
    internal enum SnapshotCase { Live, DistinctCounters, Final }

    internal sealed class SnapshotCheck
    {
        private readonly ShieldCheck _shields;
        internal bool Failed { get; private set; }

        internal SnapshotCheck(ShieldCheck shields) => _shields = shields;

        // Record failures without skipping the UI diagnostics or the normal end of the run.
        internal IEnumerator Check(SnapshotCase scenario)
        {
            string step = "RPC " + scenario;
            TestRoomMod.Log($"{step}: checking local host.");
            IEnumerator test = null;
            try
            {
                while (true)
                {
                    try
                    {
                        if (test == null)
                        {
                            var type = _shields.MainAssembly.GetType("RunStatistics.RunStatisticsSnapshotV1", true);
                            var method = GetType().GetMethod(nameof(RoundTrip), BindingFlags.Instance | BindingFlags.NonPublic);
                            test = (IEnumerator)method.MakeGenericMethod(type).Invoke(this, new object[] { scenario, step });
                        }
                        if (!test.MoveNext())
                            yield break;
                    }
                    catch (Exception error)
                    {
                        Failed = true;
                        TestRoomMod.Log($"{step} failed: {error}");
                        yield break;
                    }
                    yield return null;
                }
            }
            finally
            {
                (test as IDisposable)?.Dispose();
            }
        }

        private IEnumerator RoundTrip<T>(SnapshotCase scenario, string step) where T : class
        {
            bool final = scenario == SnapshotCase.Final;
            bool distinct = scenario == SnapshotCase.DistinctCounters;
            var actors = ActorManager.softInstance;
            var actor = actors != null ? actors.serverActor : null;
            if (!NetworkServer.activeHost || !NetworkServer.dontListen || NetworkServer.localConnection == null ||
                !NetworkServer.localConnection.isReady || actor == null || !actor.isServer ||
                actor.netIdentity.observers.Count != 1 || !actor.netIdentity.observers.ContainsKey(0))
                throw new InvalidOperationException("Expected a ready solo host as the only server actor observer.");

            string id = distinct ? Guid.NewGuid().ToString() : GameManager.softInstance.runId;
            var model = _shields.MainAssembly.GetType("RunStatistics.SyncModel", true);
            var finalFor = AccessTools.Method(model, "FinalFor");
            T sent;
            if (final)
            {
                var sync = _shields.MainAssembly.GetType("RunStatistics.Sync", true);
                var cache = AccessTools.Field(sync, "_cache").GetValue(null);
                sent = (T)finalFor.Invoke(cache, new object[] { id })
                    ?? throw new InvalidOperationException("Missing frozen production snapshot.");
            }
            else
            {
                sent = Activator.CreateInstance<T>();
                typeof(T).GetField("RunId").SetValue(sent, id);
                typeof(T).GetField("Players").SetValue(sent, distinct ? _shields.DistinctRows() : _shields.Capture());
                typeof(T).GetField("Final").SetValue(sent, false);
            }

            int calls = 0;
            T received = null;
            Action<T> callback = value => { calls++; received = value; };
            TestRoomMod.Log($"{step}: sending {typeof(T).Name} via server actor.");
            actor.CustomRpc_RegisterClientMessageHandler(callback);
            try
            {
                actor.CustomRpc_SendMessageToAllClients(sent);
                float deadline = Time.realtimeSinceStartup + 5;
                while (calls == 0 && Time.realtimeSinceStartup < deadline)
                    yield return null;
                yield return null;
            }
            finally
            {
                if (actor != null)
                    actor.CustomRpc_UnregisterClientMessageHandler(callback);
            }

            if (calls != 1 || received == null || ReferenceEquals(sent, received))
                throw new InvalidOperationException($"Expected one deserialized snapshot, callbacks={calls}.");
            TestRoomMod.Log($"{step}: received once, validating in isolated SyncModel.");
            var client = Activator.CreateInstance(model);
            AccessTools.Method(model, "Receive").Invoke(client, new object[] { received, id, Time.realtimeSinceStartup });
            var frozen = finalFor.Invoke(client, new object[] { id });
            if (final != (frozen != null))
                throw new InvalidOperationException("Unexpected final snapshot state.");
            var rows = final ? typeof(T).GetField("Players").GetValue(frozen)
                : AccessTools.Method(model, "Get").Invoke(client, new object[] { id, Time.realtimeSinceStartup });
            _shields.VerifyRows(step, (Array)rows, distinct: distinct);
        }
    }
}
