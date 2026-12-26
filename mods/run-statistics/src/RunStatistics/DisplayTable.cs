using System;
using System.Globalization;
using ShapeOfDreamsMods;

namespace RunStatistics
{
    internal enum StatsTab { Overview, Shields, Loot }

    internal static class StatsText
    {
        internal static string Get(string language, string key) =>
            TooltipText.Get(TooltipText.GetCulture(language), key);

        internal static string Hero(string language, string localizedHero, int level)
        {
            var culture = TooltipText.GetCulture(language);
            var name = string.IsNullOrWhiteSpace(localizedHero) ? null : localizedHero;
            if (level <= 0)
                return name ?? "—";
            var rank = TooltipText.Format(culture, "Level", level);
            return name == null ? rank : name + " · " + rank;
        }
    }

    internal struct StatsCell
    {
        internal string Text, Rate;
        internal bool Best, Unavailable;
    }

    internal sealed class StatsRow
    {
        internal string Label;
        internal StatsCell[] Cells;
    }

    internal sealed class StatsSection
    {
        internal string Key, Title, Extra;
        internal StatsRow[] Rows;
    }

    internal sealed class StatsTable
    {
        internal StatsSection[] Sections;
        internal string Note, FinalNote;

        internal static StatsTable Build(PlayerStats[] players, StatsTab tab, string language)
        {
            var culture = TooltipText.GetCulture(language);
            string T(string key) => TooltipText.Get(culture, key);

            bool joined = Array.Exists(players, p => p.Source == StatsSource.PartialEstimate);
            bool room = Array.Exists(players, p => p.Source == StatsSource.RoomEstimate);
            bool partial = Array.Exists(players, p => p.PartialShields);
            bool missing = Array.Exists(players, p => !p.HasShields || p.Shields == null);
            bool completeShields = !missing && !partial;

            StatsRow Row(string label, Func<PlayerStats, double?> read, bool highlight = false,
                Func<PlayerStats, double?> granted = null, bool clock = false)
            {
                var cells = new StatsCell[players.Length];
                double peak = 0;
                double minimum = double.PositiveInfinity;
                bool compare = highlight && !joined;
                for (int i = 0; i < cells.Length; i++)
                {
                    var value = read(players[i]);
                    if (!(value >= 0 && value < double.PositiveInfinity))
                    {
                        cells[i] = new StatsCell { Text = "—", Unavailable = true };
                        compare = false;
                        continue;
                    }

                    double rounded = Math.Round(value.Value, MidpointRounding.AwayFromZero);
                    peak = Math.Max(peak, rounded);
                    minimum = Math.Min(minimum, rounded);
                    cells[i].Text = clock
                        ? string.Format(culture, "{0}:{1:00}", (int)rounded / 60, (int)rounded % 60)
                        : rounded.ToString("N0", culture);

                    if (granted != null && completeShields)
                    {
                        double? basis = granted(players[i]);
                        if (basis > 0 && basis < double.PositiveInfinity && Math.Round(basis.Value, MidpointRounding.AwayFromZero) > 0)
                        {
                            double ratio = value.Value / basis.Value;
                            if (ratio <= 1.000001)
                                cells[i].Rate = ratio.ToString("0.#%", culture);
                        }
                    }
                }

                // Rank the numbers as displayed, so a rounding tie never shows a single winner.
                if (compare && peak > minimum)
                {
                    var highest = peak.ToString("N0", culture);
                    for (int i = 0; i < cells.Length; i++)
                        cells[i].Best = cells[i].Text == highest;
                }
                return new StatsRow { Label = T(label), Cells = cells };
            }

            StatsSection Group(string key, string title, params StatsRow[] rows) =>
                new StatsSection { Key = key, Title = T(title), Rows = rows };

            StatsSection ShieldGroup(string key, string title, Func<ShieldTotals, double> granted,
                Func<ShieldTotals, double> spent, Func<ShieldTotals, double> blocked)
            {
                double? Read(PlayerStats p, Func<ShieldTotals, double> select) =>
                    p.HasShields && p.Shields != null ? select(p.Shields) : null;
                double? Granted(PlayerStats p) => Read(p, granted);
                var section = Group(key, title,
                    Row("Granted", Granted, completeShields),
                    Row("Spent", p => Read(p, spent), granted: Granted),
                    Row("Blocked", p => Read(p, blocked), completeShields));
                if (key == "summons")
                    section.Extra = T("OwnSummons");
                return section;
            }

            StatsSection Total(string title) => ShieldGroup("shield", title,
                s => s.SelfGranted + s.AlliesGranted + s.SummonsGranted,
                s => s.SelfSpent + s.AlliesSpent + s.SummonsSpent,
                s => s.SelfBlocked + s.AlliesBlocked + s.SummonsBlocked);

            string Note()
            {
                if (joined || room)
                {
                    var source = T(joined ? "Joined" : "Room");
                    return source + " " + T(tab != StatsTab.Loot ? "NoShields" : joined ? "FirstTime" : "RoomTime");
                }
                if (missing && Array.Exists(players, p => p.Source == StatsSource.Final))
                    return T("FinalMissing");
                if (tab == StatsTab.Loot)
                    return T("LootHint");
                if (missing)
                    return T("NoShields");
                if (partial)
                    return T("Partial");
                return T(tab == StatsTab.Overview ? "OverviewHint" : "ShieldHint");
            }

            return new StatsTable
            {
                Note = Note(),
                FinalNote = missing ? T("NoShields") : partial ? T("FinalPartial") : null,
                Sections = tab switch
                {
                    StatsTab.Overview => new[]
                    {
                        Group("damage", "Damage", Row("Dealt", p => p.Damage, true),
                            Row("Hit", p => p.MaxDamage, true), Row("Taken", p => p.Received)),
                        Group("aid", "Healing", Row("Self", p => p.HealSelf, true),
                            Row("Allies", p => p.HealOthers, true)),
                        Total("Shields")
                    },
                    StatsTab.Shields => new[]
                    {
                        Total("Total"),
                        ShieldGroup("my", "Self", s => s.SelfGranted, s => s.SelfSpent, s => s.SelfBlocked),
                        ShieldGroup("allies", "Heroes", s => s.AlliesGranted, s => s.AlliesSpent, s => s.AlliesBlocked),
                        ShieldGroup("summons", "Summons", s => s.SummonsGranted, s => s.SummonsSpent, s => s.SummonsBlocked)
                    },
                    StatsTab.Loot => new[]
                    {
                        Group("time", "Combat", Row("Time",
                            p => p.Source == StatsSource.PartialEstimate ? null : p.CombatTime, clock: true),
                            Row("Knockouts", p => p.Deaths)),
                        Group("kills", "Kills", Row("Total", p => p.Kills, true),
                            Row("Bosses", p => p.BossKills), Row("Mini", p => p.MiniBossKills),
                            Row("Hunters", p => p.HunterKills)),
                        Group("coin", "Income", Row("Gold", p => p.Gold, true),
                            Row("Dust", p => p.DreamDust, true), Row("Stars", p => p.Stardust, true))
                    },
                    _ => throw new ArgumentOutOfRangeException(nameof(tab))
                }
            };
        }
    }
}
