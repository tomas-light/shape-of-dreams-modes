using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using ShapeOfDreamsMods;

namespace EffectBreakdown
{
    internal readonly struct EffectModifier
    {
        internal readonly string Name;
        internal readonly float Multiplier;
        internal readonly float? Haste;
        internal readonly float Flat;
        internal readonly bool BeforeFlat;

        internal EffectModifier(string name, float multiplier, float? haste = null, float flat = 0f, bool beforeFlat = false)
        {
            Name = name;
            Multiplier = multiplier;
            Haste = haste;
            Flat = flat;
            BeforeFlat = beforeFlat;
        }
    }

    internal readonly struct TooltipRow
    {
        internal readonly string Label;
        internal readonly string Baseline;
        internal readonly string Result;
        internal readonly IReadOnlyList<string> Sources;
        internal readonly bool Penalty;
        internal readonly DamageBreakdown Damage;

        internal TooltipRow(string label, DamageBreakdown damage) : this()
        {
            Label = label;
            Damage = damage;
        }

        internal TooltipRow(string label, string baseline, string result, IReadOnlyList<string> sources, bool penalty)
        {
            Label = label;
            Baseline = baseline;
            Result = result;
            Sources = sources;
            Penalty = penalty;
            Damage = null;
        }
    }

    internal sealed class TooltipBreakdown
    {
        private const string GroupGap = "\n<line-height=55%>\n</line-height>";
        private bool _headingShown;
        private bool _hasSocket;

        internal string Socket(string description)
        {
            // Each socket is already a separate TMP block. One leading newline
            // adds a blank line only between actual (non-empty) slots.
            string text = _hasSocket ? "\n" + description : description;
            _hasSocket = true;
            return text;
        }

        private static readonly Regex ValueColors =
            new Regex(@"</?(?:color|gradient)(?:=[^>]*)?>|<sprite=5>", RegexOptions.IgnoreCase);

        // The game renders using the process culture. Normalize grouping after
        // rendering, leaving the decimal mark, percent placement and TMP tags intact.
        private static readonly Regex GroupedNumber = new Regex(
            @"<[^>]+>|[0-9]{1,3}(?:[., '’\u00a0\u202f][0-9]{3})+(?![0-9])|[0-9]{4,}");

        internal static string GroupThousands(string value) => GroupedNumber.Replace(value, match =>
        {
            if (match.Value[0] == '<')
                return match.Value;
            var digits = new StringBuilder(match.Length);
            foreach (char c in match.Value)
                if (char.IsDigit(c))
                    digits.Append(c);
            for (int i = digits.Length - 3; i > 0; i -= 3)
                digits.Insert(i, '\u00a0');
            return digits.ToString();
        });

        internal static string CleanValue(string value) => GroupThousands(ValueColors.Replace(value, "").Trim());

        internal static float Combine(IReadOnlyList<EffectModifier> modifiers)
        {
            float multiplier = 1f;
            foreach (var modifier in modifiers)
                multiplier *= modifier.Multiplier;
            return multiplier;
        }

        internal static IEnumerable<EffectModifier> HasteModifiers(IReadOnlyList<(string Name, float Points)> stars,
            Func<float, float> cooldownFactor, float otherPoints = 0f, string otherName = "")
        {
            float points = otherPoints;
            float factor = cooldownFactor(points);
            if (Math.Abs(otherPoints) > 0.000001f)
                yield return new EffectModifier(otherName, factor, otherPoints);

            foreach (var star in stars)
            {
                points += star.Points;
                float next = cooldownFactor(points);
                yield return new EffectModifier(star.Name, next / factor, star.Points);
                factor = next;
            }
        }

        internal static string FormatModifier(EffectModifier modifier, CultureInfo culture)
        {
            string name = modifier.Name;
            if (modifier.Flat != 0f)
                return name + " " + FormatSigned(modifier.Flat, culture, whole: true);
            string percent = FormatSigned(100f * (modifier.Multiplier - 1f), culture) + "%";
            if (!modifier.Haste.HasValue)
                return $"{name} {percent}";

            string points = FormatSigned(modifier.Haste.Value, culture, whole: true);
            return TooltipText.Format(culture, "HasteSource", name, points, percent);
        }

        internal static string FormatNumber(float amount, CultureInfo culture, bool whole = false) =>
            GroupThousands(amount.ToString(whole ? "0" : "0.#", culture));

        internal static string FormatSigned(float amount, CultureInfo culture, bool whole = false)
        {
            string magnitude = FormatNumber(Math.Abs(amount), culture, whole);
            return magnitude == "0" ? magnitude : (amount < 0f ? "−" : "+") + magnitude;
        }

        internal string Append(string description, List<TooltipRow> rows, CultureInfo culture,
            IReadOnlyList<string> inheritedSources = null)
        {
            bool explainHealing = inheritedSources != null && inheritedSources.Count > 0;
            if (rows.Count == 0 && !explainHealing)
                return description;

            var result = new StringBuilder(description.TrimEnd());
            if (rows.Count > 0 && !_headingShown)
            {
                result.Append("\n\n<b>").Append(TooltipText.Get(culture, "Heading")).Append("</b>");
                _headingShown = true;
            }
            var totals = new Dictionary<string, int>(StringComparer.Ordinal);
            var occurrences = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var row in rows)
            {
                totals.TryGetValue(row.Label, out int count);
                totals[row.Label] = count + 1;
            }
            for (int i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                // Only the blank line between effect groups has reduced height.
                // Keep the values, cast variants and sources together.
                result.Append(i > 0 && row.Label != rows[i - 1].Label ? GroupGap : "\n");
                occurrences.TryGetValue(row.Label, out int index);
                occurrences[row.Label] = ++index;
                if (row.Damage != null)
                {
                    var next = i + 1 < rows.Count && rows[i + 1].Label == row.Label ? rows[i + 1].Damage : null;
                    if (row.Damage.Append(result, row.Label, culture, index, totals[row.Label], next))
                    {
                        i++;
                        occurrences[row.Label]++;
                    }
                    continue;
                }
                result.Append("<b>").Append(row.Label);
                if (totals[row.Label] > 1)
                    result.Append(" · ").Append(TooltipText.Format(culture, "EffectNumber", index));
                result.Append("</b>  ")
                    .Append(CleanValue(row.Baseline)).Append(" → ");
                if (row.Penalty)
                    result.Append("<color=#ff6565>");
                result.Append(CleanValue(row.Result));
                if (row.Penalty)
                    result.Append("</color>");
                result.Append("\n<size=88%><color=#b9b5ad>")
                    .Append(string.Join(" · ", row.Sources)).Append("</color></size>");
            }
            if (explainHealing)
            {
                string sources = string.Join(", ", inheritedSources.Distinct(StringComparer.Ordinal));
                result.Append(GroupGap).Append("<color=#ff6565>")
                    .Append(TooltipText.Format(culture, "HealingAlreadyBoosted", sources)).Append("</color>");
            }
            return result.ToString();
        }
    }
}
