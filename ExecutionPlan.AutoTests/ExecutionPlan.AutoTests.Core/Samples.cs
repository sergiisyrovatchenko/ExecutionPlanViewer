using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ExecutionPlan.Core;
using ExecutionPlan.Core.Diagram;
using ExecutionPlan.Core.Text;

namespace ExecutionPlan.Tests
{
    // Fixtures of the Samples folder, found by walking up from the test assembly; plans are parsed once per run. Linked
    // into the Render and Viewer tests; the WinForms part, OnStaThread, is in ExecutionPlan.AutoTests.Render\StaThread.cs
    internal static partial class Samples
    {
        #region Files

        private static readonly Dictionary<string, PlanDocument> Cache = new Dictionary<string, PlanDocument>(StringComparer.OrdinalIgnoreCase);

        public static string Dir => LazyDir.Value;

        // Looked up once per run
        private static readonly Lazy<string> LazyDir = new Lazy<string>(() =>
        {
            var dir = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "Samples"))) dir = dir.Parent;
            if (dir == null) throw new DirectoryNotFoundException("samples folder not found above " + AppDomain.CurrentDomain.BaseDirectory);
            return Path.Combine(dir.FullName, "Samples");
        });

        // The stress plan is not in the repository: generated the first time it is asked for
        public static string PathOf(string name)
        {
            var path = System.IO.Path.Combine(Dir, name);
            if (name == LargeFixture.FileName && !File.Exists(path)) LargeFixture.WriteDefault(path);
            return path;
        }

        // Missing fixture fails with one recognisable message, so every test that needs it reports the same cause
        public static string Text(string name)
        {
            var path = PathOf(name);
            if (!File.Exists(path)) Assert.Fail("Fixture missing: Samples\\" + name + " (looked in " + Dir + ")");
            return File.ReadAllText(path);
        }

        // Batch of Query_01.sql as SQL Server 2022 ran and compiled it, and as 2008 R2 ran it (no QueryTimeStats, no MemoryGrantInfo)
        public const string Actual = @"AdventureWorks\SQL_2022_Actual.sqlplan";
        public const string Estimated = @"AdventureWorks\SQL_2022_Estimated.sqlplan";
        public const string Actual2008R2 = @"AdventureWorks\SQL_2008R2_Actual.sqlplan";

        // Compare_01 is the plan after the change, Compare_02 the one before
        public const string Compare01 = "Compare_01.sqlplan";
        public const string Compare02 = "Compare_02.sqlplan";
        public const string Example01 = "Example_01.sqlplan";
        public const string Example02 = "Example_02.sqlplan";
        public const string Example03 = "Example_03.sqlplan";
        public const string Example04 = "Example_04.sqlplan";
        public const string Example05 = "Example_05.sqlplan";
        public const string ExampleDeep = "Example_Deep.sqlplan";

        #endregion

        #region Plans

        // Every .sqlplan and .sqlplan.txt of the folder except the generated 24 MB stress plan, and the 2022 pair
        public static IEnumerable<string> PlanFiles =>
            Directory.GetFiles(Dir).Where(f => (f.EndsWith(".sqlplan", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".sqlplan.txt", StringComparison.OrdinalIgnoreCase))
                                               && !System.IO.Path.GetFileName(f).Equals(LargeFixture.FileName, StringComparison.OrdinalIgnoreCase))
                .Select(System.IO.Path.GetFileName).Concat(new[] { Actual, Estimated }).OrderBy(n => n, StringComparer.OrdinalIgnoreCase);

        // Plan's text with its first statement alone (of SQL_2022_Actual: the key lookup, few names and operators)
        public static string FirstStatement(string name) => Text(name).PatchRegex(@"(?s)(?<=</StmtSimple>).*(?=</Statements>)", "");

        // Plan's text without QueryTimeStats, as SQL Server before 2016 SP1 wrote it
        public static string WithoutQueryTimeStats(string name) => Text(name).PatchRegex(@"<QueryTimeStats [^>]*(/>|>\s*</QueryTimeStats>)", "");

        public static PlanDocument Plan(string name)
        {
            lock (Cache)
            {
                if (!Cache.TryGetValue(name, out var plan)) Cache[name] = plan = PlanParser.Parse(Text(name));
                return plan;
            }
        }

        // Warnings of the statements and their operators, XML and derived
        public static IEnumerable<PlanWarning> AllWarnings(this PlanDocument plan) =>
            plan.Statements.SelectMany(s => s.Warnings.Concat(s.Operators.SelectMany(o => o.Warnings)));

        #endregion

        #region Helpers

        // T-SQL tokens as the highlighter colours them, one per lexer token
        public static List<SyntaxToken> SqlTokens(string text)
        {
            var tokens = new List<SyntaxToken>();
            SqlSyntax.ScanSql(text, (start, length, kind) => tokens.Add(new SyntaxToken(text.Substring(start, length), kind)));
            return tokens;
        }

        // Value of a tooltip's row (property table or key/value section); null without that row
        public static string TipValue(DiagramTooltip tip, string label) =>
            tip.AllPairs().Where(p => p.Key == label).Select(p => p.Value).FirstOrDefault();

        // Lines of a tooltip's section; null without it
        public static IReadOnlyList<string> TipLines(DiagramTooltip tip, string title) =>
            tip.Sections.FirstOrDefault(x => x.Title == title)?.Lines;

        // Each statement's tooltip and each of its operators'
        public static IEnumerable<DiagramTooltip> Tooltips(IEnumerable<PlanStatement> statements) =>
            statements.SelectMany(st => new[] { DiagramData.Tooltip(st) }.Concat(st.Operators.Select(DiagramData.Tooltip)));

        // Some tooltip of the statements has the row "label: value"
        public static bool HasTipPair(IEnumerable<PlanStatement> statements, string label, string value) =>
            Tooltips(statements).Any(t => t.AllPairs().Any(p => p.Key == label && p.Value == value));

        // Everything the diagram shows of a plan as one text: two models that give the same text draw the same
        public static string Fingerprint(PlanDocument plan)
        {
            var sb = new StringBuilder();
            void Tip(DiagramTooltip t)
            {
                sb.Append(" tip[").Append(t.Header).Append('|').Append(t.Description);
                foreach (var p in t.AllPairs()) sb.Append('|').Append(p.Key).Append('=').Append(p.Value);
                foreach (var x in t.Sections) sb.Append('|').Append(x.Title).Append(':').Append(x.Lines == null ? "" : string.Join("/", x.Lines));
                sb.Append("|marked:").Append(string.Join(",", t.Marked.OrderBy(m => m, StringComparer.Ordinal))).Append(']');
            }
            sb.Append(plan.IsActual).AppendLine();
            foreach (var st in plan.Statements)
            {
                sb.Append("statement ").Append(st.Index).Append(" #").Append(st.StatementId).Append(' ')
                    .Append(string.Join(" ", DiagramData.StatementFigures(st).Select(f => f.Kind + "=" + f.Text))).Append(" | ").Append(DiagramData.StatementLine(st.StatementText, 200))
                    .Append(" | ").Append(string.Join(" / ", st.MissingIndexes.Select(m => m.HeaderLine))).Append(" | ").Append(st.DurationMs).Append('/').Append(st.CpuMs)
                    .Append(" | ").Append(string.Join(" / ", st.Warnings.Select(DiagramData.WarningText)));
                Tip(DiagramData.Tooltip(st));
                sb.AppendLine();
                foreach (var op in st.Operators)
                {
                    sb.Append("  ").Append(op.NodeId).Append(' ').Append(OperatorCatalog.IconKey(op)).Append('|').Append(OperatorCatalog.Label(op)).Append('|').Append(OperatorCatalog.Label2(op))
                        .Append('|').Append(op.Object?.Alias).Append('|').Append(op.Parallel).Append('|').Append(op.ExecutionMode).Append('|').Append(op.EstimateRowsTotal.ToString("R", CultureInfo.InvariantCulture))
                        .Append('|').Append(op.ActualRows).Append('|').Append(op.HasEstimateSkew).Append('|').Append(op.ArrowDivergence).Append('|').Append(op.ActualExecutions)
                        .Append('|').Append(op.ElapsedCumulativeMs).Append('/').Append(op.ElapsedStepMs).Append('|').Append(op.CpuCumulativeMs).Append('/').Append(op.CpuStepMs)
                        .Append('|').Append(op.ActualLogicalReads).Append('/').Append(op.ActualLobLogicalReads).Append('|').Append(DiagramData.DataSize(op))
                        .Append('|').Append(op.CostPercent.ToString("R", CultureInfo.InvariantCulture)).Append('|').Append(op.Parent?.NodeId)
                        .Append('|').Append(string.Join(",", op.Children.Select(c => c.NodeId))).Append('|').Append(string.Join(" / ", op.Warnings.Select(DiagramData.WarningText)));
                    Tip(DiagramData.Tooltip(op));
                    sb.AppendLine();
                }
            }
            return sb.ToString();
        }

        #endregion
    }

    // Fixture text patched into a shape no sample has. Unlike string.Replace and Regex.Replace, a patch that finds nothing
    // fails the test: a fixture edited or re-exported would otherwise leave it checking the unpatched plan, and passing
    internal static class FixturePatch
    {
        // Every occurrence of oldValue
        public static string Patch(this string xml, string oldValue, string newValue)
        {
            if (xml.IndexOf(oldValue, StringComparison.Ordinal) < 0) Assert.Fail("Fixture patch did not apply: [" + Cut(oldValue) + "] is not in the text");
            return xml.Replace(oldValue, newValue);
        }

        // Every match of pattern ($1 ... in the replacement as in Regex.Replace)
        public static string PatchRegex(this string xml, string pattern, string replacement) => PatchRegex(xml, pattern, m => m.Result(replacement));

        // First count matches of pattern, all by default
        public static string PatchRegex(this string xml, string pattern, MatchEvaluator evaluator, int count = -1)
        {
            var regex = new Regex(pattern, RegexOptions.None, TimeSpan.FromSeconds(5));
            if (!regex.IsMatch(xml)) Assert.Fail("Fixture patch did not apply: the pattern [" + Cut(pattern) + "] matches nothing");
            return regex.Replace(xml, evaluator, count);
        }

        private static string Cut(string s) => s.Length > 80 ? s.Substring(0, 80) + "…" : s;
    }

    // Text widths without a font: six pixels a character
    internal sealed class FixedMeasurer : ExecutionPlan.Core.Diagram.ITextMeasurer
    {
        public double Width(string text, ExecutionPlan.Core.Diagram.DiagramFont font) => (text ?? "").Length * 6;
    }
}
