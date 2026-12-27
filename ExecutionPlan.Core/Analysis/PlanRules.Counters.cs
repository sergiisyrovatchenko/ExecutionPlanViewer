using System;
using System.Globalization;
using System.Linq;

namespace ExecutionPlan.Core.Analysis
{
    // Derived warnings from an operator's own counters (residual I/O, estimate, thread skew, lookups, spools, expensive
    // scans) and the statement's early abort; run by PlanRules.Apply
    internal static partial class PlanRules
    {
        #region Entry points

        // The optimizer gave up early (SSMS: "Reason For Early Termination"); GoodEnoughPlanFound is the normal exit, no warning
        private static void AddEarlyAbortWarning(PlanStatement stmt)
        {
            if (stmt.EarlyAbortReason == "TimeOut" || stmt.EarlyAbortReason == "MemoryLimitExceeded")
                stmt.MutableWarnings.Add(new PlanWarning
                {
                    Statement = stmt, StatementId = stmt.StatementId, Type = "OptimizerEarlyAbort", Derived = true,
                    Details = stmt.EarlyAbortReason,
                    Message = "Plan may not be the best one the optimizer could have found. Optimizer terminated early with " + (stmt.EarlyAbortReason == "TimeOut" ? "timeout" : "memory limit exceeded")
                });
        }

        // The warnings that follow from an operator's own counters (Plan Explorer style). Thresholds live in Thresholds
        private static void AddCounterWarnings(PlanOperator op)
        {
            WarnResidualIo(op);
            WarnRowGoal(op);
            WarnCardinality(op);
            WarnThreadSkew(op);
            WarnLookup(op);
            WarnSpool(op);
            WarnDeepPaging(op);
            WarnIgnoreDupKey(op);
        }

        #endregion

        #region Rows read and estimated

        // Residual I/O: the operator reads far more rows than it returns. Runtime counters win over estimates
        private static void WarnResidualIo(PlanOperator op)
        {
            if (op.ActualRowsRead.HasValue && op.ActualRows.HasValue)
            {
                if (op.ActualRowsRead.Value > op.ActualRows.Value * Thresholds.ResidualReadFactor
                    && op.ActualRowsRead.Value - op.ActualRows.Value >= Thresholds.ResidualMinRows)
                    Warn(op, "ResidualIO",
                        "Operation may cause residual I/O. The number of rows read is " + Rows(op.ActualRowsRead.Value)
                        + ", but the number of rows returned is " + Rows(op.ActualRows.Value));
                return;
            }
            if (op.ActualRows.HasValue && op.Storage == "ColumnStore") return; // Its segments are skipped, and the rows it read are not counted
            var estTotal = op.EstimateRowsTotal;
            var estReadTotal = op.EstimateRowsReadTotal;
            if (estReadTotal.HasValue && estReadTotal.Value > estTotal * Thresholds.ResidualReadFactor
                && estReadTotal.Value - estTotal >= Thresholds.ResidualMinRows)
                Warn(op, "ResidualIO",
                    "Operation may cause residual I/O. The estimated number of rows to be read is " + Rows(estReadTotal.Value)
                    + ", but the estimated number of rows to be returned is " + Rows(estTotal));
        }

        // A TOP, EXISTS or FAST made the optimizer count on an early end (a row goal), and the scan read far on: the plan
        // was chosen for a few rows. Per execution; a sentence of the residual I/O that comes with it
        private static void WarnRowGoal(PlanOperator op)
        {
            if (!(op.EstimateRowsWithoutRowGoal > op.EstimateRows) || !(op.ActualRowsRead >= Thresholds.RowGoalMinRows) || !(op.EstimateRowsReadTotal > 0)) return;
            var executions = op.ActualExecutions > Math.Max(1, op.ThreadRows.Count) ? op.ActualExecutions.Value / op.EstimateExecutions : 1;
            var expected = op.EstimateRowsReadTotal.Value * executions * op.EstimateRows / op.EstimateRowsWithoutRowGoal.Value;
            if (op.ActualRowsRead.Value < expected * Thresholds.RowGoalFactor) return;
            var text = "The plan counts on an early end here (a row goal of TOP, EXISTS or FAST), after about " + Rows(Math.Max(1, expected)) + " of the " + Rows(op.ActualRowsRead.Value)
                + " rows it read: what it looks for is rarer than assumed";
            var residual = op.Warnings.FirstOrDefault(w => w.Type == "ResidualIO");
            if (residual != null) Append(residual, text, true);
            else Warn(op, "RowGoal", text);
        }

        // Same ratio the arrows colour (PlanOperator.EstimateSkew), with the warning's own row floor. No rows at all is
        // not worth flagging; an estimate of 0 against real rows is the worst case
        private static void WarnCardinality(PlanOperator op)
        {
            if (op.ActualRowsInherited) return; // A Compute Scalar showing its input's rows: the input has the warning
            var estTotal = op.EstimateRowsTotal;
            if (!op.ActualRows.HasValue || op.ActualRows.Value <= 0
                || op.ActualRows.Value + estTotal <= Thresholds.CardinalityWarningMinRows || StoppedEarly(op)) return;
            var ratio = op.EstimateSkew.Value; // Never null: there are actual rows
            if ((ratio >= Thresholds.SkewRatio || ratio <= 1 / Thresholds.SkewRatio) && !InheritsItsMisestimate(op))
                Warn(op, "CardinalityEstimate",
                    "Cardinality estimate is off: estimated " + Rows(estTotal) + " rows, actual " + Rows(op.ActualRows.Value));
        }

        // Most executions ended before the last row: a TOP, an EXISTS or a Merge Join had enough, so fewer rows than
        // estimated say nothing about the estimate. Batch mode does not count the ends
        private static bool StoppedEarly(PlanOperator op) =>
            op.ExecutionMode != "Batch" && op.ActualRows < op.EstimateRowsTotal && op.ActualEndOfScans * 2 < op.ActualExecutions;

        // A misestimate is reported where it starts, not again on every operator above. Own error: the error per execution
        // less the errors of its inputs that point the same way and are reported below; it counts from Thresholds.SkewRatio
        // Per execution: an inner side of Nested Loops that ran 100x more often than estimated is the outer side's
        // misestimate. An error from inputs too small to report stays with the first operator large enough
        private static bool InheritsItsMisestimate(PlanOperator op)
        {
            var skewed = Math.Log(Thresholds.SkewRatio);
            var own = LogSkewPerExecution(op);
            var inherited = 0.0;
            foreach (var c in op.Children)
            {
                if (!c.ActualRows.HasValue || c.ActualRows.Value + c.EstimateRowsTotal <= Thresholds.CardinalityWarningMinRows || StoppedEarly(c)) continue;
                var s = LogSkewPerExecution(c);
                if (Math.Abs(s) >= skewed && Math.Sign(s) == Math.Sign(own)) inherited += s;
            }
            var rest = own - inherited; // NaN: infinitely off (an estimate of 0), like an input: inherited
            return double.IsNaN(rest) || Math.Abs(rest) < skewed || Math.Sign(rest) != Math.Sign(own);
        }

        // How far the estimate is off per execution, ln(actual / estimated rows): the executions' own error is taken
        // off when the outer side is large enough to be reported for it
        // A parallel operator runs once on every thread against an estimate of one: its executions count only above its threads
        private static double LogSkewPerExecution(PlanOperator op)
        {
            var log = Math.Log(op.EstimateSkew.Value);
            double executions = op.ActualExecutions ?? 0, estimated = op.EstimateExecutions;
            if (executions > 0 && estimated > 0 && executions + estimated > Thresholds.CardinalityWarningMinRows
                && (estimated > 1 || executions > Math.Max(1, op.ThreadRows.Count)))
                log -= Math.Log(executions / estimated);
            return log;
        }

        #endregion

        #region Threads, lookups and spools

        // Parallel thread skew: one worker thread carries far more rows than the average, so the others idle
        private static void WarnThreadSkew(PlanOperator op)
        {
            if (!op.ActualRows.HasValue || op.ActualRows.Value < Thresholds.ThreadSkewMinRows) return;
            var threads = op.ThreadRows; // Unpacked on every read: once
            if (threads.Count < 2) return;
            long total = 0, max = 0;
            foreach (var r in threads) { total += r; if (r > max) max = r; }
            var avg = (double)total / threads.Count;
            if (avg > 0 && max >= avg * Thresholds.ThreadSkewFactor)
                Warn(op, "ThreadSkew",
                    "Uneven parallel work: the busiest of " + threads.Count + " threads processed " + Rows(max)
                    + " rows against an average of " + Rows(avg) + " per thread");
        }

        // Key / RID Lookup executed once per outer row, many times over: a covering index would remove it
        private static void WarnLookup(PlanOperator op)
        {
            if (op.ElementName != "IndexScan" || !op.Lookup) return;
            var executions = op.ActualExecutions.HasValue ? (double)op.ActualExecutions.Value : op.EstimateExecutions;
            if (executions >= Thresholds.LookupExecutions)
                Warn(op, "ExpensiveLookup",
                    op.LookupKind + " executed " + Rows(executions) + " times" + (op.ActualExecutions.HasValue ? "" : " (estimated)")
                    + ". Covering index with INCLUDE columns would avoid it");
        }

        // A spool writes its input to a worktable in tempdb and reads it back. A Table Spool is always flagged (the
        // plan's shape is the problem), an Index Spool unless it never ran; Row Count and Window Spools are how EXISTS and
        // window functions work, the two with a stack how a recursive CTE does
        // The hint tells the kinds apart: an eager one protecting a table from its own change is expected, a lazy one
        // that rarely replays its cache shows its rebinds and rewinds
        private static void WarnSpool(PlanOperator op)
        {
            if (op.Stack == true || !(op.PhysicalOp == "Table Spool" || (op.PhysicalOp == "Index Spool" && op.ActualExecutions != 0))) return;
            var actual = op.ActualRows.HasValue;
            var rows = actual ? (double)op.ActualRows.Value : op.EstimateRowsTotal;
            var executions = op.ActualExecutions.HasValue ? (double)op.ActualExecutions.Value : op.EstimateExecutions;
            var notRun = op.ActualExecutions == 0;
            var eager = op.LogicalOp != null && op.LogicalOp.StartsWith("Eager", StringComparison.Ordinal);
            var hint = op.PhysicalOp == "Index Spool"
                ? "The optimizer built an index at run time; a permanent index on the seek columns would make it unnecessary"
                : eager
                    ? HalloweenTarget(op) is PlanObject target
                        ? "Halloween protection: the statement changes " + target.Table + ", which it reads below the spool, so every row is read before the first one "
                          + "is changed (no row is changed twice). Expected for this statement, not a missing index"
                        : "An eager spool reads its whole input before the first row comes out"
                    : (PoorSpoolCache(op)
                          ? "It rarely reuses what it cached: " + Rows(op.ActualRebinds.Value) + " rebinds (the input ran again) against "
                            + Rows(op.ActualRewinds ?? 0) + " rewinds (cached rows replayed), so it costs more than it saves; "
                          : "A lazy spool replays the inner input for repeated outer values; ")
                      + "a covering index or another join order avoids it";
            Warn(op, "Spool",
                op.PhysicalOp + (op.LogicalOp != null && op.LogicalOp != op.PhysicalOp ? " (" + op.LogicalOp + ")" : "")
                + " writes its input to a worktable in tempdb and reads it back: "
                + (notRun ? "did not run in this execution" : Rows(rows) + " rows" + (executions > 1.0001 ? " over " + Rows(executions) + " executions" : "") + (actual ? "" : " (estimated)"))
                + ". " + hint);
        }

        // A lazy table spool that misses its cache far more than it hits it: rebinds over Thresholds.LazySpoolMinRebinds,
        // rewinds under Thresholds.LazySpoolRewindFactor per rebind. Actual plans only
        private static bool PoorSpoolCache(PlanOperator op) =>
            op.PhysicalOp == "Table Spool" && op.LogicalOp == "Lazy Spool" && op.ActualRebinds > Thresholds.LazySpoolMinRebinds
            && (op.ActualRewinds ?? 0) < op.ActualRebinds.Value * Thresholds.LazySpoolRewindFactor;

        // Table an eager spool protects from the statement's own change (Halloween protection): changed above the spool
        // and read below it, so every row is taken in before the first is changed. Null for any other spool
        private static PlanObject HalloweenTarget(PlanOperator spool)
        {
            var dml = spool.Parent;
            while (dml != null && !IsChange(dml)) dml = dml.Parent;
            if (dml?.Object?.Table == null) return null;
            return Reads(spool, dml.Object) ? dml.Object : null;

            bool IsChange(PlanOperator o) => o.Object != null && o.PhysicalOp != null
                && (o.PhysicalOp.EndsWith(" Insert", StringComparison.Ordinal) || o.PhysicalOp.EndsWith(" Update", StringComparison.Ordinal)
                    || o.PhysicalOp.EndsWith(" Delete", StringComparison.Ordinal) || o.PhysicalOp.EndsWith(" Merge", StringComparison.Ordinal));
            bool Reads(PlanOperator o, PlanObject t) => o.Children.Any(c =>
                (c.Object != null && c.Object.Table == t.Table && c.Object.Schema == t.Schema && c.Object.Database == t.Database) || Reads(c, t));
        }

        #endregion

        #region Rows for nothing

        // OFFSET: the rows of the pages before are read, and often sorted, to be skipped
        private static void WarnDeepPaging(PlanOperator op)
        {
            if (op.PhysicalOp != "Top" || op.Children.Count == 0 || !op.Extras.Any(e => e.Name == "OffsetExpression")) return;
            var input = op.Children[0];
            var actual = op.ActualRows.HasValue && input.ActualRows.HasValue;
            var returned = actual ? op.ActualRows.Value : op.EstimateRowsTotal;
            var skipped = (actual ? input.ActualRows.Value : input.EstimateRowsTotal) - returned;
            if (skipped >= Thresholds.PagingMinRows && skipped >= returned)
                Warn(op, "DeepPaging", "OFFSET skips " + Rows(skipped) + " rows to return " + Rows(returned) + (actual ? "" : " (estimated)")
                    + ": they are all read first, and every next page costs more. Start after the last key shown instead (WHERE key > @last)");
        }

        // A unique clustered index with IGNORE_DUP_KEY: a duplicate is found by the insert itself, as an error raised and
        // caught for every row. On a nonclustered one the plan removes them before
        private static void WarnIgnoreDupKey(PlanOperator op)
        {
            if (op.PhysicalOp != "Clustered Index Insert" || op.Children.Count == 0) return;
            var ignored = op.Children[0].ActualRows - op.ActualRows;
            if (ignored >= Thresholds.DuplicatesMinRows)
                Warn(op, "IgnoreDupKey", "IGNORE_DUP_KEY threw away " + Rows(ignored.Value) + " of " + Rows(op.Children[0].ActualRows.Value) + " rows: on a clustered index each duplicate is an error raised and caught inside the server. "
                    + "Remove the duplicates in the query (DISTINCT, NOT EXISTS), so only " + Rows(op.ActualRows.Value) + " rows reach the insert");
        }

        #endregion

        #region Costs

        // Run last: the share is of the sum of all operators' costs (PlanStatement.OperatorCostTotal), known only once
        // the whole tree has its OperatorCost
        private static void AddCostWarnings(PlanOperator op)
        {
            if (!(ExpensiveScanRows(op) is double tableRows)) return;
            var text = op.PhysicalOp + (op.Object?.Table != null ? " of " + op.Object.Table : "") + " accounts for "
                + Figures.RoundPercent(op.CostPercent).ToString("0.#", CultureInfo.InvariantCulture) + "% of the statement cost ("
                + Rows(tableRows) + " rows in the table)";
            // The scan that also reads far more than it returns is one finding: its residual I/O says the cost too
            var residual = op.Warnings.FirstOrDefault(w => w.Type == "ResidualIO");
            if (residual != null) Append(residual, text, false);
            else Warn(op, "ExpensiveScan", text);
        }

        // Table rows of a full scan of a large table that dominates the statement, else null. Heaps and clustered
        // indexes only: a small nonclustered index is usually scanned on purpose. A branch that never ran, or a scan that
        // stopped after a few rows, cost nothing; a cheap statement has nothing to gain
        private static double? ExpensiveScanRows(PlanOperator op)
        {
            if (!(op.PhysicalOp == "Table Scan" || op.PhysicalOp == "Clustered Index Scan") || op.ActualExecutions == 0
                || op.ActualRowsRead < Thresholds.ScanMinTableRows || op.Statement.SubtreeCost < Thresholds.ScanMinCost) return null;
            var tableRows = op.TableCardinality ?? (op.ActualRowsRead.HasValue ? (double)op.ActualRowsRead.Value : op.EstimateRowsReadTotal ?? op.EstimateRowsTotal);
            return op.CostPercent >= Thresholds.ScanCostPercent && tableRows >= Thresholds.ScanMinTableRows ? tableRows : (double?)null;
        }

        // One more sentence of a derived warning, on its line or the same one
        private static void Append(PlanWarning w, string text, bool line)
        {
            w.Message = w.Details = w.Message + "." + (line ? Environment.NewLine : " ") + text;
        }

        #endregion
    }
}
