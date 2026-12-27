using System;
using System.Collections.Generic;
using System.Linq;

namespace ExecutionPlan.Core
{
    // Times of an actual plan's operators from the runtime counters, one per parse, every operator added after its
    // inputs: thread 0's offset in parallel branches, the same offset taken off where it was counted twice, own and
    // cumulative duration, CPU, reads and cost. No XML here
    internal sealed class OperatorTimes
    {
        // Only where there is one: a parallel branch's thread 0 elapsed time (BranchElapsed), and for an operator on
        // thread 0 above such branches the offsets counted twice (TakeOffThreadZero)
        private readonly Dictionary<PlanOperator, long> _threadZero = new Dictionary<PlanOperator, long>();
        private readonly ThreadPacker _packer = new ThreadPacker(); // An operator's own thread (TakeOffThreadZero)

        // In a parallel branch thread 0 holds an offset, the time before the workers ran (held by a blocking operator,
        // a hash join's build): the branch took it plus its slowest worker. See Paul White, "Understanding Execution
        // Plan Operator Timings", sqlperformance.com/?p=10818
        // Checked: the root equals QueryTimeStats' ElapsedTime to the millisecond (19 plans of SQL Server 2022); the
        // slowest thread alone came out short or, above a Gather, long
        public long BranchElapsed(PlanOperator op, long? zeroElapsed, long workerElapsed)
        {
            if (zeroElapsed > 0) _threadZero[op] = zeroElapsed.Value;
            return (zeroElapsed ?? 0) + workerElapsed;
        }

        // An operator with its inputs (kids, read before it): offsets counted twice taken off, then own and cumulative figures
        public void Add(PlanOperator op, IReadOnlyList<PlanOperator> kids)
        {
            TakeOffThreadZero(op, kids);
            Cumulative(op, kids);
        }

        // An operator on thread 0 above parallel branches (Gather Streams) counts their offsets a second time (243 +
        // 321 ms in a query of 564 ms reports 807): taken off and handed up to the next one on thread 0
        // Measured here, not from Paul White's article: on 19 row-mode parallel plans of SQL Server 2022 the Gather's
        // figure was the query's time plus the offset, to the millisecond (3,702 = 2,293 + 1,409)
        private void TakeOffThreadZero(PlanOperator op, IReadOnlyList<PlanOperator> kids)
        {
            if (_threadZero.Count == 0) return;
            long twice = 0;
            foreach (var c in kids)
                if (_threadZero.TryGetValue(c, out var offset)) twice += offset;
            if (twice == 0 || op.Threads.Any(t => t.Thread != 0)) return;
            _threadZero[op] = twice;
            if (!(op.ActualElapsedMs is long elapsed)) return;
            op.KeepOwnThread(_packer);
            op.ActualElapsedMs = Math.Max(0, elapsed - twice);
        }

        // What the operator adds on top of its inputs: own cost (subtree minus the inputs' subtrees, never negative),
        // own and cumulative duration and CPU
        // Batch mode reports the own time, so the inputs' cumulative times are added. Row mode reports an inclusive
        // time: a thread calls the inputs one after another, so all of them are taken off (Example_01's root Nested
        // Loops: 478 ms over 149 and 329 adds nothing)
        // An input below an exchange runs on its own threads: the exchange's figure is what the parent waited on, and
        // the CPU below adds to the exchange's own. The cumulative duration is never less than an input's: one on other
        // threads can run longer than the exchange
        // Source: Paul White, "Understanding Execution Plan Operator Timings", sqlperformance.com/?p=10818 (March 2021)
        // Checked against QueryTimeStats on SQL Server 2022: serial plans to the millisecond (taking off only the
        // slower input overstated them by 7 to 64 %); a parallel plan's CPU is short only by its exchanges' producer
        // side, about 0.1 s per million rows, which no counter holds
        internal static void Cumulative(PlanOperator op, IReadOnlyList<PlanOperator> kids)
        {
            var batch = op.ActualExecutionMode == "Batch";
            var exchange = op.PhysicalOp == "Parallelism";
            double kidsCost = 0;
            long? elapsedSum = null, elapsedMax = null, cpuSum = null, elapsedInner = null, cpuInner = null;
            // The logical reads (LOB ones too) with the inputs': from where they first appear
            var reads = op.ActualReads;
            foreach (var c in kids)
            {
                kidsCost += c.SubtreeCost;
                reads = Figures.Add(reads, c.ActualReadsCumulative);
                // What the operator's threads spent in the input: its inclusive figure in row mode, else its cumulative one
                var rowMode = c.ActualExecutionMode != "Batch";
                if (c.ElapsedCumulativeMs.HasValue)
                {
                    elapsedSum = Figures.Add(elapsedSum, c.ElapsedCumulativeMs);
                    elapsedMax = Math.Max(elapsedMax ?? 0, c.ElapsedCumulativeMs.Value);
                    elapsedInner = Figures.Add(elapsedInner, (rowMode ? c.ActualElapsedMs : null) ?? c.ElapsedCumulativeMs);
                }
                if (c.CpuCumulativeMs.HasValue)
                {
                    cpuSum = Figures.Add(cpuSum, c.CpuCumulativeMs);
                    if (!exchange) cpuInner = Figures.Add(cpuInner, (rowMode ? c.ActualCpuMs : null) ?? c.CpuCumulativeMs);
                }
            }
            op.OperatorCost = Math.Max(0, op.SubtreeCost - kidsCost);
            long? elapsedCumulative, elapsedStep, cpuCumulative, cpuStep;
            if (batch)
            {
                Added(op.ActualElapsedMs, elapsedSum, out elapsedCumulative, out elapsedStep);
                Added(op.ActualCpuMs, cpuSum, out cpuCumulative, out cpuStep);
            }
            else
            {
                elapsedStep = Step(op.ActualElapsedMs, elapsedInner, elapsedMax);
                elapsedCumulative = elapsedStep.HasValue ? Math.Max(op.ActualElapsedMs ?? 0, elapsedMax ?? 0) : (long?)null;
                cpuStep = Step(op.ActualCpuMs, cpuInner, cpuSum);
                cpuCumulative = cpuStep.HasValue ? cpuStep.Value + (cpuSum ?? 0) : (long?)null;
            }
            op.SetTimes(elapsedCumulative, elapsedStep, cpuCumulative, cpuStep, reads);
        }

        // Batch mode: own share reported, the inputs' cumulative figures added. Both null when nobody has the figure
        private static void Added(long? own, long? inputs, out long? cumulative, out long? step)
        {
            if (!own.HasValue && !inputs.HasValue) { cumulative = null; step = null; return; }
            step = own ?? 0;
            cumulative = step + (inputs ?? 0);
        }

        // Row mode: the inclusive figure less what its threads spent in the inputs, never negative; 0 when only the inputs have one, null when nobody has
        private static long? Step(long? own, long? inner, long? inputs)
        {
            if (!own.HasValue) return inputs.HasValue ? 0 : (long?)null;
            return Math.Max(0, own.Value - (inner ?? 0));
        }
    }
}
