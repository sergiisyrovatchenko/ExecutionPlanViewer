using ExecutionPlan.Core.Diagram;
using ExecutionPlan.Core.Text;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace ExecutionPlan.Core.Compare
{
    // What became of a warning or a missing index of a statement pair (WarningDiff)
    public enum WarningChange
    {
        // In A, not in B: gone
        Gone,
        // In B, not in A
        New,
        // In both
        Still
    }

    // A pair's warning or missing index against the other side: still there when B has the same type on the counterpart
    // operator (OperatorMatch) or on the statement, a missing index with the same columns of the same table. Gone, new, still there, each in plan order
    public sealed class WarningDiff
    {
        private WarningDiff(WarningChange change, PlanStatement statement, PlanWarning warning, MissingIndex index)
        {
            Change = change;
            Statement = statement;
            Warning = warning;
            MissingIndex = index;
        }

        public WarningChange Change { get; }
        // The statement it is on: A's when gone, else B's
        public PlanStatement Statement { get; }
        // The warning (A's when gone, else B's); null for a missing index
        public PlanWarning Warning { get; }
        public MissingIndex MissingIndex { get; }

        // Text as the Warnings panel and the tooltip write it; a missing index as "ON [dbo].[Orders] ([CustomerID]) INCLUDE ([TotalDue]), impact 91.2%"
        public string Text => Warning != null ? DiagramData.WarningText(Warning)
            : "ON " + MissingIndex.Schema + "." + SqlVocabulary.TableName(MissingIndex.Table) + " (" + string.Join(", ", MissingIndex.EqualityColumns.Concat(MissingIndex.InequalityColumns)) + ")"
              + (MissingIndex.IncludeColumns.Count > 0 ? " INCLUDE (" + string.Join(", ", MissingIndex.IncludeColumns) + ")" : "")
              + ", impact " + MissingIndex.Impact.ToString("0.#", CultureInfo.InvariantCulture) + "%";

        public static IReadOnlyList<WarningDiff> Of(IReadOnlyList<PlanStatement> a, IReadOnlyList<PlanStatement> b, OperatorMatch operators)
        {
            var gone = new List<WarningDiff>();
            var still = new List<WarningDiff>();
            var left = Warnings(b).ToList();
            foreach (var (st, w) in Warnings(a))
            {
                var on = w.NodeId is int node ? operators.CounterpartOf(st.Operator(node)) : null;
                var match = left.FirstOrDefault(x => x.Warning.Type == w.Type
                    && (w.NodeId == null ? x.Warning.NodeId == null : on != null && x.Warning.NodeId == on.NodeId && x.Statement == on.Statement));
                if (match.Warning == null) gone.Add(new WarningDiff(WarningChange.Gone, st, w, null));
                else
                {
                    left.Remove(match);
                    still.Add(new WarningDiff(WarningChange.Still, match.Statement, match.Warning, null));
                }
            }
            var added = left.Select(x => new WarningDiff(WarningChange.New, x.Statement, x.Warning, null)).ToList();
            var indexes = b.SelectMany(st => st.MissingIndexes.Select(m => (Statement: st, Index: m))).ToList();
            foreach (var st in a)
                foreach (var m in st.MissingIndexes)
                {
                    var match = indexes.FirstOrDefault(x => Key(x.Index) == Key(m));
                    if (match.Index == null) gone.Add(new WarningDiff(WarningChange.Gone, st, null, m));
                    else
                    {
                        indexes.Remove(match);
                        still.Add(new WarningDiff(WarningChange.Still, match.Statement, null, match.Index));
                    }
                }
            added.AddRange(indexes.Select(x => new WarningDiff(WarningChange.New, x.Statement, null, x.Index)));
            return gone.Concat(added).Concat(still).ToList();
        }

        // The warnings of the statements: each one's own, then its operators', in plan order
        private static IEnumerable<(PlanStatement Statement, PlanWarning Warning)> Warnings(IReadOnlyList<PlanStatement> statements) =>
            statements.SelectMany(st => st.Warnings.Concat(st.Operators.SelectMany(op => op.Warnings)).Select(w => (st, w)));

        private static string Key(MissingIndex m) =>
            (m.Schema + "." + SqlVocabulary.TableName(m.Table) + "|" + string.Join(",", m.EqualityColumns) + "|" + string.Join(",", m.InequalityColumns) + "|" + string.Join(",", m.IncludeColumns)).ToLowerInvariant();
    }
}
