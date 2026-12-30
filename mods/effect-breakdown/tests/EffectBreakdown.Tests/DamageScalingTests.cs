using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using EffectBreakdown;

internal static class DamageScalingTests
{
    private const string Icons = "<sprite=1><sprite=3>";
    private const string Plus = "<color=white><size=80%> + </size></color>";
    private static readonly CultureInfo Russian = CultureInfo.GetCultureInfo("ru-RU");

    private static string Factor(string stat, string coefficient, string value) =>
        $"<color=#fff><gradient=sv_{stat}>{coefficient}</gradient></color>" +
        $"<color=#fff><gradient=sv_{stat}> ({value})</gradient></color>";

    private static string Formula(string ap, string hp, string value) =>
        "<sprite=1>" + Factor("ap", ap, value) + Plus +
        "<color=#7cf248>Дополнительное<sprite=3></color>" + Factor("ahp", hp, "0") + "<sprite=5>";

    internal static void Run(Action<bool, string> check)
    {
        string first = Formula("813%", "31%", "333");
        var visible = DamageScaling.Create(first, true);
        var hidden = DamageScaling.Create(first, false);
        var longTerms = DamageScaling.Create(Formula("3 775,8%", "157,3%", "1548"), true).Baseline.Single();
        check(longTerms == "<sprite=1>3 775,8% <sprite=3>157,3%" &&
            DamageScaling.DetailSize(longTerms, 18) < 66 && DamageScaling.DetailSize(longTerms, 22) == 66,
            "Grouped fractional coefficients fit four columns without shrinking wider layouts.");
        check(visible.Baseline.Single() == "<sprite=1>813% <sprite=3>31%" &&
            hidden.Baseline.Single() == null, "A zero stat still has a coefficient. Hide the entire line when Alt is up.");
        var flat = visible.Adjusted("681" + Plus + Formula("2 045%", "79%", "839"), true);
        check(flat.Length == 2 && flat[0] == "<sprite=1>2 045% <sprite=3>79%" && flat[1] == "+681" &&
            hidden.Adjusted(null, true).Length == 2, "Reserve a second line for the game's post-amplification flat value.");
        check(DamageScaling.Create("40%", true) == null &&
            DamageScaling.Create("<sprite=2>" + Factor("ad", "%120", "45"), true).Baseline.Single() == "<sprite=2>%120",
            "Plain percentages remain plain. Preserve cultures that use a leading percent sign.");
        check(DamageScaling.Create("12" + Plus + Factor("ad", "30 %", "20") + Plus +
                Factor("arm", "25%", "4") + Plus + Factor("critp", "3%", "2"), true)
                .Baseline.SequenceEqual(new[] { "<sprite=2>30 % <sprite=7>25%", "<sprite=10>3%", "+12" }),
            "Place at most two stats per line and distinguish the constant term from scale factors.");

        var effects = new EffectVariants(new List<EffectModifier>())
        {
            FirstHit = (new EffectModifier("Мел", 1f, flat: 270.6f), true)
        };
        effects.Empowered.Add(new EffectModifier("Перегрузка", 2.17f));
        effects.Boss.Add(new EffectModifier("Претендент", 1.16f));
        var a = new[] { "333", "386", "723", "839", "1 310", "1 520" };
        var b = new[] { "615", "713", "1 335", "1 548", "1 922", "2 229" };
        TooltipRow Swing(bool alt, string title, string[] totals, string[] spell, string[] health)
        {
            int n = 0;
            string Details(int i) => (i < 4 ? "" : (i == 4 ? "587" : "681") + Plus)
                + Formula(spell[i] + "%", health[i] + "%", totals[i]);
            return new TooltipRow("Урон холода", new DamageBreakdown(effects, title, Icons + totals[0], Russian,
                mods => { n++; return (Icons + totals[n], false, alt ? Details(n) : null); },
                scaling: DamageScaling.Create(Details(0), alt)));
        }
        string Table(bool alt, bool both)
        {
            var rows = new List<TooltipRow> { Swing(alt, "1-й взмах", a,
                new[] { "813", "943", "1763", "2045", "1763", "2045" }, new[] { "31", "36", "68", "79", "68", "79" }) };
            if (both)
                rows.Add(Swing(alt, "2-й взмах", b, new[] { "1500", "1740", "3255", "3776", "3255", "3776" },
                    new[] { "63", "73", "136", "157", "136", "157" }));
            return new TooltipBreakdown().Append("Описание", rows, Russian);
        }
        foreach (bool both in new[] { false, true })
        {
            var compact = Table(false, both).Split('\n');
            var detailed = Table(true, both).Split('\n');
            check(compact.Length == detailed.Length && compact.SequenceEqual(Table(false, both).Split('\n')) &&
                compact.Zip(detailed).All(pair => pair.First == pair.Second || pair.First.Contains('\u00a0') &&
                    pair.Second.Contains("<pos=")), "Alt changes only reserved lines for one and two damage effects.");
            int hit = Array.FindIndex(detailed, line => line.Contains("839"));
            check(hit > 0 && compact[hit] == detailed[hit] && detailed[hit + 1].Contains("<sprite=1>2 045% <sprite=3>79%") &&
                detailed[hit + 3].Contains("2 045%") && detailed[hit + 4].Contains("+681") &&
                (!both || detailed[hit + 1].Contains("<sprite=1>3 776% <sprite=3>157%")),
                "The same totals, order and positions must survive Alt, with each respective coefficient directly below.");
            check(detailed[hit + 4].Contains("Мел") && !compact[hit + 4].Contains("Мел") &&
                detailed[hit + 4].Split("Мел").Length == 2,
                "Identify the flat source only once across the row and only when details are visible.");
        }

        var normal = new EffectVariants(new List<EffectModifier> { new EffectModifier("Источник", 2f) });
        string Single(bool alt)
        {
            var table = new DamageBreakdown(normal, null, "<sprite=2>100", Russian,
                _ => ("<sprite=2>200", false, alt ? Factor("ad", "400%", "200") : null),
                scaling: DamageScaling.Create(Factor("ad", "200%", "100"), alt));
            return new TooltipBreakdown().Append("Описание", new List<TooltipRow> { new TooltipRow("Урон", table) }, Russian);
        }
        var plain = Single(false).Split('\n');
        var details = Single(true).Split('\n');
        int adjusted = Array.FindIndex(plain, line => line.Contains('→'));
        check(adjusted >= 0 && plain[adjusted] == details[adjusted] &&
            details[adjusted + 1].Contains("<sprite=2>200%") && details[adjusted + 1].Contains("<sprite=2>400%") &&
            !plain[adjusted + 1].Contains('%'), "A single modifier keeps both the base and final scaling under their own values.");
    }
}
