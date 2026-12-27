using ExecutionPlan.Core.Diagram;
using ExecutionPlan.Core.Text;
using System;
using System.Collections.Generic;
using System.Linq;

namespace ExecutionPlan.Core.Compare
{
    // What became of a statistics object the optimizer loaded for a statement pair (StatisticsDiff)
    public enum StatisticsChange
    {
        // Loaded for A, not for B
        Gone,
        // Loaded for B, not for A
        New,
        // Loaded for both, with other sampling, modifications or last update in B (not a temporary table's last update)
        Changed,
        // Loaded for both, the same
        Same
    }

    // Statistics the optimizer loaded (OptimizerStatsUsage) for a pair, A's against B's. Same object: same table (a temporary one by the name the statement gives it) & name (_WA_Sys_<column>_<object id> by its column: a temporary table's object id changes each run)
    // Gone, new, changed, the same; each by table, then name
    public sealed class StatisticsDiff
    {
        private StatisticsDiff(StatisticsChange change, StatisticsInfo a, StatisticsInfo b, PlanOperator operatorA, PlanOperator operatorB)
        {
            Change = change;
            A = a;
            B = b;
            OperatorA = operatorA;
            OperatorB = operatorB;
        }

        public StatisticsChange Change { get; }
        // A's, null when new; B's, null when gone
        public StatisticsInfo A { get; }
        public StatisticsInfo B { get; }
        // Side's heaviest operator on the index the statistics are named after: they are in use there; null for none
        // A side may use the index without loading its statistics
        public PlanOperator OperatorA { get; }
        public PlanOperator OperatorB { get; }

        // Its table as the statement names it ([#orders], not tempdb's padded and numbered name)
        public string Table => SqlVocabulary.TableName((B ?? A).Table);

        public bool SamplingChanged => A != null && B != null && A.SamplingPercent != B.SamplingPercent;
        public bool ModificationsChanged => A != null && B != null && A.ModificationCount != B.ModificationCount;
        // Temporary table's statistics are built with it on every run: their last update is always another
        public bool LastUpdateChanged => A != null && B != null && A.LastUpdate != B.LastUpdate && !Table.StartsWith("[#", StringComparison.Ordinal);

        public static IReadOnlyList<StatisticsDiff> Of(IReadOnlyList<PlanStatement> a, IReadOnlyList<PlanStatement> b)
        {
            var ofA = Loaded(a);
            var ofB = Loaded(b);
            var all = ofA.Keys.Concat(ofB.Keys.Where(k => !ofA.ContainsKey(k)))
                .Select(k =>
                {
                    ofA.TryGetValue(k, out var x);
                    ofB.TryGetValue(k, out var y);
                    var change = x == null ? StatisticsChange.New : y == null ? StatisticsChange.Gone : StatisticsChange.Same;
                    var d = new StatisticsDiff(change, x, y, OnIndex(a, x ?? y), OnIndex(b, y ?? x));
                    return d.SamplingChanged || d.ModificationsChanged || d.LastUpdateChanged
                        ? new StatisticsDiff(StatisticsChange.Changed, x, y, d.OperatorA, d.OperatorB) : d;
                });
            return all.OrderBy(d => d.Change).ThenBy(d => d.Table).ThenBy(d => (d.B ?? d.A).Statistics).ToList();
        }

        // The statistics the statements loaded, the first of each (Key)
        private static Dictionary<string, StatisticsInfo> Loaded(IReadOnlyList<PlanStatement> statements)
        {
            var loaded = new Dictionary<string, StatisticsInfo>();
            foreach (var s in statements.SelectMany(st => st.StatisticsUsed))
                if (!loaded.ContainsKey(Key(s))) loaded.Add(Key(s), s);
            return loaded;
        }

        private static PlanOperator OnIndex(IReadOnlyList<PlanStatement> statements, StatisticsInfo s) =>
            DiagramLayout.HeaviestOperator(statements.SelectMany(st => st.OperatorsOnIndexOf(s)));

        private static string Key(StatisticsInfo s) =>
            (s.Database + "." + s.Schema + "." + SqlVocabulary.TableName(s.Table) + "." + SqlVocabulary.IndexName(s.Statistics)).ToLowerInvariant();
    }
}
