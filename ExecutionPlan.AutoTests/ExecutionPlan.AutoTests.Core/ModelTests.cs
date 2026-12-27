using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ExecutionPlan.Core;
using ExecutionPlan.Core.Diagram;

namespace ExecutionPlan.Tests
{
    // What the grids read from the model: aggregates, derived warnings, batch totals and the Reads rows
    [TestClass]
    public class ModelTests
    {
        #region Totals and warnings

        [TestMethod]
        public void StatementAggregates_MatchTheOperators()
        {
            foreach (var name in Samples.PlanFiles)
            {
                var plan = Samples.Plan(name);
                foreach (var st in plan.Statements)
                {
                    var ops = st.Operators;
                    var reads = ops.Any(o => o.ActualLogicalReads.HasValue) ? ops.Sum(o => o.ActualLogicalReads ?? 0) : (long?)null;
                    Assert.AreEqual(reads, st.TotalLogicalReads, name + ": logical reads of statement " + st.StatementId);
                    Assert.AreEqual(st.Warnings.Count + ops.Sum(o => o.Warnings.Count), st.WarningCount, name + ": warning count");
                    Assert.AreEqual(ops.Sum(o => o.EstimateCpu * (o.EstimateExecutions > 0 ? o.EstimateExecutions : 1)), st.EstimateCpuTotal, 1e-6, name + ": estimated CPU");
                    // Lookups' executions: actual when the plan has them, else estimated
                    double Runs(string kind) => ops.Where(o => o.LookupKind == kind).Sum(o => o.ActualExecutions.HasValue ? o.ActualExecutions.Value : o.EstimateExecutions);
                    Assert.AreEqual(Runs("Key Lookup") + Runs("RID Lookup"), st.LookupExecutions, 1e-9, name + ": Key and RID Lookup executions");
                    Assert.AreEqual(ops.Any(o => o.ActualRows.HasValue), st.IsActual, name + ": actual when any operator has counters");
                    Assert.IsTrue(st.ExecutionModeSummary == null || st.ExecutionModeSummary == "Row" || st.ExecutionModeSummary == "Batch" || st.ExecutionModeSummary == "Mixed", name + ": " + st.ExecutionModeSummary);
                    Assert.AreEqual(st.Waits.Sum(w => w.WaitTimeMs), st.TotalWaitMs ?? 0, name + ": wait total");
                    CollectionAssert.AreEqual(st.Warnings.Concat(ops.SelectMany(o => o.Warnings)).ToList(), st.AllWarnings.ToList(), name + ": its own warnings, then its operators'");
                    Assert.AreSame(st.TableAccesses(), st.TableAccesses(), "aggregates are computed once");
                    Assert.AreSame(st.TableAccesses(TableGrouping.Table), st.TableAccesses(TableGrouping.Table), "each grouping once");
                }
            }
            Assert.IsTrue(Samples.Plan(Samples.Example02).Statements.Any(s => s.ExecutionModeSummary == "Mixed" || s.ExecutionModeSummary == "Batch"));
        }

        [TestMethod]
        public void PlanTotals_AndBatches_AddUp()
        {
            foreach (var name in Samples.PlanFiles)
            {
                var plan = Samples.Plan(name);
                Assert.AreEqual(plan.Statements.Sum(s => s.SubtreeCost), plan.Totals.Cost, 1e-9);
                Assert.AreEqual(plan.Statements.Any(s => s.IsActual), plan.IsActual);

                var all = StatementGroupSummary.For(plan.Statements);
                Assert.AreEqual(plan.Statements.Count, all.StatementCount);
                Assert.AreEqual(plan.AllOperators.Count(), all.OperatorCount);
                Assert.AreEqual(plan.Statements.Sum(s => s.WarningCount), all.WarningCount);
                // Whole-plan totals of the status bar and the Overview tab, computed once
                var totals = plan.Totals;
                Assert.IsTrue(ReferenceEquals(totals, plan.Totals), name + ": totals are computed once");
                Assert.AreEqual(all.OperatorCount, totals.OperatorCount);
                Assert.AreEqual(plan.Statements.Sum(s => s.MissingIndexes.Count), totals.MissingIndexCount, name + ": missing indexes over all statements");
                Assert.AreEqual(plan.Statements.Any(s => s.TotalWaitMs.HasValue) ? plan.Statements.Sum(s => s.TotalWaitMs ?? 0) : (long?)null, totals.WaitMs, name + ": waits");
                Assert.AreEqual(plan.Statements.Any(s => s.CompileTimeMs.HasValue) ? plan.Statements.Sum(s => s.CompileTimeMs ?? 0) : (double?)null, totals.CompileMs, name + ": compile time");
                Assert.AreEqual(plan.Statements.Any(s => s.UdfElapsedTimeMs.HasValue) ? plan.Statements.Sum(s => s.UdfElapsedTimeMs ?? 0) : (long?)null, totals.UdfElapsedMs, name + ": UDF time");
                Assert.AreEqual(plan.IsActual, totals.IsActual);
                var batches = plan.Batches.Select(b => new KeyValuePair<int, StatementGroupSummary>(b.Key, StatementGroupSummary.For(b))).ToList();
                Assert.AreEqual(plan.Batches.Count(), batches.Count, name + ": one summary per batch");
                Assert.IsTrue(ReferenceEquals(plan.Batches, plan.Batches), name + ": batches are grouped once");
                Assert.AreEqual(plan.Statements.Count, batches.Sum(b => b.Value.StatementCount));
                Assert.AreEqual(all.Cost, batches.Sum(b => b.Value.Cost), 1e-9);
                foreach (var b in batches)
                {
                    var members = plan.Statements.Where(s => s.BatchIndex == b.Key).ToList();
                    Assert.AreEqual(members.Any(s => s.DurationMs.HasValue) ? members.Sum(s => s.DurationMs ?? 0) : (long?)null, b.Value.DurationMs, name + ": a batch adds the durations of its statements");
                    Assert.AreEqual(members.Sum(s => s.WarningCount), b.Value.WarningCount);
                }
            }
        }

        [TestMethod]
        public void ResidualIo_IsDerivedFromTheEstimates()
        {
            // Estimated plans where the seek reads far more than it returns
            var residual = Samples.Plan(Samples.Estimated).AllOperators.Where(o => o.Warnings.Any(w => w.Type == "ResidualIO")).ToList();
            Assert.IsTrue(residual.Count > 0, "the fixture triggers the residual I/O rule");
            foreach (var op in residual)
            {
                Assert.IsTrue(op.EstimateRowsReadTotal > op.EstimateRowsTotal * Thresholds.ResidualReadFactor, "node " + op.NodeId + " reads " + op.EstimateRowsReadTotal + " for " + op.EstimateRowsTotal + " rows");
                var w = op.Warnings.First(x => x.Type == "ResidualIO");
                Assert.IsTrue(w.Derived && w.NodeId == op.NodeId && w.Operator != null && w.Message.Length > 0, w.Message);
            }
            // Under nested loops the figures are per execution: only scaled by the executions do they trigger the rule
            var inner = Samples.Plan(Samples.Example05).AllOperators.First(o => o.Warnings.Any(x => x.Type == "ResidualIO") && o.EstimateExecutions > 1);
            Assert.IsTrue(inner.EstimateRowsReadTotal > inner.EstimateRowsTotal * Thresholds.ResidualReadFactor, "node " + inner.NodeId);
        }

        [TestMethod]
        public void Warnings_AreCountedOnThePlanTheStatementAndTheOperator()
        {
            // Spills come from the XML, with SSMS wording
            var spill = Samples.Plan(Samples.Actual);
            Assert.IsTrue(spill.AllWarnings().Any(x => x.Type == "SpillToTempDb" && !x.Derived));
            var example = Samples.Plan(Samples.Example02);
            Assert.IsTrue(example.AllWarnings().Any(x => x.Type == "OptimizerEarlyAbort" && x.Derived));

            // Each warning is counted where the grids count: the plan, its statement, its operator (when it has one)
            foreach (var plan in new[] { spill, example, Samples.Plan(Samples.Estimated) })
            {
                var expected = plan.Statements.Sum(s => s.Warnings.Count + s.Operators.Sum(o => o.Warnings.Count));
                Assert.AreEqual(expected, plan.AllWarnings().Count(), "AllWarnings covers statement and operator warnings");
                Assert.AreEqual(expected, plan.Statements.Sum(s => s.WarningCount));
                foreach (var x in plan.AllWarnings())
                {
                    Assert.IsNotNull(x.Statement, "warning -> statement link");
                    Assert.IsFalse(string.IsNullOrEmpty(x.Type) || string.IsNullOrEmpty(x.Message), x.Type + ": " + x.Message);
                    if (x.NodeId.HasValue) Assert.IsTrue(x.Statement.Operators.Any(o => o.NodeId == x.NodeId && o.Warnings.Contains(x)), x.Type + " points at an operator that carries it");
                }
            }
        }

        [TestMethod]
        public void ExpensiveLookup_IsRaisedByManyExecutions()
        {
            // Many executions of a lookup
            var patched = PlanParser.Parse(Samples.FirstStatement(Samples.Actual).Patch("ActualExecutions=\"48\"", "ActualExecutions=\"" + (Thresholds.LookupExecutions * 2).ToString("0") + "\""));
            var lookup = patched.AllOperators.Single(o => o.Lookup);
            Assert.IsTrue(lookup.Warnings.Any(x => x.Type == "ExpensiveLookup"), string.Join(", ", lookup.Warnings.Select(x => x.Type)));
            Assert.AreEqual(DiagramIcons.Overlay.Warning, DiagramIcons.WarningBadge(lookup.Warnings), "the warning badge, on the diagram and in the grids");
        }

        #endregion

        #region Table accesses

        [TestMethod]
        public void TableAccesses_OneRowPerOperator()
        {
            long written = 0;
            foreach (var name in Samples.PlanFiles)
            {
                var plan = Samples.Plan(name);
                foreach (var st in plan.Statements)
                {
                    var withObject = st.Operators.Where(o => (o.Object != null && (!string.IsNullOrEmpty(o.Object.Table) || !string.IsNullOrEmpty(o.Object.Index))) || TableAccess.ReadsWorktable(o)).ToList();
                    var access = st.TableAccesses();
                    CollectionAssert.AreEquivalent(withObject, access.Select(a => a.Operators.Single()).ToList(), name + ": every object operator and every spool is a row of its own");
                    Assert.AreEqual(withObject.Sum(o => o.ActualLogicalReads ?? 0), access.Sum(a => a.ActualLogicalReads ?? 0), name + ": logical reads add up");
                    Assert.AreEqual(withObject.Where(o => o.Modifies).Sum(o => o.ActualRows ?? 0), access.Sum(a => a.ActualRowsWritten ?? 0), name + ": rows written are the modifying operators' rows");
                    written += access.Sum(a => a.ActualRowsWritten ?? 0);
                    Assert.AreEqual(withObject.Sum(o => o.CostPercent), access.Sum(a => a.CostPercent), 1e-6, name + ": statement-level cost shares add up");
                    Assert.IsTrue(access.Where(a => !a.IsWorktable).All(a => (a.Operators[0].Object.Table ?? a.Operators[0].Object.Index) == a.Table && (a.Operators[0].Object.Table == null ? "" : a.Operators[0].Object.Index ?? "") == (a.Index ?? "")), name + ": a row names its operator's table and index");
                    for (var i = 1; i < access.Count; i++) Assert.IsTrue((access[i - 1].ActualLogicalReads ?? -1) >= (access[i].ActualLogicalReads ?? -1), name + ": biggest readers first");
                    Assert.IsTrue(access.All(a => !string.IsNullOrEmpty(a.Name) && !string.IsNullOrEmpty(a.Operation)), name + ": every row has a name and an operation");
                }
                // Shares are of the sum of all operators' own costs, so within 100 even where showplan's subtree costs
                // are inconsistent (Example_01: a Concatenation under a row goal costs 5122, its Nested Loops input
                // 530958, so the operators add up to 187 % of the root)
                foreach (var st in plan.Statements)
                    Assert.IsTrue(st.TableAccesses().Sum(a => a.CostPercent) <= 100.0001, name + ": cost shares are relative to the statement: " + st.TableAccesses().Sum(a => a.CostPercent));
            }
            Assert.IsTrue(written > 0, "the samples write rows (INSERT INTO #temp tables)");
        }

        [TestMethod]
        public void TableAccesses_GroupedPerIndexAndPerTable()
        {
            var counted = false;
            foreach (var name in Samples.PlanFiles)
                foreach (var st in Samples.Plan(name).Statements)
                {
                    var single = st.TableAccesses();
                    var byIndex = st.TableAccesses(TableGrouping.Index);
                    var byTable = st.TableAccesses(TableGrouping.Table);
                    foreach (var rows in new[] { byIndex, byTable })
                    {
                        CollectionAssert.AreEquivalent(single.Select(a => a.Operators.Single()).ToList(), rows.SelectMany(a => a.Operators).ToList(), name + ": the same operators, each in one row");
                        Assert.AreEqual(single.Sum(a => a.ActualLogicalReads ?? 0), rows.Sum(a => a.ActualLogicalReads ?? 0), name + ": logical reads add up");
                        Assert.AreEqual(single.Sum(a => a.ActualReadAheads ?? 0), rows.Sum(a => a.ActualReadAheads ?? 0), name + ": read-ahead reads add up");
                        Assert.AreEqual(single.Sum(a => a.LookupExecutions), rows.Sum(a => a.LookupExecutions), 1e-6, name + ": lookups add up");
                        for (var i = 1; i < rows.Count; i++) Assert.IsTrue((rows[i - 1].ActualLogicalReads ?? -1) >= (rows[i].ActualLogicalReads ?? -1), name + ": biggest readers first");
                    }
                    Assert.IsTrue(byIndex.Count <= single.Count && byTable.Count <= byIndex.Count, name + ": fewer rows as they group");
                    foreach (var a in byIndex.Where(x => !x.IsWorktable))
                        Assert.IsTrue(a.Operators.All(o => o.Object.Table == a.Operators[0].Object.Table && o.Object.Index == a.Operators[0].Object.Index), name + ": an index's row has its operators");
                    foreach (var a in byTable.Where(x => !x.IsWorktable && x.Index != null))
                        Assert.IsTrue(a.Operators.Where(o => o.Object.Index != null).All(o => a.Index.Split(new[] { ", " }, StringSplitOptions.None).Contains(o.Object.Index)), name + ": a table's row lists its indexes: " + a.Index);
                    counted |= byIndex.Any(a => a.Operation.Contains(" ×")) && byTable.Any(a => a.Index != null && a.Index.Contains(", "));
                }
            Assert.IsTrue(counted, "the samples have an index read twice and a table read through two indexes");
        }

        [TestMethod]
        public void TableAccesses_KeyLookupRow()
        {
            var st = Samples.Plan(Samples.Actual).Statements[0];
            Assert.AreEqual(48, st.LookupExecutions, "the Statements grid's Lookups: the one Key Lookup ran 48 times");
            var lookup = st.TableAccesses().Single(a => a.LookupExecutions > 0);
            Assert.AreEqual(48, lookup.LookupExecutions, "Lookups: the executions of the lookup, not the count of lookups");
            Assert.AreEqual("Key Lookup", lookup.Operation);
            Assert.AreEqual("Clustered", lookup.IndexKind);
            Assert.IsTrue(lookup.Name.Contains("."), "schema.table");
        }

        [TestMethod]
        public void TableAccesses_SpoolsCursorWorktablesAndFunctions()
        {
            // Spools are worktable rows, one per operator; cursor worktables and TVFs are rows of their own kind
            var example = Samples.Plan(Samples.Example02);
            var spools = example.AllOperators.Where(TableAccess.IsSpool).ToList();
            Assert.IsTrue(spools.Count > 0, "the example has spools");
            var rows = example.Statements.SelectMany(s => s.TableAccesses()).ToList();
            var spoolRows = rows.Where(a => a.IndexKind == "Spool").ToList();
            Assert.AreEqual(spools.Count, spoolRows.Count, "one row per spool");
            Assert.IsTrue(spoolRows.All(a => a.IsWorktable && a.Name == "Worktable (tempdb)" && a.Operation.Contains("Spool")));
            Assert.AreEqual(spools.Sum(o => o.ActualLogicalReads ?? 0), spoolRows.Sum(a => a.ActualLogicalReads ?? 0), "their reads are the spools' reads");
            var cwt = rows.Where(a => a.Name == "[tempdb].[CWT_PrimaryKey]").ToList();
            Assert.IsTrue(cwt.Count > 0, "the cursor worktable (Object with an index and no table) is a row: " + string.Join(" | ", rows.Select(a => a.Name)));
            Assert.IsTrue(cwt.All(a => a.IsWorktable) && cwt.Sum(a => a.ActualLogicalReads ?? 0) > 0 && cwt.Count >= 3, string.Join(" | ", cwt.Select(a => a.Operation)));
            Assert.IsTrue(rows.Any(a => a.IndexKind == "Table-valued function" && a.Name.Contains("STRING_SPLIT")), "a TVF says what it is");
        }

        #endregion
    }
}
