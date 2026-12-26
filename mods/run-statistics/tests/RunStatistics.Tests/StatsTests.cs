namespace RunStatistics.Tests;

internal static class StatsTests
{
    internal static void Run()
    {
        ReadsVanillaCounters();
        CorrectsEstimatesAtRoomBoundaries();
        TracksGuestProgressByGuid();
        KeepsGuestsBetweenSnapshots();
        IncludesEventsBeforeFirstUpdate();
        MergesOnlyFinalShieldsByGuid();
    }

    private static void ReadsVanillaCounters()
    {
        var data = new DewGameResult.PlayerData
        {
            playerGuid = "id", playerProfileName = "Name", heroType = "Hero",
            level = 1, kills = 12, heroicBossKills = 3, miniBossKills = 4, hunterKills = 5,
            totalGoldIncome = 6, totalDreamDustIncome = 7, totalStardustIncome = 8,
            deaths = 9, combatTime = 10, dealtDamageToEnemies = 11.5f,
            maxDealtSingleDamageToEnemy = 12.5f, healToSelf = 13, healToOthers = 14,
            receivedDamage = 15
        };
        var row = StatsProjection.Read(data);
        if (row.Guid != "id" || row.Name != "Name" || row.Hero != "Hero" ||
            row.Level != 1 || row.Kills != 12 || row.BossKills != 3 || row.MiniBossKills != 4 ||
            row.HunterKills != 5 || row.Gold != 6 || row.DreamDust != 7 || row.Stardust != 8 ||
            row.Deaths != 9 || row.CombatTime != 10 || row.Damage != 11.5f || row.MaxDamage != 12.5f ||
            row.HealSelf != 13 || row.HealOthers != 14 || row.Received != 15 || row.HasShields)
            throw new Exception("Incorrect PlayerData mapping");
    }

    private static void CorrectsEstimatesAtRoomBoundaries()
    {
        var deltas = new GuestEstimates();
        deltas.Damage("p1", null, 3, 12);
        deltas.Damage("p1", null, 4, 0);
        deltas.Damage(null, "p2", 2, 7);
        deltas.Heal("p1", true, 6);
        deltas.Heal("p1", false, 7);
        var baseline = new PlayerStats { Guid = "p1", Damage = 10, MaxDamage = 8, HealSelf = 1 };
        var row = deltas.AddTo(baseline);
        if (row.Damage != 17 || row.MaxDamage != 15 || row.HealSelf != 7 || row.HealOthers != 7 ||
            row.Received != 0 || deltas.AddTo(baseline).Damage != 17)
            throw new Exception("Estimates double counted or discarded damage mixed into totals");
        var joined = deltas.AddTo(new PlayerStats { Guid = "p2" });
        if (joined.Source != StatsSource.PartialEstimate || joined.Received != 2 || joined.Damage != 0)
            throw new Exception("Incorrect partial result before first snapshot");

        deltas.Clear();
        var corrected = deltas.AddTo(new PlayerStats { Guid = "p1", Damage = 16, MaxDamage = 18 });
        if (corrected.Damage != 16 || corrected.MaxDamage != 18 || corrected.HealSelf != 0)
            throw new Exception("Old events survived room correction");
    }

    private static void TracksGuestProgressByGuid()
    {
        var estimates = new GuestEstimates();
        estimates.KillOrAssist("a", true, false, false);
        estimates.KillOrAssist("a", false, true, true);
        estimates.Knockout("b");
        estimates.Gold("a", 10);
        estimates.Stardust("a", 4);
        estimates.Stardust("a", 3);
        estimates.DreamDust("a", 20, 9);
        estimates.DreamDust("a", 9, 12);
        var row = estimates.AddTo(new PlayerStats { Guid = "a", Level = 5, Gold = 3, Kills = 8 });
        if (row.Level != 5 || row.Gold != 13 || row.Stardust != 7 || row.DreamDust != 3 ||
            row.Kills != 10 || row.BossKills != 1 || row.MiniBossKills != 1 || row.HunterKills != 1 ||
            row.Deaths != 0 || estimates.AddTo(new PlayerStats { Guid = "b" }).Deaths != 1)
            throw new Exception("Incorrect guest kill, knockout or income attribution");

        estimates.Clear();
        row = estimates.AddTo(row);
        if (row.Gold != 13 || row.Kills != 10 || row.Stardust != 7 || row.DreamDust != 3 ||
            estimates.AddTo(new PlayerStats { Guid = "b" }).Deaths != 0)
            throw new Exception("Guest progress counted twice after a room snapshot");
    }

    private static void IncludesEventsBeforeFirstUpdate()
    {
        var estimates = new GuestEstimates();
        var rows = new List<PlayerStats>();
        estimates.Damage("early", "victim", 12, 2);
        estimates.MergeInto(rows);
        if (rows.Count != 2 || rows[0].Guid != "early" || rows[0].Damage != 12 ||
            rows[1].Guid != "victim" || rows[1].Received != 12 || estimates.HasIdentity("early"))
            throw new Exception("Events before the first roster update were hidden");

        estimates.Remember("early", "Guest", "Hero", 4);
        estimates.Heal("early", true, 7);
        rows.Clear();
        estimates.MergeInto(rows);
        if (rows.Count != 2 || !estimates.HasIdentity("early") || rows[0].Name != "Guest" ||
            rows[0].Damage != 12 || rows[0].HealSelf != 7)
            throw new Exception("A late identity duplicated a row or lost its early events");

        estimates.Clear();
        estimates.Gold("early", 8);
        estimates.Knockout("early");
        estimates.Heal("other", false, 3);
        rows.Clear();
        estimates.MergeInto(rows);
        if (rows.Count != 2 || rows[0].Gold != 8 || rows[0].Deaths != 1 ||
            rows[1].HealOthers != 3 || estimates.HasIdentity("early"))
            throw new Exception("Events after a room correction need rows before the next Update");
    }

    private static void KeepsGuestsBetweenSnapshots()
    {
        var estimates = new GuestEstimates();
        List<PlayerStats> Capture()
        {
            var rows = new List<PlayerStats> { new() { Guid = "host", Damage = 40 } };
            estimates.MergeInto(rows);
            return rows;
        }

        estimates.Remember("host", "Host", "Hero1", 5);
        estimates.Remember("guest", "Guest", "Hero2", 2);
        estimates.Damage("guest", null, 11, 0);

        // Only the host remains connected and refreshes their identity.
        estimates.Remember("host", "Host", "Hero1", 6);
        var rows = Capture();
        if (rows.Count != 2 || rows[0].Level != 6 || rows[1].Guid != "guest" ||
            rows[1].Name != "Guest" || rows[1].Hero != "Hero2" || rows[1].Level != 2 ||
            rows[1].Damage != 11 || rows[1].Source != StatsSource.PartialEstimate)
            throw new Exception("Lost a guest who left before the first snapshot");

        estimates.Remember("guest", "Back", "Hero3", 3);
        estimates.Damage("guest", null, 4, 0);
        rows = Capture();
        if (rows.Count != 2 || rows[1].Name != "Back" || rows[1].Hero != "Hero3" ||
            rows[1].Level != 3 || rows[1].Damage != 15)
            throw new Exception("Reconnecting duplicated a guest or lost their earlier progress");

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
            estimates.Remember("guest", "Back", "Hero3", 3);
        if (GC.GetAllocatedBytesForCurrentThread() != before)
            throw new Exception("Refreshing an existing guest allocates memory");

        estimates.Clear();
        if (Capture().Count != 1)
            throw new Exception("A guest survived an authoritative correction");
    }

    private static void MergesOnlyFinalShieldsByGuid()
    {
        var row = new PlayerStats { Guid = "p2", Damage = 100, Source = StatsSource.Final };
        var other = new PlayerStats { Guid = "p1", HasShields = true, Shields = new ShieldTotals() };
        row.ApplyFinalShields(null);
        row.ApplyFinalShields([other]);
        if (row.HasShields)
            throw new Exception("Missing player inherited another player's shields");
        var history = new ShieldTotals { AlliesSpent = 5 };
        var match = new PlayerStats
        {
            Guid = "p2", HasShields = true, PartialShields = true, Shields = history.Copy(), Damage = 98
        };
        history.AlliesSpent = 20;
        row.ApplyFinalShields([other, match]);
        if (!row.HasShields || !row.PartialShields || row.Shields.AlliesSpent != 5 ||
            row.Damage != 100 || row.Source != StatsSource.Final)
            throw new Exception("Final shield snapshot overrode vanilla result or retained live counters");
    }
}
