using System;
using System.Collections.Generic;

namespace RunStatistics
{
    internal enum StatsSource
    {
        PartialEstimate, // Events since joining. Combat time unavailable.
        RoomEstimate,    // Last game snapshot plus local events. Combat time as of snapshot.
        Host,
        Synced,
        Final
    }

    internal struct PlayerStats
    {
        public string Guid, Name, Hero;
        public int Level, Kills, BossKills, MiniBossKills, HunterKills;
        public int Gold, DreamDust, Stardust, Deaths, CombatTime;
        public float Damage, MaxDamage, HealSelf, HealOthers, Received;
        public ShieldTotals Shields;
        public bool HasShields, PartialShields;
        public StatsSource Source;

        public void ApplyFinalShields(PlayerStats[] final)
        {
            if (final == null)
                return;

            foreach (var row in final)
            {
                if (Guid != row.Guid)
                    continue;

                Shields = row.Shields;
                HasShields = row.HasShields;
                PartialShields = row.PartialShields;
                return;
            }
        }
    }

    // Only keep the part after the last vanilla result. Synced snapshots have
    // different timing and must never become the base for these deltas.
    internal sealed class GuestEstimates
    {
        private sealed class Delta
        {
            public string Name, Hero;
            public uint HeroNetId;
            public HashSet<uint> ReplacedHeroes;
            public int Level;
            public float Damage, MaxDamage, HealSelf, HealOthers, Received;
            public int Kills, BossKills, MiniBossKills, HunterKills, Deaths;
            public int Gold, DreamDust, Stardust;
        }

        private readonly Dictionary<string, Delta> _players = new Dictionary<string, Delta>();
        private readonly List<string> _seen = new List<string>();

        public void Clear()
        {
            _players.Clear();
            _seen.Clear();
        }

        public bool HasIdentity(string guid) => _players.TryGetValue(guid, out var delta) && delta.Hero != null;

        public bool IsCurrentHero(string guid, uint netId) =>
            netId != 0 && _players.TryGetValue(guid, out var delta) && delta.HeroNetId == netId;

        public bool WasReplaced(string guid, uint netId) =>
            _players.TryGetValue(guid, out var delta) && delta.ReplacedHeroes?.Contains(netId) == true;

        // Keep the last observed identity even after the live hero has despawned.
        public void Remember(string guid, string name, string hero, int level, uint heroNetId = 0)
        {
            var delta = Get(guid);
            if (!string.IsNullOrEmpty(name))
                delta.Name = name;
            if (!string.IsNullOrEmpty(hero))
            {
                if (delta.HeroNetId != 0 && delta.HeroNetId != heroNetId)
                {
                    (delta.ReplacedHeroes ??= new HashSet<uint>()).Add(delta.HeroNetId);
                    delta.ReplacedHeroes.Remove(heroNetId);
                }
                delta.Hero = hero;
                delta.HeroNetId = heroNetId;
                delta.Level = level;
            }
        }

        public void MergeInto(List<PlayerStats> rows)
        {
            int baselineCount = rows.Count;
            for (int i = 0; i < baselineCount; i++)
                rows[i] = AddTo(rows[i]);

            foreach (var guid in _seen)
            {
                int i = 0;
                while (i < baselineCount && rows[i].Guid != guid)
                    i++;
                if (i == baselineCount)
                    rows.Add(AddTo(new PlayerStats { Guid = guid, Source = StatsSource.PartialEstimate }));
            }
        }

        private Delta Get(string guid)
        {
            if (!_players.TryGetValue(guid, out var delta))
            {
                _players.Add(guid, delta = new Delta());
                _seen.Add(guid);
            }
            return delta;
        }

        public void Damage(string attacker, string victim, float amount, float discarded)
        {
            if (!string.IsNullOrEmpty(attacker))
            {
                var delta = Get(attacker);
                delta.Damage += amount;
                delta.MaxDamage = Math.Max(delta.MaxDamage, amount + discarded);
            }
            if (!string.IsNullOrEmpty(victim))
                Get(victim).Received += amount;
        }

        public void Heal(string healer, bool self, float amount)
        {
            if (string.IsNullOrEmpty(healer))
                return;
            if (self)
                Get(healer).HealSelf += amount;
            else
                Get(healer).HealOthers += amount;
        }

        public void KillOrAssist(string guid, bool boss, bool miniBoss, bool hunter)
        {
            var delta = Get(guid);
            delta.Kills++;
            if (boss) delta.BossKills++;
            if (miniBoss) delta.MiniBossKills++;
            if (hunter) delta.HunterKills++;
        }

        public void Knockout(string guid) => Get(guid).Deaths++;
        public void Gold(string guid, int amount) => Get(guid).Gold += amount;
        public void Stardust(string guid, int amount) => Get(guid).Stardust += amount;

        public void DreamDust(string guid, int from, int to)
        {
            if (to > from)
                Get(guid).DreamDust += to - from;
        }

        public PlayerStats AddTo(PlayerStats row)
        {
            if (_players.TryGetValue(row.Guid, out var delta))
            {
                if (delta.Name != null)
                    row.Name = delta.Name;
                if (delta.Hero != null)
                {
                    row.Hero = delta.Hero;
                    row.Level = delta.Level;
                }
                row.Damage += delta.Damage;
                row.MaxDamage = Math.Max(row.MaxDamage, delta.MaxDamage);
                row.Received += delta.Received;
                row.HealSelf += delta.HealSelf;
                row.HealOthers += delta.HealOthers;
                row.Kills += delta.Kills;
                row.BossKills += delta.BossKills;
                row.MiniBossKills += delta.MiniBossKills;
                row.HunterKills += delta.HunterKills;
                row.Deaths += delta.Deaths;
                row.Gold += delta.Gold;
                row.Stardust += delta.Stardust;
                row.DreamDust += delta.DreamDust;
            }
            return row;
        }
    }
}
