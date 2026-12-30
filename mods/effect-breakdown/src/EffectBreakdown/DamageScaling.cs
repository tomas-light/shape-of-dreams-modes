using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace EffectBreakdown
{
    // Read the game's own localized coefficients. A rounded total or a stat
    // currently worth zero cannot be used to recover its scaling percentage.
    internal sealed class DamageScaling
    {
        private static readonly Regex Term = new Regex(
            @"<gradient=sv_(ad|ap|arm|ahp|critp)>([^<]+)</gradient>");
        private const string Plus = "<size=80%> + </size>";
        private readonly bool _visible;
        private readonly int _statLines;
        private readonly bool _hasBase;
        internal bool HasSeparateBonus => _visible && !_hasBase;
        internal readonly string[] Baseline;

        private DamageScaling(bool visible, List<string> terms, string constant)
        {
            _visible = visible;
            _statLines = (terms.Count + 1) / 2;
            _hasBase = constant != null;
            Baseline = Lines(terms, constant, _hasBase);
        }

        internal static DamageScaling Create(string formula, bool visible)
        {
            var terms = Read(formula, out var constant);
            return terms.Count == 0 ? null : new DamageScaling(visible, terms, constant);
        }

        internal string[] Adjusted(string formula, bool addsFlat)
        {
            string constant = null;
            var terms = _visible ? Read(formula, out constant) : null;
            return Lines(terms, constant, _hasBase || addsFlat);
        }

        private string[] Lines(List<string> terms, string constant, bool includeConstant)
        {
            var lines = new string[_statLines + (includeConstant ? 1 : 0)];
            if (!_visible)
                return lines;
            for (int i = 0; i < terms.Count && i / 2 < _statLines; i++)
                lines[i / 2] += (i % 2 == 0 ? "" : " ") + terms[i];
            if (includeConstant && constant != null)
                lines[_statLines] = constant.StartsWith("-", StringComparison.Ordinal) ? constant : "+" + constant;
            return lines;
        }

        private static List<string> Read(string formula, out string constant)
        {
            var terms = new List<string>();
            constant = null;
            if (string.IsNullOrEmpty(formula))
                return terms;
            int split = formula.IndexOf(Plus, StringComparison.Ordinal);
            if (split > 0 && split < formula.IndexOf("<gradient=", StringComparison.Ordinal))
                constant = TooltipBreakdown.CleanValue(formula.Substring(0, split));
            foreach (Match match in Term.Matches(formula))
            {
                // The next gradient with this same stat contains its contribution
                // in parentheses. The tooltip already shows the total above it.
                string coefficient = match.Groups[2].Value.Trim();
                if (coefficient.StartsWith("(", StringComparison.Ordinal))
                    continue;
                string icon = match.Groups[1].Value switch
                {
                    "ad" => "<sprite=2>",
                    "ap" => "<sprite=1>",
                    "arm" => "<sprite=7>",
                    "ahp" => "<sprite=3>",
                    "critp" => "<sprite=10>",
                    _ => ""
                };
                terms.Add(icon + TooltipBreakdown.GroupThousands(coefficient));
            }
            return terms;
        }

        internal static int DetailSize(string detail, int columnWidth)
        {
            // In the game's font the icon and percent sign together occupy
            // about three digits. Separators are about half a digit wide.
            int units = 0;
            bool tag = false;
            foreach (char c in detail)
            {
                if (c == '<')
                    tag = true;
                else if (c == '>')
                    tag = false;
                else if (!tag)
                    units += c == '%' ? 6 : char.IsDigit(c) ? 2 : 1;
            }
            int budget = columnWidth * 2 - 6;
            return units <= budget ? 66 : 66 * budget / units;
        }
    }
}
