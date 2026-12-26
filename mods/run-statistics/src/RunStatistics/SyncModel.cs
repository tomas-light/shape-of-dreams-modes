using System;
using System.Collections.Generic;

namespace RunStatistics
{
    // Actor.CustomRpc dispatches by the short type name, including the version.
    internal sealed class RunStatisticsSnapshotV1
    {
        // Keep even fully escaped 128-character fields below Mirror's 65534-byte string limit.
        internal const int RowsPerPart = 12;
        internal const int MaxRows = 192;
        public string RunId;
        public bool Final;
        public PlayerStats[] Players;
        public int Offset;
        public bool More;

        internal IEnumerable<RunStatisticsSnapshotV1> Parts()
        {
            if (Players.Length <= RowsPerPart)
            {
                yield return this;
                yield break;
            }
            for (int start = 0; start < Players.Length; start += RowsPerPart)
            {
                var rows = new PlayerStats[Math.Min(RowsPerPart, Players.Length - start)];
                Array.Copy(Players, start, rows, 0, rows.Length);
                yield return new RunStatisticsSnapshotV1
                {
                    RunId = RunId, Final = Final, Players = rows, Offset = start, More = start + rows.Length < Players.Length
                };
            }
        }

        internal bool IsValidFor(string runId)
        {
            if (string.IsNullOrWhiteSpace(runId) || runId.Length > 128 || RunId != runId
                || Players == null || Players.Length == 0 || Players.Length > MaxRows)
                return false;

            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var p in Players)
            {
                if (string.IsNullOrWhiteSpace(p.Guid) || p.Guid.Length > 128 || !ids.Add(p.Guid)
                    || p.Name?.Length > 128 || p.Hero?.Length > 128
                    || p.Level < 0 || p.Kills < 0 || p.BossKills < 0 || p.MiniBossKills < 0
                    || p.HunterKills < 0 || p.Deaths < 0 || p.CombatTime < 0
                    || p.Gold < 0 || p.Stardust < 0 || p.DreamDust < 0
                    || !Valid(p.Damage) || !Valid(p.MaxDamage) || !Valid(p.Received)
                    || !Valid(p.HealSelf) || !Valid(p.HealOthers))
                    return false;

                var s = p.Shields;
                if (p.HasShields != (s != null) || (p.PartialShields && !p.HasShields))
                    return false;
                if (s != null && (!Valid(s.SelfGranted) || !Valid(s.SelfSpent) || !Valid(s.SelfBlocked)
                    || !Valid(s.AlliesGranted) || !Valid(s.AlliesSpent) || !Valid(s.AlliesBlocked)
                    || !Valid(s.SummonsGranted) || !Valid(s.SummonsSpent) || !Valid(s.SummonsBlocked)))
                    return false;
            }
            return true;
        }

        private static bool Valid(double value) => value >= 0 && !double.IsInfinity(value);
    }

    internal sealed class SyncModel
    {
        private RunStatisticsSnapshotV1 _snapshot;
        private RunStatisticsSnapshotV1 _pending;
        private readonly List<PlayerStats> _rows = new List<PlayerStats>();
        private float _received;

        internal void FreezeLocal(RunStatisticsSnapshotV1 snapshot)
        {
            if (snapshot.Final && !IsFinal(snapshot.RunId))
                _snapshot = snapshot;
        }

        internal void Receive(RunStatisticsSnapshotV1 snapshot, string runId, float now)
        {
            if (snapshot == null || IsFinal(runId))
                return;

            // Reliable RPCs are ordered. Each new first part replaces unfinished work,
            // and the previous full snapshot stays visible until all rows arrive.
            if (snapshot.Offset == 0)
            {
                _pending = snapshot;
                _rows.Clear();
            }
            if (_pending == null || _pending.RunId != runId || _pending.Final != snapshot.Final
                || snapshot.Offset != _rows.Count || snapshot.Players == null
                || snapshot.Players.Length > RunStatisticsSnapshotV1.RowsPerPart
                || snapshot.More && snapshot.Players.Length != RunStatisticsSnapshotV1.RowsPerPart
                || _rows.Count + snapshot.Players.Length > RunStatisticsSnapshotV1.MaxRows
                || !snapshot.IsValidFor(runId))
            {
                _pending = null;
                return;
            }
            if (snapshot.More)
            {
                _rows.AddRange(snapshot.Players);
                return;
            }
            _pending = null;
            if (snapshot.Offset > 0)
            {
                _rows.AddRange(snapshot.Players);
                snapshot = new RunStatisticsSnapshotV1 { RunId = runId, Final = snapshot.Final, Players = _rows.ToArray() };
                if (!snapshot.IsValidFor(runId))
                    return;
            }
            _snapshot = snapshot;
            _received = now;
        }

        internal bool IsFinal(string runId) => _snapshot != null && _snapshot.RunId == runId && _snapshot.Final;

        internal RunStatisticsSnapshotV1 FinalFor(string runId) => IsFinal(runId) ? _snapshot : null;

        internal PlayerStats[] Get(string runId, float now) =>
            _snapshot != null && _snapshot.RunId == runId && (_snapshot.Final || now - _received <= 4f)
                ? _snapshot.Players : null;
    }
}
