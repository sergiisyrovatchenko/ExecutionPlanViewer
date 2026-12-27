using System.Collections.Generic;
using System.Linq;

namespace ExecutionPlan.Core
{
    // Totals over a group of statements, for the status bar, the Overview and the comparison; null when no statement has the figure (estimated plans)
    public sealed class StatementGroupSummary
    {
        // Statements in the group
        public int StatementCount { get; private set; }
        // Operators over all statements of the group
        public int OperatorCount { get; private set; }
        // Sum of the statements' subtree costs
        public double Cost { get; private set; }
        // Sum of the statements' durations (PlanStatement.DurationMs)
        public long? DurationMs { get; private set; }
        // Sum of the statements' CPU (PlanStatement.CpuMs)
        public long? CpuMs { get; private set; }
        // Sum of the operators' logical reads
        public long? LogicalReads { get; private set; }
        // Statement-level plus operator-level warnings
        public int WarningCount { get; private set; }
        // Missing index suggestions over all statements of the group
        public int MissingIndexCount { get; private set; }
        // Sum of the statements' WaitStats times (PlanStatement.TotalWaitMs); null when none reports waits
        public long? WaitMs { get; private set; }
        // Sum of the statements' compile times (PlanStatement.CompileTimeMs); null when none reports one
        public double? CompileMs { get; private set; }
        // Sum of the time spent inside scalar UDFs (PlanStatement.UdfElapsedTimeMs); null when none reports it
        public long? UdfElapsedMs { get; private set; }
        // Sum of the statements' cached plan sizes in KB (PlanStatement.CachedPlanSizeKb); null when none reports one
        public long? PlanSizeKb { get; private set; }
        // Sum of the memory granted to the statements in KB (PlanStatement.GrantedMemoryKb); null when none got a grant
        public long? GrantedMemoryKb { get; private set; }
        // True when at least one statement of the group carries runtime counters
        public bool IsActual { get; private set; }
        // The statements' waits summed by wait type (time and count), the longest first; empty when none reports waits
        public IReadOnlyList<PlanWait> Waits { get; private set; }

        // One pass over the statements, which keep their own totals: the operators are never walked here
        public static StatementGroupSummary For(IEnumerable<PlanStatement> statements)
        {
            var sum = new StatementGroupSummary();
            var waits = new Dictionary<string, PlanWait>();
            foreach (var s in statements)
            {
                sum.StatementCount++;
                sum.OperatorCount += s.Operators.Count;
                sum.Cost += s.SubtreeCost;
                sum.DurationMs = Figures.Add(sum.DurationMs, s.DurationMs);
                sum.CpuMs = Figures.Add(sum.CpuMs, s.CpuMs);
                sum.LogicalReads = Figures.Add(sum.LogicalReads, s.TotalLogicalReads);
                sum.WarningCount += s.WarningCount;
                sum.MissingIndexCount += s.MissingIndexes.Count;
                sum.WaitMs = Figures.Add(sum.WaitMs, s.TotalWaitMs);
                sum.CompileMs = Figures.Add(sum.CompileMs, s.CompileTimeMs);
                sum.UdfElapsedMs = Figures.Add(sum.UdfElapsedMs, s.UdfElapsedTimeMs);
                sum.PlanSizeKb = Figures.Add(sum.PlanSizeKb, s.CachedPlanSizeKb);
                sum.GrantedMemoryKb = Figures.Add(sum.GrantedMemoryKb, s.GrantedMemoryKb);
                if (s.IsActual) sum.IsActual = true;
                foreach (var w in s.Waits)
                {
                    if (!waits.TryGetValue(w.WaitType ?? "", out var all)) waits.Add(w.WaitType ?? "", all = new PlanWait { WaitType = w.WaitType });
                    all.WaitTimeMs += w.WaitTimeMs;
                    all.WaitCount += w.WaitCount;
                }
            }
            sum.Waits = waits.Values.OrderByDescending(w => w.WaitTimeMs).ToList();
            return sum;
        }
    }
}
