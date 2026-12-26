using System;
using System.Text.Json;

namespace RunStatistics.Tests;

internal static class ShieldTests
{
    internal static void Run()
    {
        CountsGrantsAndHitsSeparately();
        CreditsEachAuthor();
        SeparatesSummonsFromHeroes();
        RestoresOuterHitAfterNestedDamage();
        IgnoresDecayExpiryAndOverflow();
        RestoresHistoryWithoutRegranting();
        RejectsInvalidValues();
    }

    private static void SeparatesSummonsFromHeroes()
    {
        var history = new ShieldHistory();
        history.Register("a", "a", 20, false, summon: true).Absorb(10, 2);
        var allySummon = history.Register("a", "b", 30, false, summon: true);
        allySummon.Grant(30, 40);
        allySummon.Absorb(15, 1);
        var totals = history.Players["a"];
        Equal(60, totals.SummonsGranted);
        Equal(25, totals.SummonsSpent);
        Equal(20, totals.SummonsBlocked);
        Equal(0, totals.SelfGranted);
        Equal(0, totals.AlliesGranted);
        Equal(0, totals.SelfSpent);
        Equal(0, totals.AlliesSpent);
        Equal(1, history.Players.Count);
    }

    private static void RestoresOuterHitAfterNestedDamage()
    {
        var hit = new ShieldHitContext();
        var actor = new object();
        var target = new object();
        var other = new object();
        hit.Process(actor, target, 7, false, false);
        Equal(0, hit.Multiplier(actor, target));

        var empty = hit.Begin(actor, target);
        hit.Process(actor, target, 2, false, false);
        hit.Process(other, target, 3, false, false);
        hit.Process(actor, other, 4, false, false);
        Equal(0, hit.Multiplier(other, target));
        Equal(0, hit.Multiplier(actor, other));
        Equal(2, hit.Multiplier(actor, target));

        var outer = hit.Begin(actor, target);
        Equal(0, hit.Multiplier(actor, target));
        hit.Process(actor, target, 0.5f, false, false);
        Equal(0.5, hit.Multiplier(actor, target));
        foreach (var flags in new[] { (true, false), (false, true), (true, true) })
        {
            var inner = hit.Begin(actor, target);
            hit.Process(actor, target, 5, flags.Item1, flags.Item2);
            Equal(0, hit.Multiplier(actor, target));
            hit.End(inner);
            Equal(0.5, hit.Multiplier(actor, target));
        }
        hit.End(outer);
        Equal(2, hit.Multiplier(actor, target));
        hit.End(empty);
        Equal(0, hit.Multiplier(actor, target));
    }

    private static void CountsGrantsAndHitsSeparately()
    {
        var history = new ShieldHistory();
        var self = history.Register("a", "a", 100_000, false);
        self.Grant(100_000, 60_000);
        self.Absorb(40_000, 1);
        self.Grant(60_000, 0); // expiry
        var totals = history.Players["a"];
        Equal(100_000, totals.SelfGranted);
        Equal(40_000, totals.SelfSpent);
        Equal(40_000, totals.SelfBlocked);
        Equal(0, totals.AlliesGranted);
    }

    private static void CreditsEachAuthor()
    {
        var history = new ShieldHistory();
        var own = history.Register("a", "a", 60, false);
        var ally = history.Register("b", "a", 30, false);
        // One 25-damage hit with a 2x multiplier breaks B's shield first.
        ally.Absorb(30, 2);
        own.Absorb(20, 2);
        var a = history.Players["a"];
        var b = history.Players["b"];
        Equal(60, a.SelfGranted);
        Equal(20, a.SelfSpent);
        Equal(10, a.SelfBlocked);
        Equal(30, b.AlliesGranted);
        Equal(30, b.AlliesSpent);
        Equal(15, b.AlliesBlocked);
        Equal(0, a.AlliesSpent);
        Equal(0, b.SelfSpent);
    }

    private static void IgnoresDecayExpiryAndOverflow()
    {
        var history = new ShieldHistory();
        var shield = history.Register("a", "a", 0, false);
        shield.Grant(0, 90);
        shield.Grant(90, 120, 100);
        shield.Grant(120, 100);
        shield.Grant(100, 100);
        shield.Grant(100, 80);
        shield.Grant(80, 95);
        shield.Grant(95, 0);
        Equal(115, history.Players["a"].SelfGranted);
        Equal(0, history.Players["a"].SelfSpent);
    }

    private static void RestoresHistoryWithoutRegranting()
    {
        var history = new ShieldHistory { Partial = true };
        history.Register("a", "a", 100, false).Absorb(20, 1);
        var options = new JsonSerializerOptions { IncludeFields = true };
        var loaded = JsonSerializer.Deserialize<ShieldHistory>(JsonSerializer.Serialize(history, options), options);
        if (!loaded.Partial)
            throw new Exception("Lost partial history marker");
        var mist = loaded.Register("a", "a", 80, true);
        mist.Grant(80, 90);
        mist.Absorb(15, 0.5f);
        Equal(110, loaded.Players["a"].SelfGranted);
        Equal(35, loaded.Players["a"].SelfSpent);
        Equal(50, loaded.Players["a"].SelfBlocked);
        Equal(0, new ShieldHistory().Players.Count);
    }

    private static void RejectsInvalidValues()
    {
        var history = new ShieldHistory();
        history.Register(null, "a", 10, false);
        history.Register("a", "", 20, false);
        Equal(0, history.Players.Count);
        var shield = history.Register("a", "a", 0, false);
        foreach (float bad in new[] { 0f, -1f, float.NaN, float.NegativeInfinity, float.PositiveInfinity })
        {
            shield.Grant(0, bad);
            shield.Absorb(1, bad);
            shield.Absorb(bad, 1);
        }
        Equal(0, history.Players["a"].SelfGranted);
        Equal(0, history.Players["a"].SelfSpent);
        Equal(0, history.Players["a"].SelfBlocked);
    }

    private static void Equal(double expected, double actual)
    {
        if (actual != expected)
            throw new Exception($"Shield statistic: expected {expected}, got {actual}");
    }
}
