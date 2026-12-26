using Newtonsoft.Json;

namespace RunStatistics.Tests;

internal static class DisplayTests
{
    internal static void Run()
    {
        ShieldsReachGuestAndFinal();
        EstimatesAndIncompleteData();
        RoundingAndRanks();
        Translations();
    }

    private static void ShieldsReachGuestAndFinal()
    {
        var snapshot = new RunStatisticsSnapshotV1
        {
            RunId = "run",
            Players = new[]
            {
                new PlayerStats { Guid = "a", Source = StatsSource.Host, HasShields = true, Shields = new ShieldTotals() },
                new PlayerStats
                {
                    Guid = "b", Source = StatsSource.Host, Damage = 17, HasShields = true,
                    Shields = new ShieldTotals
                    {
                        SelfGranted = 80, SelfSpent = 30, SelfBlocked = 24,
                        AlliesGranted = 100, AlliesSpent = 40, AlliesBlocked = 45,
                        SummonsGranted = 20, SummonsSpent = 10, SummonsBlocked = 8
                    }
                }
            }
        };
        var host = new SyncModel();
        var guest = new SyncModel();
        void Send()
        {
            foreach (var part in snapshot.Parts())
            {
                var wire = JsonConvert.SerializeObject(part);
                guest.Receive(JsonConvert.DeserializeObject<RunStatisticsSnapshotV1>(wire), "run", 2);
            }
        }

        void Check(PlayerStats[] players, int column)
        {
            var table = StatsTable.Build(players, StatsTab.Shields, "en-US");
            var values = table.Sections.SelectMany(s => s.Rows).Select(r => r.Cells[column]).ToArray();
            if (!values.Select(c => c.Text).SequenceEqual(new[]
                { "200", "80", "77", "80", "30", "24", "100", "40", "45", "20", "10", "8" })
                || !values.Where(c => c.Rate != null).Select(c => c.Rate).SequenceEqual(new[] { "40%", "37.5%", "40%", "50%" })
                || values.Any(c => c.Unavailable) || values.Count(c => c.Best) != 8 || table.FinalNote != null)
                throw new Exception("Shield totals, recipients or percentages changed between host and guest.");
            var overview = StatsTable.Build(players, StatsTab.Overview, "en-US");
            if (!overview.Sections[2].Rows.Select(r => r.Cells[column]).SequenceEqual(values.Take(3)))
                throw new Exception("Overview shield totals differ from recipient view.");
        }

        Send();
        Check(snapshot.Players, 1);
        var received = guest.Get("run", 3);
        for (int i = 0; i < received.Length; i++)
            received[i].Source = StatsSource.Synced;
        Check(received, 1);

        snapshot.Final = true;
        host.FreezeLocal(snapshot);
        Send();
        PlayerStats[] Final(SyncModel model) => new[] { "b", "a" }.Select(id =>
        {
            var player = StatsProjection.Read(new DewGameResult.PlayerData { playerGuid = id, dealtDamageToEnemies = 91 });
            player.Source = StatsSource.Final;
            player.ApplyFinalShields(model.FinalFor("run")?.Players);
            return player;
        }).ToArray();

        Check(Final(host), 0);
        Check(Final(guest), 0);
        var vanilla = Final(new SyncModel());
        var missing = StatsTable.Build(vanilla, StatsTab.Shields, "en-US");
        if (missing.FinalNote == null || missing.Sections.SelectMany(s => s.Rows).SelectMany(r => r.Cells)
            .Any(c => !c.Unavailable || c.Text != "—" || c.Best || c.Rate != null)
            || StatsTable.Build(vanilla, StatsTab.Overview, "en-US").Sections[0].Rows[0].Cells[0].Text != "91")
            throw new Exception("Vanilla final values or missing shield state were lost.");
    }

    private static void EstimatesAndIncompleteData()
    {
        var players = new[]
        {
            new PlayerStats { Source = StatsSource.PartialEstimate, Damage = 15, CombatTime = 70 },
            new PlayerStats { Source = StatsSource.RoomEstimate, CombatTime = 3601 }
        };
        var loot = StatsTable.Build(players, StatsTab.Loot, "en-US");
        var time = loot.Sections[0].Rows[0].Cells;
        if (!time[0].Unavailable || time[1].Text != "60:01" ||
            loot.Sections.SelectMany(s => s.Rows).Skip(1).SelectMany(r => r.Cells).Any(c => c.Unavailable))
            throw new Exception("Estimated counters should be visible except for combat time before the first room.");
        var overview = StatsTable.Build(players, StatsTab.Overview, "en-US");
        if (overview.Sections[0].Rows[0].Cells[0].Text != "15" || overview.Sections[0].Rows[0].Cells[0].Best ||
            overview.Sections[2].Rows.SelectMany(r => r.Cells).Any(c => !c.Unavailable))
            throw new Exception("Partial guest data ranked or missing shields displayed as zero.");

        players[0] = new PlayerStats { Source = StatsSource.Host, HasShields = true, PartialShields = true,
            Shields = new ShieldTotals { SelfGranted = 12, SelfSpent = 5 } };
        players[1] = new PlayerStats { Source = StatsSource.Host, HasShields = true, Shields = new ShieldTotals() };
        var partial = StatsTable.Build(players, StatsTab.Shields, "en-US");
        if (partial.FinalNote == null || partial.Sections[0].Rows[1].Cells[0].Text != "5" ||
            partial.Sections.SelectMany(s => s.Rows).SelectMany(r => r.Cells).Any(c => c.Rate != null || c.Best))
            throw new Exception("Incomplete shield history must display counters without comparisons.");
        players[0].PartialShields = false;
        var full = StatsTable.Build(players, StatsTab.Shields, "ru-RU");
        if (full.Sections[0].Rows[1].Cells[0].Rate != "41,7%" || full.Sections[0].Rows[1].Cells[1].Rate != null)
            throw new Exception("Incorrect localized percentage or division by zero.");
    }

    private static void RoundingAndRanks()
    {
        var players = new[] { 9.5f, 10.1f, 0f }.Select(d => new PlayerStats
            { Source = StatsSource.Host, Damage = d, Received = d, HealSelf = 8 }).ToArray();
        var overview = StatsTable.Build(players, StatsTab.Overview, "en-US");
        if (!overview.Sections[0].Rows[0].Cells.Select(c => c.Best).SequenceEqual(new[] { true, true, false }) ||
            overview.Sections[0].Rows[2].Cells.Any(c => c.Best) || overview.Sections[1].Rows[0].Cells.Any(c => c.Best))
            throw new Exception("Rank should respect displayed ties, equal rows and unranked counters.");
        players[1].Damage = float.NaN;
        players[2].Damage = float.PositiveInfinity;
        var cells = StatsTable.Build(players, StatsTab.Overview, "en-US").Sections[0].Rows[0].Cells;
        if (cells.Any(c => c.Best) || cells.Count(c => c.Unavailable) != 2)
            throw new Exception("Invalid numbers must not enter comparisons or text.");
    }

    private static void Translations()
    {
        using var reader = new StreamReader(typeof(StatsTable).Assembly.GetManifestResourceStream("ShapeOfDreamsMods.TooltipText.tsv"));
        var locales = reader.ReadLine().Split('\t').Skip(1).ToArray();
        if (locales.Distinct().Count() != 13 || StatsText.Hero("ru-RU", "Ласерт", 18) != "Ласерт · ур. 18"
            || StatsText.Get("zh-TW", "Shields") != "護盾" || StatsText.Get("ja-JP", "Overview") != "概要")
            throw new Exception("Statistics language catalog is incomplete.");
        while (reader.ReadLine() is { } line)
        {
            var fields = line.Split('\t');
            for (int i = 0; i < locales.Length; i++)
                if (string.IsNullOrWhiteSpace(fields[i + 1]) || StatsText.Get(locales[i], fields[0]) != fields[i + 1])
                    throw new Exception($"Missing {fields[0]} in {locales[i]}.");
        }
    }
}
