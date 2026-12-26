using System;
using Newtonsoft.Json;

namespace RunStatistics.Tests
{
    internal static class SyncTests
    {
        internal static void Run()
        {
            PlayerRotation();
            var first = new PlayerStats
            {
                Guid = "p2", Name = "Игрок", Hero = "Hero", Damage = 42.5f,
                HasShields = true, PartialShields = true,
                Shields = new ShieldTotals
                {
                    SelfSpent = 20, AlliesBlocked = 8.25, SummonsGranted = 36, SummonsSpent = 18, SummonsBlocked = 12
                }
            };
            var second = new PlayerStats { Guid = "p1", Gold = 7 };
            var snapshot = new RunStatisticsSnapshotV1 { RunId = "A", Players = new[] { first, second } };
            var wire = JsonConvert.SerializeObject(snapshot);
            var cache = new SyncModel();
            cache.Receive(JsonConvert.DeserializeObject<RunStatisticsSnapshotV1>(wire), "A", 1);
            var rows = cache.Get("A", 2);
            if (rows == null || rows.Length != 2 || rows[0].Guid != "p2" || rows[1].Gold != 7
                || rows[0].Damage != 42.5f || !rows[0].PartialShields || rows[0].Shields.AlliesBlocked != 8.25
                || rows[0].Shields.SummonsGranted != 36 || rows[0].Shields.SummonsSpent != 18
                || rows[0].Shields.SummonsBlocked != 12
                || rows[1].HasShields || cache.IsFinal("A") || cache.Get("B", 2) != null || cache.Get("A", 6) != null)
                throw new Exception("Live statistics lost fields, player order or session isolation.");

            snapshot.Final = true;
            cache.Receive(snapshot, "B", 7);
            if (cache.IsFinal("A"))
                throw new Exception("Accepted a final result from a different run.");
            cache.Receive(snapshot, "A", 8);
            cache.Receive(new RunStatisticsSnapshotV1 { RunId = "A", Players = new[] { second } }, "A", 9);
            cache.Receive(new RunStatisticsSnapshotV1 { RunId = "A", Final = true, Players = new[] { second } }, "A", 10);
            if (cache.FinalFor("A") != snapshot || cache.FinalFor("B") != null)
                throw new Exception("Repeated WrapUp changed the frozen final snapshot or leaked it into another run.");
            if (!cache.IsFinal("A") || cache.IsFinal("B") || cache.Get("A", 1000)?.Length != 2)
                throw new Exception("A final result expired or was overwritten by a live update.");

            void Reject(params PlayerStats[] players)
            {
                if (new RunStatisticsSnapshotV1 { RunId = "A", Players = players }.IsValidFor("A"))
                    throw new Exception("Accepted malformed statistics.");
            }
            Reject();
            Reject(first, first);
            Reject(new PlayerStats { Guid = " " });
            Reject(new PlayerStats { Guid = "a", Name = new string('x', 129) });
            Reject(new PlayerStats { Guid = "a", Damage = float.NaN });
            Reject(new PlayerStats { Guid = "a", Gold = -1 });
            Reject(new PlayerStats { Guid = "a", HasShields = true });
            Reject(new PlayerStats { Guid = "a", PartialShields = true });
            first.Shields.SelfBlocked = double.PositiveInfinity;
            Reject(first);
            first.Shields = new ShieldTotals { SummonsGranted = -1 };
            Reject(first);
            first.Shields = new ShieldTotals { SummonsSpent = double.PositiveInfinity };
            Reject(first);
            first.Shields = new ShieldTotals { SummonsBlocked = double.NaN };
            Reject(first);
        }

        private static void PlayerRotation()
        {
            var cache = new SyncModel();
            var rows = Enumerable.Range(1, 25).Select(i => new PlayerStats
            {
                Guid = i.ToString(), HasShields = true, Shields = new ShieldTotals { SummonsGranted = i }
            }).ToArray();
            var live = new RunStatisticsSnapshotV1 { RunId = "A", Players = rows.Take(13).ToArray() };
            foreach (var part in live.Parts())
                cache.Receive(part, "A", 0);
            if (cache.Get("A", 1)?.Length != 13)
                throw new Exception("Lost statistics after the thirteenth unique player.");

            var final = new RunStatisticsSnapshotV1 { RunId = "A", Final = true, Players = rows };
            var parts = final.Parts().ToArray();
            cache.Receive(parts[0], "A", 1);
            cache.Receive(parts[2], "A", 1);
            if (cache.IsFinal("A") || cache.Get("A", 1)?.Length != 13)
                throw new Exception("Incomplete result replaced the previous snapshot.");
            foreach (var part in parts)
            {
                var json = JsonConvert.SerializeObject(part);
                cache.Receive(JsonConvert.DeserializeObject<RunStatisticsSnapshotV1>(json), "A", 2);
            }
            var received = cache.FinalFor("A")?.Players;
            if (received == null || !received.Select(p => p.Guid).SequenceEqual(rows.Select(p => p.Guid))
                || received[24].Shields.SummonsGranted != 25)
                throw new Exception("Lost historical players or their summon shields in the final result.");

            var solo = new SyncModel();
            final.Players = Enumerable.Range(1, RunStatisticsSnapshotV1.MaxRows + 1)
                .Select(i => new PlayerStats { Guid = i.ToString() }).ToArray();
            solo.FreezeLocal(final);
            if (final.IsValidFor("A") || solo.FinalFor("A") != final)
                throw new Exception("The network size limit must not apply to the host's local result.");
        }
    }
}
