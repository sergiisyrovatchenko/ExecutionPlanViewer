using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace ExecutionPlan.Core.Diagram
{
    // Tooltip of a diagram node in Plan Explorer format, as data (drawn by DiagramTooltipWindow), built by
    // DiagramData.Tooltip. The node's warnings are not in it (DiagramData.WarningText): they are drawn after the
    // property tables, ahead of the sections
    public sealed class DiagramTooltip
    {
        // The header when it is not the node's label (a stub's); null otherwise
        public string Header { get; set; }
        public string Description { get; set; }
        // The property table: label, value (never empty)
        public TooltipPairs Props { get; } = new TooltipPairs();
        // The sections after the tables, only those with something in them
        public List<TooltipSection> Sections { get; } = new List<TooltipSection>();
        // How many sections come before the node's warnings: none for an operator, the grant and the waits for a statement
        public int WarningsAt { get; set; }
        // Labels whose values a warning rests on (PlanWarning.Evidence): marked in the property table and the sections alike
        public HashSet<string> Marked { get; } = new HashSet<string>(System.StringComparer.Ordinal);

        // A figure in a text: 1,234 / 0.0040 / 96.6%
        public static readonly Regex Figure = new Regex(@"\d[\d,]*(?:\.\d+)?%?", RegexOptions.CultureInvariant | RegexOptions.Compiled);

        // Figures of a warning's text that are marked values of this tooltip, as (start, length): marked the same way,
        // so the text and the table point at each other. Others stay plain (a node id, a threshold)
        public IReadOnlyList<KeyValuePair<int, int>> MarkedFigures(string text)
        {
            var result = new List<KeyValuePair<int, int>>();
            if (string.IsNullOrEmpty(text) || Marked.Count == 0) return result;
            var figures = new List<string>();
            foreach (var p in AllPairs())
                if (Marked.Contains(p.Key))
                    foreach (Match m in Figure.Matches(p.Value)) figures.Add(m.Value);
            foreach (Match m in Figure.Matches(text))
            {
                var figure = m.Value.TrimEnd(',');
                if (figures.Any(f => SameFigure(figure, f))) result.Add(new KeyValuePair<int, int>(m.Index, figure.Length));
            }
            return result;
        }

        // Same number in a text and a table: equal, or a whole one the table's rounds to (1,417 for 1,416.67); a percentage only matches a percentage
        public static bool SameFigure(string text, string table)
        {
            if (text == table) return true;
            if (text.EndsWith("%") != table.EndsWith("%")) return false;
            if (!double.TryParse(text.TrimEnd('%').Replace(",", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out var a)
                || !double.TryParse(table.TrimEnd('%').Replace(",", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out var b)) return false;
            return a == b || (text.IndexOf('.') < 0 && System.Math.Round(b, System.MidpointRounding.AwayFromZero) == a);
        }

        // Copy with rows and a line ahead of the property table: the compare tab's operator against its counterpart
        public DiagramTooltip Leading(IEnumerable<KeyValuePair<string, string>> rows)
        {
            var copy = new DiagramTooltip { Header = Header, Description = Description, WarningsAt = WarningsAt };
            foreach (var r in rows) copy.Props.Pair(r.Key, r.Value);
            var n = copy.Props.Count;
            copy.Props.AddRange(Props);
            if (n > 0 && Props.Count > 0) copy.Props.Breaks.Add(n);
            copy.Props.Breaks.AddRange(Props.Breaks.Select(b => b + n));
            foreach (var s in Props.Shares) copy.Props.Shares[s.Key + n] = s.Value;
            copy.Props.FocusFrom = Props.FocusFrom < 0 ? -1 : Props.FocusFrom + n;
            copy.Props.FocusTo = Props.FocusTo < 0 ? -1 : Props.FocusTo + n;
            copy.Sections.AddRange(Sections);
            copy.Marked.UnionWith(Marked);
            return copy;
        }

        // Every key/value row of the tooltip: the property table, the key/value sections
        public IEnumerable<KeyValuePair<string, string>> AllPairs() =>
            Props.Concat(Sections.Where(s => s.Pairs != null).SelectMany(s => s.Pairs));

        // Section of T-SQL lines (TooltipSection.Code); nothing when all are empty
        public void Section(string title, IEnumerable<string> lines)
        {
            if (lines == null) return;
            List<string> kept = null;
            foreach (var l in lines)
                if (!string.IsNullOrEmpty(l)) (kept ?? (kept = new List<string>())).Add(l);
            if (kept != null) Sections.Add(new TooltipSection(title, kept, null, code: true));
        }
    }

    // A section of a tooltip: a title (null: none is drawn) and either lines or a key/value table
    public sealed class TooltipSection
    {
        public TooltipSection(string title, IReadOnlyList<string> lines, IReadOnlyList<KeyValuePair<string, string>> pairs, bool code = false)
        {
            Title = title; Lines = lines; Pairs = pairs; Code = code;
        }

        public string Title { get; }
        // The lines; null for a table
        public IReadOnlyList<string> Lines { get; }
        // The table; null for lines
        public IReadOnlyList<KeyValuePair<string, string>> Pairs { get; }
        // The lines are T-SQL: the native tooltip colours them like the statement text panel
        public bool Code { get; }
    }

    // Label / value rows; a value that is null or empty is left out, the way the tooltip never shows an empty row
    public sealed class TooltipPairs : List<KeyValuePair<string, string>>
    {
        // The rows a line is drawn above (their indexes): between the groups of the property table
        public List<int> Breaks { get; } = new List<int>();
        // Share of a row (by its index) and what it is of: written after the value in a column of its own and drawn as a bar
        public Dictionary<int, KeyValuePair<double, ShareKind>> Shares { get; } = new Dictionary<int, KeyValuePair<double, ShareKind>>();
        // Rows the eye goes to, from and to (exclusive; -1: none): the Actual group, else Estimated. The tooltip opens with them level with the node
        public int FocusFrom { get; internal set; } = -1;
        public int FocusTo { get; internal set; } = -1;

        // A line before the next row (none at the top, none twice)
        public void Break()
        {
            if (Count > 0 && (Breaks.Count == 0 || Breaks[Breaks.Count - 1] != Count)) Breaks.Add(Count);
        }

        public void Pair(string key, string value)
        {
            if (!string.IsNullOrEmpty(value)) Add(new KeyValuePair<string, string>(key, value));
        }

        // A row with its share (none without one)
        public void Pair(string key, string value, double? share, ShareKind kind)
        {
            var at = Count;
            Pair(key, value);
            if (Count > at && share.HasValue) Shares[at] = new KeyValuePair<double, ShareKind>(share.Value, kind);
        }
    }
}
