using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using ExecutionPlan.Core.Text;

namespace ExecutionPlan.Core.Diagram
{
    // A figure of the statement's header, the host gives it its icon. No estimated cost: it is drawn above the statement's node
    public enum StatementFigureKind { Compile, Duration, Cpu, Waits, Reads }

    // One figure of a statement's header: what it is and its text ("480 ms")
    public struct StatementFigure
    {
        public StatementFigure(StatementFigureKind kind, string text) { Kind = kind; Text = text; }
        public StatementFigureKind Kind { get; }
        public string Text { get; }
    }

    // What the diagram shows besides its layout: statement headers, tooltips (Plan Explorer format), data sizes,
    // warning texts; numbers en-US whatever the culture. Every rule (thresholds, skew, cost shares) is the model's
    public static class DiagramData
    {
        #region Statements

        // Header's figures in the status bar's order and format; a missing one is left out. An estimated plan has none: only its text and missing indexes
        public static IReadOnlyList<StatementFigure> StatementFigures(PlanStatement s)
        {
            var figures = new List<StatementFigure>(5);
            if (!s.Plan.IsActual) return figures;
            void Add(StatementFigureKind kind, string text) { if (text != null) figures.Add(new StatementFigure(kind, text)); }
            Add(StatementFigureKind.Compile, Figures.Duration(s.CompileTimeMs));
            Add(StatementFigureKind.Duration, Figures.Duration(s.DurationMs));
            Add(StatementFigureKind.Cpu, Figures.Duration(s.CpuMs));
            Add(StatementFigureKind.Waits, Figures.Duration(s.TotalWaitMs));
            Add(StatementFigureKind.Reads, Figures.Count(s.TotalLogicalReads));
            return figures;
        }

        // Statement text on one line (whitespace collapsed), cut at max characters with an ellipsis; null without text
        public static string StatementLine(string text, int max)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            // One pass that stops after max characters: statement texts run to hundreds of KB, the line keeps 200. Same as Regex "\s+" -> " ", Trim, cut
            var sb = new StringBuilder(Math.Min(text.Length, max) + 1);
            var space = false; // Whitespace seen since the last character kept: one ' ' goes in front of the next one
            var i = 0;
            for (; i < text.Length && sb.Length < max; i++)
            {
                var c = text[i];
                if (char.IsWhiteSpace(c)) { space = sb.Length > 0; continue; } // Leading whitespace is dropped altogether
                if (space)
                {
                    sb.Append(' ');
                    space = false;
                    if (sb.Length == max) break; // The line ends on the collapsed space; c is the text that got cut
                }
                sb.Append(c);
            }
            // Whatever follows the max characters is text, not whitespace a Trim would take: the line was cut
            for (; i < text.Length; i++)
                if (!char.IsWhiteSpace(text[i])) return sb.Append('…').ToString();
            return sb.ToString();
        }

        // Tooltip of a statement: the Properties panel's rows (PlanProperties.Summary) in its order, a table each for grant,
        // waits, dispatcher, SET options and trace flags; warnings after the waits, then parameters and the coloured text
        public static DiagramTooltip Tooltip(PlanStatement st)
        {
            var t = new DiagramTooltip { Description = OperatorCatalog.Description(st) }; // The header is the node's label
            Rows(t, PlanProperties.Summary(st));
            t.WarningsAt = t.Sections.FindLastIndex(x => x.Title == "Memory Grant" || x.Title == "Wait Stats") + 1;
            t.Section("Parameters", string.IsNullOrEmpty(st.ParameterList) ? null : st.ParameterList.Split('\n'));
            StatementSection(t, st);
            return t;
        }

        #endregion

        #region Parts of a statement's totals

        // Status bar's figures of a plan (the application's, the SSMS extension's), left to right, a label each; those a
        // statement's header shows too (StatementFigures) are in its order and written alike. Null where the plan has none
        // (an estimated plan's duration): that label is hidden. Totals are the Overview's (PlanDocument.Totals)
        public static string[] StatusFigures(PlanDocument plan)
        {
            var t = plan.Totals;
            return new[]
            {
                Figures.Cost(t.Cost),
                t.IsActual ? "ACTUAL" : "ESTIMATED",
                Figures.Duration(t.CompileMs),
                Figures.Duration(t.DurationMs),
                Figures.Duration(t.CpuMs),
                Figures.Duration(t.UdfElapsedMs),
                Figures.Duration(t.WaitMs),
                Figures.Count(t.LogicalReads),
                t.StatementCount.ToString(CultureInfo.InvariantCulture),
                t.MissingIndexCount > 0 ? Figures.Count(t.MissingIndexCount) : null,
                t.WarningCount.ToString(CultureInfo.InvariantCulture)
            };
        }

        // Waits as the Wait Stats table (time, share, bar) for the grids' tooltip over a statement's waits or a plan's
        // summed ones; null for none
        public static DiagramTooltip WaitStats(IReadOnlyList<PlanWait> waits)
        {
            if (waits == null || waits.Count == 0) return null;
            var t = new DiagramTooltip();
            Rows(t, PlanProperties.WaitRows(waits));
            return t;
        }

        // The parts a grid's tooltip lists under a figure (Parts): the biggest ones, the rest summed in one more row
        private const int TopParts = 9;

        // Logical reads (with LOB) by table, the most read first, the rest summed; a name two databases share has its
        // database in front. The grids' tooltip over Reads; null when nothing was read
        public static DiagramTooltip ReadsByTable(IEnumerable<TableAccess> tables)
        {
            var rows = tables.Select(a => new { a.Database, a.Name, Reads = (double)((a.ActualLogicalReads ?? 0) + (a.ActualLobLogicalReads ?? 0)) }).ToList();
            var shared = new HashSet<string>(rows.GroupBy(r => r.Name).Where(g => g.Select(r => r.Database).Distinct().Count() > 1).Select(g => g.Key));
            return Parts("Reads by table", rows.Select(r => new KeyValuePair<string, double>(shared.Contains(r.Name) ? r.Database + "." + r.Name : r.Name, r.Reads)),
                v => Figures.Count((long)v), ShareKind.Reads, "tables");
        }

        // Operators' own figure (Cost, Duration, CPU) summed by kind of operator, the costliest first, the rest summed.
        // The grids' tooltip over those figures; null when there is none
        public static DiagramTooltip ByOperator(IEnumerable<PlanOperator> operators, ShareKind kind)
        {
            Func<PlanOperator, double?> figure;
            Func<double, string> format;
            switch (kind)
            {
                case ShareKind.Cost: figure = o => o.OperatorCost; format = Figures.Cost; break;
                case ShareKind.Duration: figure = o => o.ElapsedStepMs; format = v => Figures.Duration(v); break;
                case ShareKind.Cpu: figure = o => o.CpuStepMs; format = v => Figures.Duration(v); break;
                default: throw new ArgumentOutOfRangeException(nameof(kind));
            }
            var title = (kind == ShareKind.Cpu ? "CPU" : kind.ToString()) + " by operator";
            return Parts(title, operators.Select(o => new KeyValuePair<string, double>(OperatorCatalog.Label(o), figure(o) ?? 0)), format, kind, "operators");
        }

        // What a figure is made of, for the grids of statements and of plans; column: the name of the grid's field, null for
        // one with nothing to tell
        public static DiagramTooltip FigureTip(string column, IEnumerable<PlanOperator> operators, IReadOnlyList<PlanWait> waits)
        {
            switch (column)
            {
                case "SubtreeCost": case "TotalCost": return ByOperator(operators, ShareKind.Cost);
                case "DurationMs": return ByOperator(operators, ShareKind.Duration);
                case "CpuMs": return ByOperator(operators, ShareKind.Cpu);
                case "WaitMs": case "TopWait": return WaitStats(waits);
                case "LogicalReads": return ReadsByTable(TableAccess.Of(operators, TableGrouping.Table));
                default: return null;
            }
        }

        // Over a figure of the statement's header: as over its cell in the Statements grid
        public static DiagramTooltip FigureTip(PlanStatement st, StatementFigureKind kind) => FigureTip(ColumnOf(kind), st.Operators, st.Waits);

        // The Statements grid's column with the figure
        public static string ColumnOf(StatementFigureKind kind)
        {
            switch (kind)
            {
                case StatementFigureKind.Compile: return "CompileMs";
                case StatementFigureKind.Duration: return "DurationMs";
                case StatementFigureKind.Cpu: return "CpuMs";
                case StatementFigureKind.Waits: return "WaitMs";
                case StatementFigureKind.Reads: return "LogicalReads";
                default: throw new ArgumentOutOfRangeException(nameof(kind));
            }
        }

        // The same over a whole plan: the Overview's and the status bar's
        public static DiagramTooltip FigureTip(string column, PlanDocument plan) =>
            FigureTip(column, plan.Statements.SelectMany(s => s.Operators), plan.Totals.Waits);

        // Over a status bar's figure; index: its place in StatusFigures
        public static DiagramTooltip StatusFigureTip(PlanDocument plan, int index) =>
            index >= 0 && index < StatusColumns.Length ? FigureTip(StatusColumns[index], plan) : null;

        private static readonly string[] StatusColumns = { "TotalCost", null, null, "DurationMs", "CpuMs", null, "WaitMs", "LogicalReads" };

        // Table of parts summed by name: the TopParts biggest with share and bar, the rest summed ("Other 12 tables"); a single one left is shown as itself
        private static DiagramTooltip Parts(string title, IEnumerable<KeyValuePair<string, double>> parts, Func<double, string> format, ShareKind kind, string others)
        {
            var sums = new Dictionary<string, double>();
            var order = new List<string>();
            foreach (var p in parts)
            {
                if (!(p.Value > 0)) continue;
                if (!sums.ContainsKey(p.Key)) { sums[p.Key] = 0; order.Add(p.Key); }
                sums[p.Key] += p.Value;
            }
            if (sums.Count == 0) return null;
            var total = sums.Values.Sum();
            var ranked = order.OrderByDescending(k => sums[k]).ToList();
            var shown = ranked.Count > TopParts + 1 ? TopParts : ranked.Count;
            var table = new TooltipPairs();
            foreach (var k in ranked.Take(shown)) table.Pair(k, format(sums[k]), sums[k] * 100 / total, kind);
            if (shown < ranked.Count)
            {
                var rest = ranked.Skip(shown).Sum(k => sums[k]);
                table.Pair("Other " + (ranked.Count - shown) + " " + others, format(rest), rest * 100 / total, kind);
            }
            var t = new DiagramTooltip();
            t.Sections.Add(new TooltipSection(title, null, table));
            return t;
        }

        #endregion

        #region Statement text

        // Query text cut for the tooltip: statements run to hundreds of KB, the Statement text panel has it whole
        private static void StatementSection(DiagramTooltip t, PlanStatement st) =>
            t.Section("Statement", string.IsNullOrEmpty(st.StatementText) ? null : new[] { Cut(st.StatementText, TooltipStatementChars) });

        // Characters of the statement text the tooltip's Statement section keeps (the user's figure)
        private const int TooltipStatementChars = 8000;

        // The text as is when it fits max characters, else its first max with an ellipsis
        private static string Cut(string text, int max) => text.Length <= max ? text : text.Substring(0, max) + "…";

        #endregion

        #region Operators

        internal static string DataSize(PlanOperator op)
        {
            var size = op.ActualDataSize ?? op.EstimatedDataSize;
            return size > 0 ? Figures.Bytes(size.Value) : null;
        }

        #endregion

        #region Tooltip (Plan Explorer format)

        // Tooltip of an operator: description, then the Properties panel's rows (PlanProperties.Summary, Other) in its
        // order; the window draws the warnings between the property table and the sections
        public static DiagramTooltip Tooltip(PlanOperator op)
        {
            var t = new DiagramTooltip { Description = OperatorCatalog.Description(op) }; // A dozen distinct sentences; the header is the node's label
            Rows(t, PlanProperties.Summary(op).Concat(PlanProperties.Other(op, panel: false)));
            return t;
        }

        // Properties panel's rows where PlanProperty.Show puts them: property table (a line between groups), a table of
        // the group, a section (T-SQL colours) or nowhere; marked where a warning rests on them
        private static void Rows(DiagramTooltip t, IEnumerable<PlanProperty> rows)
        {
            string group = null, tableGroup = null;
            TooltipPairs table = null;
            // First and last (exclusive) row of each group: the eye goes to Actual, else Estimated
            var ranges = new Dictionary<string, KeyValuePair<int, int>>();
            foreach (var r in rows)
            {
                if (r.Show == TipShow.None) continue;
                if (r.Marked) t.Marked.Add(r.Name);
                switch (r.Show)
                {
                    case TipShow.Row:
                        if (group != null && r.Category != group) t.Props.Break();
                        group = r.Category;
                        var at = t.Props.Count;
                        t.Props.Pair(r.Name, Figure(r), r.Share, r.ShareKind);
                        if (t.Props.Count > at)
                            ranges[group ?? ""] = new KeyValuePair<int, int>(ranges.TryGetValue(group ?? "", out var was) ? was.Key : at, t.Props.Count);
                        break;
                    case TipShow.Table:
                        if (r.Category != tableGroup)
                        {
                            tableGroup = r.Category;
                            table = new TooltipPairs();
                            t.Sections.Add(new TooltipSection(TableTitle(r.Category), null, table));
                        }
                        table.Pair(r.Name, Figure(r), r.Share, r.ShareKind);
                        break;
                    case TipShow.Expression: t.Section(r.Name, PredicateLines(r.Lines[0])); break;
                    case TipShow.Seek: t.Section(r.Name, SeekPredicateLines(r.Lines)); break;
                    case TipShow.Lines: t.Section(r.Name, r.Lines); break;
                }
            }
            if (ranges.TryGetValue("Actual", out var focus) || ranges.TryGetValue("Estimated", out focus))
            {
                t.Props.FocusFrom = focus.Key;
                t.Props.FocusTo = focus.Value;
            }
        }

        // A row's value without its share: the tooltip writes the share in a column of its own
        private static string Figure(PlanProperty r)
        {
            var share = Figures.Share(r.Share);
            return share.Length > 0 && r.Value.EndsWith(share, StringComparison.Ordinal) ? r.Value.Substring(0, r.Value.Length - share.Length) : r.Value;
        }

        // The title of a group's table: the plan's words for the waits and the SET options
        private static string TableTitle(string group) => group == "Waits" ? "Wait Stats" : group == "Options" ? "Set Options" : group;

        // One condition per line, AND / OR opening the lines, indented by operator precedence (PredicateFormatter)
        private static IEnumerable<string> PredicateLines(string scalar)
        {
            if (string.IsNullOrEmpty(scalar)) return null;
            // The database.schema (and the table when it is the only one) the columns share is cut from every reference
            return PredicateFormatter.Lines(PredicateFormatter.ShortenObjectPaths(scalar));
        }

        // Seek predicates as PredicateLines: one condition per line of a key set; further key sets are alternatives (IN
        // list, ranges), opened with "OR" and indented like "(...) OR (...)"
        private static IEnumerable<string> SeekPredicateLines(IReadOnlyList<string> keySets)
        {
            if (keySets.Count == 0) return null;
            if (keySets.Count == 1) return PredicateFormatter.Lines(PredicateFormatter.ShortenObjectPaths(keySets[0]));
            var lines = new List<string>();
            for (var i = 0; i < keySets.Count; i++)
            {
                var set = PredicateFormatter.Lines(PredicateFormatter.ShortenObjectPaths(keySets[i]));
                for (var k = 0; k < set.Count; k++)
                    lines.Add(k == 0 ? (i == 0 ? set[0] : "OR " + set[0]) : "    " + set[k]);
            }
            return lines;
        }

        #endregion

        #region Warnings, operation and execution mode

        // Text of a warning as the diagram shows it: message, else type; null when both are empty
        public static string WarningText(PlanWarning wr) =>
            !string.IsNullOrEmpty(wr.Message) ? wr.Message : !string.IsNullOrEmpty(wr.Type) ? wr.Type : null;

        // Physical and logical operation in one row: "Hash Match / Inner Join", "Sort" when the same. A lookup (the plan writes a seek with Lookup) is named as its node
        public static KeyValuePair<string, string> Operation(PlanOperator op) => new KeyValuePair<string, string>("Physical / Logical Operation",
            op.Lookup ? op.LookupKind
            : string.IsNullOrEmpty(op.LogicalOp) || op.LogicalOp == op.PhysicalOp ? op.PhysicalOp
            : string.IsNullOrEmpty(op.PhysicalOp) ? op.LogicalOp : op.PhysicalOp + " / " + op.LogicalOp);

        // Execution modes in one row: "Row" when it ran as compiled, else "Row / Batch"; an estimated plan keeps "Estimated Execution Mode"
        public static KeyValuePair<string, string> ExecutionMode(PlanOperator op) => string.IsNullOrEmpty(op.ActualExecutionMode)
            ? new KeyValuePair<string, string>("Estimated Execution Mode", op.EstimatedExecutionMode)
            : new KeyValuePair<string, string>("Estimated / Actual Execution Mode", string.IsNullOrEmpty(op.EstimatedExecutionMode) || op.EstimatedExecutionMode == op.ActualExecutionMode
                ? op.ActualExecutionMode : op.EstimatedExecutionMode + " / " + op.ActualExecutionMode);

        #endregion
    }
}
