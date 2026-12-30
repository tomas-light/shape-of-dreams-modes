using System;
using System.Collections.Generic;
using System.Globalization;
using ShapeOfDreamsMods;

namespace EffectBreakdown
{
    // Only the boss and hunter bonuses are tied to a specific enemy type. Other
    // target conditions are independent examples, never assumed to be active together.
    internal sealed class EffectVariants
    {
        internal readonly List<EffectModifier> Normal;
        internal readonly List<EffectModifier> Boss = new List<EffectModifier>();
        internal readonly List<EffectModifier> Empowered = new List<EffectModifier>();
        internal readonly List<(string Condition, EffectModifier Modifier)> Conditional =
            new List<(string, EffectModifier)>();
        internal EffectModifier? Predation;
        internal (string LabelKey, EffectModifier Modifier)? ColdHit;
        internal (EffectModifier Modifier, bool Ready)? FirstHit;
        internal EffectModifier? Recharging;

        internal EffectVariants(List<EffectModifier> normal) => Normal = normal;

        internal readonly struct Scenario
        {
            internal readonly string Cast;
            internal readonly string Condition;
            internal readonly List<EffectModifier> Common;
            internal readonly List<EffectModifier> Boss;
            internal readonly List<EffectModifier> Hunter;

            internal Scenario(EffectVariants effects, List<EffectModifier> common, string cast = null,
                string condition = null)
            {
                Cast = cast;
                Condition = condition;
                Common = common;
                Boss = Hunter = null;
                if (condition != null)
                    return;
                if (effects.Boss.Count > 0)
                {
                    Boss = new List<EffectModifier>(common);
                    Boss.AddRange(effects.Boss);
                    if (effects.Predation.HasValue)
                        Boss.Add(effects.Predation.Value);
                }
                if (effects.Predation.HasValue)
                    Hunter = new List<EffectModifier>(common) { effects.Predation.Value };
            }
        }

        internal IEnumerable<Scenario> Scenarios()
        {
            yield return new Scenario(this, Normal);
            foreach (var (condition, modifier) in Conditional)
                yield return new Scenario(this, new List<EffectModifier>(Normal) { modifier }, condition: condition);

            if (Empowered.Count == 0 && !FirstHit.HasValue && !Recharging.HasValue)
                yield break;

            var cast = new List<EffectModifier>(Normal);
            cast.AddRange(Empowered);
            if (Empowered.Count > 0)
            {
                yield return new Scenario(this, cast, "EmpoweredCast");
                foreach (var (condition, modifier) in Conditional)
                    yield return new Scenario(this, new List<EffectModifier>(cast) { modifier }, "EmpoweredCast", condition);
            }

            if (FirstHit.HasValue && FirstHit.Value.Ready)
                yield return new Scenario(this, new List<EffectModifier>(cast) { FirstHit.Value.Modifier }, "EmpoweredFirstHit");

            if (Recharging.HasValue)
            {
                cast = new List<EffectModifier>(cast) { Recharging.Value };
                yield return new Scenario(this, cast, "AfterRecharge");
            }
            if (FirstHit.HasValue && (!FirstHit.Value.Ready || Recharging.HasValue))
                yield return new Scenario(this, new List<EffectModifier>(cast) { FirstHit.Value.Modifier }, "FirstAfterRecharge");
        }

        internal IEnumerable<(string Label, List<EffectModifier> Modifiers)> Rows(
            string label, string form, CultureInfo culture)
        {
            foreach (var scenario in Scenarios())
            {
                string Title(string target)
                {
                    string title = target + form;
                    if (scenario.Condition != null)
                        title += " · " + scenario.Condition;
                    if (scenario.Cast == "FirstAfterRecharge")
                        return TooltipText.Format(culture, "AfterRecharge",
                            TooltipText.Format(culture, "EmpoweredFirstHit", target + form));
                    return scenario.Cast == null ? title : TooltipText.Format(culture, scenario.Cast, title);
                }

                if (scenario.Common.Count > 0)
                    yield return (Title(label), scenario.Common);
                if (ColdHit.HasValue)
                    yield return (Title(TooltipText.Get(culture, ColdHit.Value.LabelKey)),
                        new List<EffectModifier>(scenario.Common) { ColdHit.Value.Modifier });
                if (scenario.Boss != null)
                    yield return (Title(TooltipText.Format(culture, "AgainstBoss", label)), scenario.Boss);
                if (scenario.Hunter != null)
                    yield return (Title(TooltipText.Format(culture,
                        Boss.Count > 0 ? "AgainstHunter" : "BossOrHunter", label)), scenario.Hunter);
            }
        }

        // Blood retains 10 quality and sacrifices up to 80 per trigger.
        internal static float BloodHealFactor(int quality, int sacrificedQuality) =>
            sacrificedQuality > 0 ? Math.Max(0, Math.Min(80, quality - 10)) / (float)sacrificedQuality : 0f;

        // The cast gate checks the exact threshold. The effect itself allows
        // two more percentage points of health at the time it is created.
        internal static bool TheoryEmpowered(float health, float threshold, bool requiresLowHealth) =>
            requiresLowHealth || health - 0.02f < threshold;

        internal static float ClawAmp(float health, float threshold, float maxAmp) =>
            maxAmp * Math.Min(1f, Math.Max(0f, (1f - health) / (1f - threshold)));

        // Crucible synchronizes a rounded percentage. A stack is worth at least 2%.
        internal static float CrucibleAmp(int displayedPercent, float perStack, float maxAmp)
        {
            if (displayedPercent <= 0 || perStack <= 0f)
                return 0f;
            return Math.Min(maxAmp, (float)Math.Round(displayedPercent / (100f * perStack)) * perStack);
        }

        // The game spends a randomly rounded amount before evaluating hits.
        internal static float GoldAmp(float gold, float spentRatio, float ampPerHundred)
        {
            float remaining = Math.Max(0f, gold - Math.Max(1f, gold * spentRatio));
            return remaining * 0.01f * ampPerHundred;
        }
    }
}
