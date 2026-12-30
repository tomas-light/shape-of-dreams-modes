using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ShapeOfDreamsMods;

namespace EffectBreakdown
{
    // One expression is one column. Each row describes a cast, with its target
    // values evaluated separately by the game (including pre-flat multipliers).
    internal sealed class DamageBreakdown
    {
        private const string BossColor = "#ffd281";
        private const string HunterColor = "#9edaff";
        private static readonly Regex LeadingStats = new Regex(@"^(?:<sprite=\d+>)+");
        private static readonly Regex ColorTags = new Regex(@"</?color(?:=[^>]*)?>");

        private readonly string _part;
        private readonly string _stats;
        private readonly string _targets;
        private readonly string _notes;
        private sealed class Row
        {
            internal readonly string Name;
            internal readonly List<(string Total, string[] Details)> Cells;
            internal string Values;
            internal string FlatSource;
            internal int DetailLines;

            internal Row(string name, int columns)
            {
                Name = name;
                if (columns > 0)
                    Cells = new List<(string, string[])>(columns);
            }

            internal void Add((string Total, string[] Details) cell, string separator)
            {
                if (Cells == null)
                    Values += separator + cell.Total;
                else
                {
                    Cells.Add(cell);
                    DetailLines = Math.Max(DetailLines, cell.Details?.Length ?? 0);
                }
            }
        }

        private readonly List<Row> _rows = new();
        private readonly int _columns;
        private readonly bool _compare;
        internal bool HasValues => _rows.Count > 0;

        internal DamageBreakdown(EffectVariants effects, string part, string baseline, CultureInfo culture,
            Func<IReadOnlyList<EffectModifier>, (string Value, bool Penalty, string Formula)> evaluate,
            bool copied = false, DamageScaling scaling = null)
        {
            _part = part;
            baseline = TooltipBreakdown.CleanValue(baseline);
            _stats = LeadingStats.Match(baseline).Value;
            string Text(string key) => TooltipText.Get(culture, key);
            bool boss = effects.Boss.Count > 0;
            bool hunter = effects.Predation.HasValue;
            _compare = effects.Normal.Count > 0;
            if (scaling != null)
                _columns = 1 + (_compare ? 1 : 0) + (boss ? 1 : 0) + (hunter ? 1 : 0);
            string special = Text(boss ? "Boss" : "BossHunter");
            _targets = Text("Target");
            if (boss || hunter)
                _targets += " / " + Color(special, BossColor);
            if (boss && hunter)
                _targets += " / " + Color(Text("Hunter"), HunterColor);

            foreach (var scenario in effects.Scenarios())
            {
                string name = scenario.Condition ?? Text("Hit" + (scenario.Cast ?? "Normal"));
                if (scenario.Condition != null && scenario.Cast != null)
                    name = Text("Hit" + scenario.Cast) + " · " + scenario.Condition;
                bool compare = scenario.Cast == null && scenario.Condition == null && _compare;
                var common = Value(scenario.Common, null);
                if (string.IsNullOrEmpty(common.Total))
                    continue;
                var row = new Row(name, _columns);
                if (compare)
                    row.Add((StripStats(baseline), scaling?.Baseline), "");
                else if (_compare && scaling != null)
                    row.Add(default, "");
                row.Add(common, compare ? " → " : "");
                if (scaling != null && scaling.HasSeparateBonus && scenario.Common.Exists(m => m.Flat != 0f))
                    row.FlatSource = scenario.Common.Find(m => m.Flat != 0f).Name;
                if (scenario.Boss != null)
                    row.Add(Value(scenario.Boss, BossColor), " / ");
                if (scenario.Hunter != null)
                    row.Add(Value(scenario.Hunter, boss ? HunterColor : BossColor), " / ");
                _rows.Add(row);
            }

            var notes = new List<string>();
            void Note(string scope, IEnumerable<EffectModifier> modifiers)
            {
                var sources = new List<string>();
                foreach (var modifier in modifiers)
                    sources.Add(TooltipBreakdown.FormatModifier(modifier, culture));
                if (sources.Count > 0)
                    notes.Add((scope == null ? "" : scope + " · ") + string.Join(" · ", sources));
            }
            Note(null, effects.Normal);
            foreach (var (condition, modifier) in effects.Conditional)
                Note(condition, new[] { modifier });
            Note(Text("HitEmpoweredCast"), effects.Empowered);
            if (effects.Recharging.HasValue)
                Note(Text("HitAfterRecharge"), new[] { effects.Recharging.Value });
            if (effects.FirstHit.HasValue)
            {
                string source = TooltipBreakdown.FormatModifier(effects.FirstHit.Value.Modifier, culture);
                notes.Add(Text("HitEmpoweredFirstHit") + " · " + TooltipText.Format(culture, "BeforeAmplification", source));
            }
            Note(Text("Boss"), effects.Boss);
            if (hunter)
                Note(Text("BossHunter"), new[] { effects.Predation.Value });
            if (copied && (boss || hunter || effects.Conditional.Count > 0))
                notes.Add(Text("NewTargetBonus"));
            _notes = string.Join("\n", notes);

            string StripStats(string value) => value.StartsWith(_stats, StringComparison.Ordinal)
                ? value.Substring(_stats.Length) : value;

            (string Total, string[] Details) Value(List<EffectModifier> modifiers, string color)
            {
                if (modifiers.Count == 0)
                    return (StripStats(baseline), scaling?.Baseline);
                var (value, penalty, formula) = evaluate(modifiers);
                if (string.IsNullOrWhiteSpace(value))
                    return (color == null ? "" : "—", null);
                value = StripStats(TooltipBreakdown.CleanValue(value));
                return (Color(value, penalty ? "#ff6565" : color),
                    scaling?.Adjusted(formula, modifiers.Exists(m => m.Flat != 0f)));
            }
        }

        private static string Color(string value, string color) =>
            color == null ? value : $"<color={color}>{value}</color>";

        // Two effects may share a header only if the targets, conditions and
        // modifiers match. Pairing depends on the totals alone in both modes.
        private bool CanPair(DamageBreakdown other)
        {
            if (other == null || _stats != other._stats || _targets != other._targets ||
                _notes != other._notes || _rows.Count != other._rows.Count || _columns != other._columns ||
                _columns > 2 || _compare != other._compare)
                return false;
            for (int i = 0; i < _rows.Count; i++)
            {
                var row = _rows[i];
                if (row.Name != other._rows[i].Name || !Fits(row) || !Fits(other._rows[i]))
                    return false;
            }
            return true;

            static bool Fits(Row row)
            {
                if (row.Cells != null)
                    return !row.Cells.Exists(c => c.Total != null && ColorTags.Replace(c.Total, "").Length > 9);
                string plain = ColorTags.Replace(row.Values, "");
                return plain.Length <= 18 && !plain.Contains('<') && !plain.Contains('\n');
            }
        }

        internal bool Append(StringBuilder text, string label, CultureInfo culture, int index, int count,
            DamageBreakdown next)
        {
            bool pair = CanPair(next);
            string Part(DamageBreakdown column, int number) =>
                column._part ?? TooltipText.Format(culture, "EffectNumber", number);
            text.Append("<b>").Append(label);
            if (!pair && (count > 1 || _part != null))
                text.Append(" · ").Append(Part(this, index));
            text.Append("</b> ").Append(_stats);
            if (_targets != TooltipText.Get(culture, "Target"))
                text.Append("  <size=90%>").Append(_targets).Append("</size>");
            if (_columns > 0)
                AppendGrid(text, pair ? next : null, Part(this, index), pair ? Part(next, index + 1) : null);
            else if (pair)
            {
                text.Append("\n<size=90%><b><pos=32%>").Append(Part(this, index))
                    .Append("<pos=66%>").Append(Part(next, index + 1)).Append("</b>");
                for (int i = 0; i < _rows.Count; i++)
                {
                    text.Append('\n').Append(_rows[i].Name);
                    if (_rows[i].Name.Length > 16)
                        text.Append('\n');
                    text.Append("<pos=32%>").Append(_rows[i].Values)
                        .Append("<pos=66%>").Append(next._rows[i].Values);
                }
                text.Append("</size>");
            }
            else if (_rows.Count == 1)
                text.Append("  ").Append(_rows[0].Values);
            else
                foreach (var row in _rows)
                    text.Append('\n').Append(row.Name).Append("  ").Append(row.Values);
            if (_notes.Length > 0)
                text.Append("\n<size=88%><color=#b9b5ad>").Append(_notes).Append("</color></size>");
            return pair;
        }

        // Reserve the left 28% for row labels. TMP's <pos> is a left anchor,
        // so center totals and coefficients independently within each column.
        private void AppendGrid(StringBuilder text, DamageBreakdown next, string firstPart, string secondPart)
        {
            int columns = _columns * (next == null ? 1 : 2);
            int step = next == null ? Math.Min(22, 72 / columns) : 72 / columns;
            void At(int percent) => text.Append("<pos=").Append(percent).Append("%>");

            text.Append("<size=90%>");
            if (next != null)
                text.Append("\n<b><pos=33%>").Append(firstPart).Append("<pos=69%>").Append(secondPart).Append("</b>");
            for (int i = 0; i < _rows.Count; i++)
            {
                var row = _rows[i];
                var second = next?._rows[i];
                text.Append('\n').Append(row.Name);
                if (row.Name.Length > 16)
                    text.Append('\n');
                Draw(row, 0, -1);
                if (second != null)
                    Draw(second, _columns, -1);
                // Use the same small line box even with Alt released. Hiding
                // individual sprites with alpha tags can leak through TMP masks.
                int lines = Math.Max(row.DetailLines, second?.DetailLines ?? 0);
                text.Append("<size=66%><color=#b5c3d1>");
                for (int line = 0; line < lines; line++)
                {
                    text.Append("\n\u00a0");
                    if (line == lines - 1 && row.FlatSource != null && row.FlatSource.Length <= 20)
                        text.Append(row.FlatSource);
                    Draw(row, 0, line);
                    if (second != null)
                        Draw(second, _columns, line);
                }
                text.Append("</color></size>");
            }

            void Draw(Row row, int offset, int line)
            {
                var cells = row.Cells;
                for (int j = 0; j < cells.Count; j++)
                {
                    var (total, details) = cells[j];
                    if (string.IsNullOrEmpty(total))
                        continue;
                    int x = 28 + (offset + j) * step;
                    int center = x + step / 2;
                    if (line == -1)
                    {
                        if (j > 0 && cells[j - 1].Total != null)
                        {
                            bool arrow = _compare && j == 1;
                            At(x - (arrow ? 2 : 1));
                            text.Append(arrow ? "→" : "/");
                        }
                        int length = ColorTags.Replace(total, "").Length;
                        At(center - Math.Min(step / 2 - 2, (length * 3 + 2) / 4));
                        text.Append(total);
                    }
                    else if (details != null && line < details.Length && details[line] != null)
                    {
                        string detail = details[line];
                        bool twoStats = detail.Contains(" <sprite=");
                        At(center - (twoStats ? 8 : 4));
                        // With two swings and two targets a cell is just 18% of
                        // the tooltip. Keep the line box fixed when both scaling
                        // terms include a decimal and a thousands separator.
                        int size = DamageScaling.DetailSize(detail, step);
                        if (size < 66)
                            text.Append("<size=").Append(size).Append("%>").Append(detail).Append("</size>");
                        else
                            text.Append(detail);
                    }
                }
            }
            text.Append("</size>");
        }
    }
}
