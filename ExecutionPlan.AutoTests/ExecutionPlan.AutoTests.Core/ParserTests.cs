using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ExecutionPlan.Core;
using ExecutionPlan.Core.Diagram;

namespace ExecutionPlan.Tests
{
    // PlanParser: the model it builds from every sample, the attributes that are easy to misread, its error contract
    [TestClass]
    public class ParserTests
    {
        #region Samples

        [TestMethod]
        public void EverySample_ParsesIntoAConsistentTree()
        {
            foreach (var name in Samples.PlanFiles)
            {
                var plan = Samples.Plan(name);
                Assert.IsTrue(plan.Statements.Count > 0, name + ": no statements");
                for (var i = 0; i < plan.Statements.Count; i++)
                {
                    var st = plan.Statements[i];
                    Assert.AreEqual(i, st.Index, name + ": Index is the position");
                    Assert.AreSame(plan, st.Plan, name + ": statement -> plan link");
                    if (st.Root == null) { Assert.AreEqual(0, st.Operators.Count, name + ": a statement without a plan has no operators"); continue; }
                    Assert.IsNull(st.Root.Parent, name + ": the root has no parent");
                    Assert.AreEqual(st.Operators.Count, st.Operators.Select(o => o.NodeId).Distinct().Count(), name + ": node ids unique within statement " + st.StatementId);
                    Assert.AreEqual(1, st.Operators.Count(o => o.Parent == null), name + ": exactly one root in statement " + st.StatementId);
                    foreach (var op in st.Operators)
                    {
                        Assert.AreSame(st, op.Statement, name + ": operator -> statement link");
                        foreach (var c in op.Children) Assert.AreSame(op, c.Parent, name + ": child -> parent link");
                        var index = st.Operators.ToList(); Assert.IsTrue(op.Children.All(c => index.IndexOf(c) < index.IndexOf(op)), name + ": operators are in post-order, children before their parent (node " + op.NodeId + ")");
                        Assert.AreEqual(Math.Max(0, op.SubtreeCost - op.Children.Sum(c => c.SubtreeCost)), op.OperatorCost, 1e-9, name + ": the operator's own cost is its subtree minus its inputs, never negative (node " + op.NodeId + ")");
                        Assert.IsTrue(op.CostPercent >= 0 && op.CostPercent <= 100.0001, name + ": cost share within 0..100 (node " + op.NodeId + ": " + op.CostPercent + ")");
                        Assert.IsTrue(op.DefinedValues.All(l => l.Length <= 400), name + ": defined values are cut at 400 characters, not dropped");
                        if (op.ActualExecutions == 0) Assert.IsFalse(op.Warnings.Any(w => w.Type == "ExpensiveScan" || (w.Type == "Spool" && op.PhysicalOp == "Index Spool")), name + ": a branch that never ran is no expensive scan and no index spool to flag (node " + op.NodeId + ")");
                        if (op.Stack != true && (op.PhysicalOp == "Table Spool" || op.PhysicalOp == "Index Spool" && op.ActualExecutions != 0)) Assert.IsTrue(op.Warnings.Any(w => w.Type == "Spool" && w.Derived), name + ": a table spool, or an index spool that ran, is flagged unless it is a recursive CTE's (node " + op.NodeId + ")");
                    }
                    Assert.IsTrue(st.Operators.Sum(o => o.OperatorCost) >= st.Root.SubtreeCost - 1e-9, name + ": operator costs add up to at least the root's subtree cost (clamping at 0 can only add)");
                    Assert.AreEqual(st.SubtreeCost, st.Root.SubtreeCost, 1e-9, name + ": the statement cost is the root's subtree cost");
                    Assert.AreEqual(st.Operators.Sum(o => o.OperatorCost), st.OperatorCostTotal, 1e-9, name + ": the statement's operator cost total is the sum of the operators' own costs");
                    if (st.OperatorCostTotal > 0) Assert.AreEqual(100.0, st.Operators.Sum(o => o.CostPercent), 1e-6, name + ": operator cost shares add up to 100 (Plan Explorer style: of the operators' sum, not of the root's subtree cost)");
                }
            }
        }

        [TestMethod]
        public void KeyLookup_HasTheExpectedFigures()
        {
            var key = PlanParser.Parse(KeyXml);
            Assert.AreEqual(1, key.Statements.Count);
            Assert.AreEqual(7, key.AllOperators.Count());
            Assert.IsTrue(key.IsActual, "runtime counters make it an actual plan");
            var lookup = key.AllOperators.Single(o => o.Lookup);
            Assert.IsTrue(lookup.IsKeyLookup && lookup.LookupKind == "Key Lookup", "a lookup into a clustered index is a Key Lookup");
            Assert.AreEqual(1, key.Statements[0].ActualRows, "rows of the root");
            Assert.AreEqual("SELECT", key.Statements[0].StatementType);
            Assert.IsTrue(key.Statements[0].StatementText.StartsWith("SELECT @From"), key.Statements[0].StatementText);
        }

        [TestMethod]
        public void Example_02_HasTheExpectedFigures()
        {
            var example = Samples.Plan(Samples.Example02);
            Assert.AreEqual(8, example.Statements.Count, "the example holds eight statements");
            Assert.AreEqual(256, example.AllOperators.Count(), "with 256 operators");
            Assert.AreEqual(14, example.AllOperators.Count(o => o.ActualExecutionMode == "Batch"), "batch-mode operators come from RunTimeCountersPerThread/@ActualExecutionMode");
            Assert.IsTrue(example.AllOperators.Where(o => o.ActualRows.HasValue && !o.ActualRowsInherited).All(o => o.ActualExecutionMode == "Row" || o.ActualExecutionMode == "Batch"), "counters of its own come with the mode; inherited rows (Compute Scalar without RunTimeInformation) do not");
            Assert.IsTrue(example.AllOperators.Where(o => o.ActualExecutionMode == "Batch").All(o => o.ExecutionMode == "Batch"), "the effective mode follows the actual one");
            Assert.IsTrue(example.Statements.Any(s => s.Waits.Count > 0 && s.TopWait != null && s.TotalWaitMs > 0), "WaitStats are read");
            Assert.IsTrue(example.Statements.Any(s => s.MemoryGrant?.MemoryGrantFeedbackAdjusted == "No: First Execution"), "IsMemoryGrantFeedbackAdjusted is a state text, not a bool");
            Assert.IsTrue(example.Statements.All(s => s.OptimizationLevel == "FULL" || s.OptimizationLevel == "TRIVIAL"));
            Assert.IsTrue(example.Statements.Any(s => !string.IsNullOrEmpty(s.QueryHash) && !string.IsNullOrEmpty(s.QueryPlanHash)));
        }

        [TestMethod]
        public void TableSpool_IsFlagged_AlsoWhenItNeverRan()
        {
            var example = Samples.Plan(Samples.Example02);
            // Eager Table Spool of the example ran 652 times: flagged with its rows and executions; patched never to
            // have run it is still flagged (a Table Spool always is), saying so
            var spool = example.AllOperators.Single(o => o.PhysicalOp == "Table Spool" && o.NodeId == 29);
            var spoolWarning = spool.Warnings.Single(w => w.Type == "Spool");
            Assert.IsTrue(spoolWarning.Message.StartsWith("Table Spool (Eager Spool) writes its input to a worktable in tempdb") && spoolWarning.Message.Contains("553,548 rows over 652 executions") && spoolWarning.Message.Contains("eager spool"), spoolWarning.Message);
            Assert.IsNotNull(DiagramIcons.WarningBadge(spool.Warnings), "and wears the warning badge, on the diagram and in the grids");
            var notRun = PlanParser.Parse(Samples.Text(Samples.Example02).PatchRegex("ActualRewinds=\"651\" ActualRows=\"553548\" ActualRowsRead=\"553548\" Batches=\"0\" ActualEndOfScans=\"652\" ActualExecutions=\"652\"", "ActualRewinds=\"0\" ActualRows=\"0\" ActualRowsRead=\"0\" Batches=\"0\" ActualEndOfScans=\"0\" ActualExecutions=\"0\""));
            var notRunWarning = notRun.AllOperators.Single(o => o.PhysicalOp == "Table Spool" && o.NodeId == 29 && o.Statement.StatementId == spool.Statement.StatementId).Warnings.Single(w => w.Type == "Spool");
            Assert.IsTrue(notRunWarning.Message.Contains("did not run in this execution"), notRunWarning.Message);
        }

        [TestMethod]
        public void LooksLikePlan_ReadsTheRootOnly()
        {
            var text = KeyXml;
            Assert.IsTrue(PlanParser.LooksLikePlan(text), "a plan");
            Assert.IsTrue(PlanParser.LooksLikePlan("\uFEFF \r\n" + text), "after a BOM and whitespace");
            Assert.IsTrue(PlanParser.LooksLikePlan(text.Substring(0, text.IndexOf("<QueryPlan", StringComparison.Ordinal))), "cut after the start: the start alone is read");
            foreach (var other in new[] { null, "", "  ", "\uFEFF", "\uFEFF \r\n", "SELECT 1", "<root/>", "<ShowPlan", "{ \"ShowPlanXML\": 1 }" })
                Assert.IsFalse(PlanParser.LooksLikePlan(other), "not a plan: " + other);
        }

        #endregion

        #region Statement properties and warnings

        [TestMethod]
        public void SqlServerVersion_ComesFromTheBuild()
        {
            var key = Samples.Plan(Samples.Actual);
            var example = Samples.Plan(Samples.Example02);
            // Server that produced the plan, for the status bar
            Assert.AreEqual("SQL Server 2019 (15.0.4470.1)", example.SqlServerVersion);
            Assert.AreEqual("SQL Server 2022 (16.0.4335.5)", key.SqlServerVersion);
            Assert.AreEqual("SQL Server 2008 R2", PlanDocument.SqlServerName("10.50.6000.34"));
            Assert.AreEqual("SQL Server 2008", PlanDocument.SqlServerName("10.0.6000.29"));
            Assert.IsNull(PlanDocument.SqlServerName("99.0.1.1"));
            Assert.AreEqual("SQL Server build 99.0.1.1", PlanParser.Parse(KeyXml.Patch("Build=\"16.0.4335.5\"", "Build=\"99.0.1.1\"")).SqlServerVersion);
            Assert.IsNull(PlanParser.Parse(KeyXml.Patch(" Build=\"16.0.4335.5\"", "")).SqlServerVersion, "no Build, nothing to show");
        }

        [TestMethod]
        public void HashSpill_IsAWarning_AndTheDurationIsTheRoots()
        {
            var spill = PlanParser.Parse(Samples.WithoutQueryTimeStats(Samples.Actual)).Statements.Single(s => s.Operators.Any(o => o.Warnings.Any(w => w.Type == "HashSpillDetails")));
            Assert.IsTrue(spill.Warnings.Concat(spill.Operators.SelectMany(o => o.Warnings)).Any(w => w.Type == "SpillToTempDb" && w.Message.IndexOf("spill", StringComparison.OrdinalIgnoreCase) >= 0), "the hash spill is a warning in SSMS wording");
            Assert.IsNull(spill.ElapsedTimeMs, "QueryTimeStats taken out");
            Assert.AreEqual(spill.Root.ElapsedCumulativeMs, spill.DurationMs, "so the statement duration is the root's cumulative time, the same the diagram shows");
            Assert.AreEqual(spill.Root.CpuCumulativeMs, spill.CpuMs);
        }

        [TestMethod]
        public void SortSpill_HasItsOwnWording()
        {
            // The MERGE's sort
            var sortWarning = Samples.Plan(Samples.Actual).AllWarnings().First(w => w.Type == "SortSpillDetails");
            Assert.IsTrue(sortWarning.Message.StartsWith("Sort wrote ") && sortWarning.Message.Contains("pages from tempdb"), sortWarning.Message);
        }

        [TestMethod]
        public void ServerWarnings_WordingAndGroups()
        {
            string Column(string table, string column, string alias) =>
                "<ColumnReference Database=\"[DB]\" Schema=\"[dbo]\" Table=\"[" + table + "]\"" + (alias == null ? "" : " Alias=\"[" + alias + "]\"") + " Column=\"" + column + "\" />";
            string Convert(string issue, string column) => "<PlanAffectingConvert ConvertIssue=\"" + issue + "\" Expression=\"CONVERT(int,[" + column + "],0)\" />";
            var plan = PlanParser.Parse(KeyXml.PatchRegex("(<RelOp [^>]*>)", "$1<Warnings SpatialGuess=\"1\" FullUpdateForOnlineIndexBuild=\"true\">"
                + "<ColumnsWithNoStatistics>" + Column("Events", "At", "T7") + Column("Events", "Id", "T8") + "</ColumnsWithNoStatistics>"
                + "<ColumnsWithNoStatistics>" + Column("Events", "At", "T7") + Column("Users", "Name", null) + "</ColumnsWithNoStatistics>"
                + "<ColumnsWithStaleStatistics>" + Column("T", "C", null) + "</ColumnsWithStaleStatistics>"
                + Convert("Cardinality Estimate", "a") + Convert("Seek Plan", "b") + Convert("Cardinality Estimate", "c") + Convert("Cardinality Estimate", "a")
                + "<HashSpillDetails GrantedMemoryKb=\"997376\" UsedMemoryKb=\"512\" WritesToTempDb=\"19320\" ReadsFromTempDb=\"19320\" />"
                + "<ExchangeSpillDetails WritesToTempDb=\"1200\" />"
                + "<MemoryGrantWarning GrantWarningKind=\"Excessive Grant\" RequestedMemory=\"72688\" GrantedMemory=\"72688\" MaxUsedMemory=\"2640\" /></Warnings>"));
            var texts = plan.Statements[0].Root.Warnings.Where(w => !w.Derived).Select(w => w.Message).ToList();
            CollectionAssert.AreEqual(new[]
            {
                "Spatial guess: the optimizer guessed how many rows match a spatial predicate, so the row estimates may be far off",
                "Full update for an online index build: an index of the table is being built online, so the plan updates whole rows, not only the changed columns",
                "Columns With No Statistics: T7.At, T8.Id, Users.Name",
                "Columns With Stale Statistics: T.C",
                "Type conversion in expressions may affect \"Cardinality Estimate\" in query plan choice: CONVERT(int,[a],0), CONVERT(int,[c],0)",
                "Type conversion in expression may affect \"Seek Plan\" in query plan choice: CONVERT(int,[b],0)",
                "Hash wrote 19,320 pages to and read 19,320 pages from tempdb with granted memory 974 MB and used memory 512 KB",
                "Parallelism wrote 1,200 pages to tempdb: the exchange of rows between the threads ran out of memory and spilled",
                "The query memory grant detected \"Excessive Grant\", which may impact the reliability. Grant size: Initial 70.98 MB, Final 70.98 MB, Used 2.58 MB"
            }, texts, string.Join("\n", texts));
        }

        [TestMethod]
        public void RootWithoutCounters_InheritsRows_AndCostSharesAddUp()
        {
            // Root Compute Scalar has no RunTimeInformation (its expressions are evaluated later): it inherits rows and
            // executions from its input, so the statement shows the 150 rows returned, not the 18,707 estimated; other
            // counters stay unknown and nothing is warned about twice
            var deferred = Samples.Plan(Samples.Example01).Statements[0];
            Assert.AreEqual("Compute Scalar", deferred.Root.PhysicalOp);
            Assert.IsTrue(deferred.Root.ActualRowsInherited, "no counters of its own");
            Assert.AreEqual(150, deferred.ActualRows, "rows of the root come from its input");
            Assert.AreEqual(1, deferred.Root.ActualExecutions);
            Assert.IsNull(deferred.Root.ActualLogicalReads, "only rows and executions are inherited");
            Assert.IsFalse(deferred.Root.Warnings.Any(w => w.Type == "CardinalityEstimate"), "the misestimate is reported on the input, not again on the inheriting operator");
            Assert.IsFalse(deferred.Root.Children[0].Warnings.Any(w => w.Type == "CardinalityEstimate"), "nor on the Nested Loops below it: it carries on a misestimate that starts further down");
            Assert.IsTrue(deferred.Operators.Single(o => o.NodeId == 5).Warnings.Any(w => w.Type == "CardinalityEstimate"), "the Filter of node 5 is where it starts: 18,707 rows estimated, 37 came out");
            Assert.IsTrue(deferred.Operators.Where(o => !o.ActualRowsInherited).All(o => o.ActualRows.HasValue), "every other operator has counters of its own");
            // Showplan's subtree costs are inconsistent here (node 28 Concatenation 5122.81 over node 31 Nested Loops
            // 530958): the operators add up to 187 % of the root, so the two heavy seeks share the cost about half and half
            Assert.IsTrue(deferred.OperatorCostTotal > deferred.SubtreeCost * 1.8, deferred.OperatorCostTotal + " vs " + deferred.SubtreeCost);
            var heavySeeks = deferred.Operators.Where(o => o.NodeId == 27 || o.NodeId == 33).ToList();
            Assert.IsTrue(heavySeeks.All(o => o.CostPercent > 47 && o.CostPercent < 48), string.Join(", ", heavySeeks.Select(o => o.NodeId + "=" + o.CostPercent.ToString("0.0"))));
        }

        [TestMethod]
        public void SetOptions_TraceFlags_AndStatisticsUsed()
        {
            var deferred = Samples.Plan(Samples.Example01).Statements[0];
            var key = Samples.Plan(Samples.Actual2008R2);
            // Plan of SQL Server 2019
            CollectionAssert.AreEqual(new[] { "ANSI_NULLS", "ANSI_PADDING", "ANSI_WARNINGS", "ARITHABORT", "CONCAT_NULL_YIELDS_NULL", "NUMERIC_ROUNDABORT", "QUOTED_IDENTIFIER" }, deferred.SetOptions.Select(o => o.Key).ToList());
            Assert.AreEqual("true", deferred.SetOptions.Single(o => o.Key == "ARITHABORT").Value);
            Assert.AreEqual("false", deferred.SetOptions.Single(o => o.Key == "NUMERIC_ROUNDABORT").Value);
            Assert.AreEqual("3226 (Global)", string.Join(", ", deferred.CompileTimeTraceFlags), "compile-time trace flags");
            Assert.AreEqual("3226 (Global)", string.Join(", ", deferred.RuntimeTraceFlags), "run-time trace flags");
            Assert.AreEqual(36, deferred.StatisticsUsed.Count, "statistics the optimizer loaded");
            var firstStat = deferred.StatisticsUsed[0];
            Assert.AreEqual("[dbo]", firstStat.Schema);
            Assert.AreEqual("[tblQAEvents]", firstStat.Table);
            Assert.AreEqual("[DB]", firstStat.Database);
            Assert.AreEqual("[_WA_Sys_QATypeID_19AACF41]", firstStat.Statistics);
            Assert.AreEqual(7676, firstStat.ModificationCount);
            Assert.AreEqual(1.15149, firstStat.SamplingPercent.Value, 1e-9);
            Assert.AreEqual(new DateTime(2026, 9, 23, 7, 23, 40, 950), firstStat.LastUpdate, "the server's local time, as written");
            // A temporary table: tempdb's name of it in the statistics, the statement's in the operators
            var temp = Samples.Plan(Samples.Actual).Statements.SelectMany(s => s.StatisticsUsed.Where(u => u.Statistics == "[IX_Orders_Territory]").Select(u => new { Statement = s, Used = u })).First();
            StringAssert.StartsWith(temp.Used.Table, "[#Orders____");
            Assert.IsTrue(temp.Statement.HasOperatorOnIndexOf(temp.Used), "in use");
            Assert.AreEqual("[#Orders]", temp.Statement.OperatorsOnIndexOf(temp.Used).First().Object.Table);
            Assert.AreEqual(7, key.Statements[0].SetOptions.Count, "every plan carries the set options");
            Assert.AreEqual(0, key.Statements[0].CompileTimeTraceFlags.Count + key.Statements[0].RuntimeTraceFlags.Count + key.Statements[0].StatisticsUsed.Count, "an older plan has neither trace flags nor statistics usage");
        }

        [TestMethod]
        public void UdfTimes_AreReadWhenPresent()
        {
            var deferred = Samples.Plan(Samples.Example01).Statements[0];
            // UDF time (attributes of QueryTimeStats since SQL Server 2017): absent here, read when there
            Assert.IsNull(deferred.UdfCpuTimeMs); Assert.IsNull(deferred.UdfElapsedTimeMs);
            var withUdf = PlanParser.Parse(Samples.Text(Samples.Example01).Patch("<QueryTimeStats CpuTime=\"474\" ElapsedTime=\"480\"", "<QueryTimeStats CpuTime=\"474\" ElapsedTime=\"480\" UdfCpuTime=\"12\" UdfElapsedTime=\"34\"")).Statements[0];
            Assert.AreEqual(12, withUdf.UdfCpuTimeMs); Assert.AreEqual(34, withUdf.UdfElapsedTimeMs);
            Assert.AreEqual(474, withUdf.CpuTimeMs, "the totals are untouched");
            var udfRows = DiagramData.Tooltip(withUdf).Props.Select(p => p.Key + ": " + p.Value).ToList();
            var udfAt = udfRows.IndexOf("UDF Elapsed Time: 34");
            Assert.IsTrue(udfAt >= 0 && udfRows.IndexOf("UDF CPU Time: 12") == udfAt + 1, "and the statement tooltip shows them, side by side: " + string.Join(" | ", udfRows));
        }

        [TestMethod]
        public void EstimatedPlan_HasNoRuntimeFigures()
        {
            var estimated = Samples.Plan(Samples.Estimated).Statements[0];
            Assert.IsFalse(estimated.IsActual, "an estimated plan has no runtime counters");
            Assert.IsNull(estimated.DurationMs);
            Assert.IsNull(estimated.TotalLogicalReads);
        }

        #endregion

        #region Times

        [TestMethod]
        public void CumulativeTimes_AddUpRightToLeft()
        {
            foreach (var name in new[] { Samples.Example01, Samples.Example02, Samples.Actual })
                foreach (var op in Samples.Plan(name).AllOperators.Where(o => o.CpuCumulativeMs.HasValue || o.ElapsedCumulativeMs.HasValue))
                {
                    var batch = op.ActualExecutionMode == "Batch";
                    var exchange = op.PhysicalOp == "Parallelism";
                    // What a row-mode operator's own threads spent in an input: its inclusive figure, a batch-mode
                    // input's cumulative one
                    long Inner(PlanOperator c, long? reported, long? cumulative) => c.ActualExecutionMode != "Batch" && reported.HasValue ? reported.Value : cumulative ?? 0;
                    if (op.CpuCumulativeMs.HasValue)
                    {
                        // CPU adds up across threads: the own step plus every input's cumulative CPU
                        var kids = op.Children.Sum(c => c.CpuCumulativeMs ?? 0);
                        var inner = exchange ? 0 : op.Children.Sum(c => Inner(c, c.ActualCpuMs, c.CpuCumulativeMs));
                        var step = batch ? op.ActualCpuMs ?? 0 : op.ActualCpuMs.HasValue ? Math.Max(0, op.ActualCpuMs.Value - inner) : 0;
                        Assert.AreEqual(step, op.CpuStepMs, name + ": the CPU step, node " + op.NodeId + (batch ? " (batch)" : " (row)"));
                        Assert.AreEqual(step + kids, op.CpuCumulativeMs, name + ": cumulative CPU, node " + op.NodeId);
                    }
                    if (op.ElapsedCumulativeMs.HasValue)
                    {
                        // Elapsed: batch mode adds the inputs to the own share, row mode includes all the inputs it called
                        var kidsMax = op.Children.Count == 0 ? 0 : op.Children.Max(c => c.ElapsedCumulativeMs ?? 0);
                        var kidsSum = op.Children.Sum(c => c.ElapsedCumulativeMs ?? 0);
                        var inner = op.Children.Sum(c => Inner(c, c.ActualElapsedMs, c.ElapsedCumulativeMs));
                        Assert.AreEqual(batch ? (op.ActualElapsedMs ?? 0) + kidsSum : Math.Max(op.ActualElapsedMs ?? 0, kidsMax), op.ElapsedCumulativeMs, name + ": cumulative elapsed, node " + op.NodeId);
                        Assert.AreEqual(batch ? op.ActualElapsedMs ?? 0 : op.ActualElapsedMs.HasValue ? Math.Max(0, op.ActualElapsedMs.Value - inner) : 0, op.ElapsedStepMs, name + ": the elapsed step, node " + op.NodeId);
                        Assert.IsTrue(op.Children.All(c => (c.ElapsedCumulativeMs ?? 0) <= op.ElapsedCumulativeMs), name + ": elapsed never shrinks towards the root (node " + op.NodeId + ")");
                    }
                }

            // Example_01 (serial): the top Nested Loops (node 1) took 478 ms, its inputs 149 and 329: nothing of its own
            var root = Samples.Plan(Samples.Example01).Statements[0].Operators.Single(o => o.NodeId == 1);
            Assert.AreEqual(478L, root.ActualElapsedMs);
            Assert.AreEqual(0L, root.ElapsedStepMs, "the inputs' times are summed, not the slower one taken");
            // Parallel INSERT without QueryTimeStats: each branch's CPU is on its own threads; the aggregating Hash
            // Match is 83 ms over its exchange's 0, the statement's CPU is every branch's
            var parallel = PlanParser.Parse(Samples.WithoutQueryTimeStats(Samples.Actual)).Statements.Single(s => s.StatementId == 5);
            Assert.AreEqual(83L, parallel.Operators.Single(o => o.NodeId == 6).CpuStepMs, "the Hash Match's own CPU");
            Assert.AreEqual(7L, parallel.Operators.Single(o => o.NodeId == 6).ElapsedStepMs, "the Hash Match's own time: 37 less its exchange's 30");
            Assert.AreEqual(218L, parallel.CpuMs, "the statement's CPU: all the branches");
        }

        [TestMethod]
        public void ParallelBranches_AddThreadZerosOffset_AndTheGatherDoesNotCountItTwice()
        {
            // Parallel INSERT (SQL Server 2022, DOP 12, row mode): the top branch's thread 0 holds 38 ms, its slowest
            // worker 7; the Gather Streams over it reports 84 ms in a query of 47 (QueryTimeStats)
            var st = Samples.Plan(Samples.Actual).Statements.Single(s => s.StatementId == 5);
            Assert.AreEqual(47L, st.ElapsedTimeMs);
            var aggregate = st.Operators.Single(o => o.NodeId == 2);
            Assert.AreEqual(38L + 7, aggregate.ActualElapsedMs, "a parallel branch: thread 0's offset plus the slowest worker");
            var gather = st.Operators.Single(o => o.NodeId == 1);
            Assert.AreEqual("Gather Streams", gather.LogicalOp);
            Assert.AreEqual(84L - 38, gather.ActualElapsedMs, "the Gather's own figure counted the branch's offset a second time");
            Assert.IsTrue(Math.Abs(st.Root.ElapsedCumulativeMs.Value - st.ElapsedTimeMs.Value) <= 1, "the root comes out at the query's elapsed time: " + st.Root.ElapsedCumulativeMs);
            Assert.IsTrue(gather.ElapsedStepMs <= 1, "gathering 2,446 rows takes no time of its own: " + gather.ElapsedStepMs);
            var heaviest = st.Operators.OrderByDescending(o => o.ElapsedStepMs ?? 0).First();
            Assert.AreEqual("Clustered Index Scan", heaviest.PhysicalOp, "the heaviest operator by duration is the scan of SalesOrderDetail, not an exchange");

            // Properties panel: the threads add up to the figure, the Gather's thread keeps what the plan says
            var threads = PlanProperties.OfOperator(aggregate).Single(r => r.Name == "Actual Elapsed Time").Children;
            Assert.AreEqual("Thread 0 (offset)", threads[0].Name);
            Assert.AreEqual(100.0, threads[0].Share.Value + threads.Skip(1).Max(t => t.Share.Value), 0.05, "offset + slowest worker = the operator's time");
            var gatherRows = PlanProperties.OfOperator(gather).Single(r => r.Name == "Actual Elapsed Time").Children;
            CollectionAssert.AreEqual(new[] { "Thread 0", "Offset counted twice" }, gatherRows.Select(r => r.Name).ToList());
            Assert.AreEqual(Figures.Duration(84), gatherRows[0].Value, "the Gather's thread as the plan reports it");
            Assert.AreEqual("−" + Figures.Duration(38), gatherRows[1].Value);
        }

        #endregion

        #region Optimizer, lookups and estimates

        [TestMethod]
        public void OptimizerEarlyAbort_TimeOutIsAWarning_GoodEnoughIsNot()
        {
            // TimeOut is a derived warning of the statement, GoodEnoughPlanFound is none
            var example = Samples.Plan(Samples.Example02);
            var timedOut = example.Statements.Where(s => s.EarlyAbortReason == "TimeOut").ToList();
            Assert.AreEqual(2, timedOut.Count, "the example has two statements the optimizer gave up on");
            foreach (var s in timedOut)
            {
                var w = s.Warnings.Single(x => x.Type == "OptimizerEarlyAbort");
                Assert.IsTrue(w.Derived && w.NodeId == null && w.Message.Contains("timeout"), w.Message);
            }
            foreach (var s in example.Statements.Where(s => s.EarlyAbortReason == "GoodEnoughPlanFound"))
                Assert.IsFalse(s.Warnings.Any(x => x.Type == "OptimizerEarlyAbort"), "GoodEnoughPlanFound is normal");
        }

        [TestMethod]
        public void KeyLookup_VersusRidLookup()
        {
            // Same Lookup="true" operator against a heap
            var xml = KeyXml;
            var rid = PlanParser.Parse(xml.Patch("IndexKind=\"Clustered\"", "IndexKind=\"Heap\"")).AllOperators.Single(o => o.Lookup);
            Assert.IsFalse(rid.IsKeyLookup);
            Assert.AreEqual("RID Lookup", rid.LookupKind);
            Assert.AreEqual("RIDLookup", OperatorCatalog.IconKey(rid));
            Assert.IsTrue(OperatorCatalog.Label(rid).StartsWith("RID Lookup") && OperatorCatalog.Description(rid).Contains("row identifier"), OperatorCatalog.Description(rid));
            var key = Samples.Plan(Samples.Actual).AllOperators.Single(o => o.Lookup);
            Assert.AreEqual("KeyLookup", OperatorCatalog.IconKey(key));
            Assert.IsTrue(OperatorCatalog.Label(key).StartsWith("Key Lookup") && OperatorCatalog.Description(key).Contains("clustered index"));
        }

        [TestMethod]
        public void SeekKeys_IsNotNull_IsAClauseOfTheSeekPredicate()
        {
            var patched = KeyXml.Patch("</SeekKeys>", "<IsNotNull><ColumnReference Database=\"[db]\" Schema=\"[dbo]\" Table=\"[t]\" Column=\"c\" /></IsNotNull></SeekKeys>");
            var seek = PlanParser.Parse(patched).AllOperators.First(o => o.SeekPredicateLines.Count > 0);
            Assert.IsTrue(seek.SeekPredicateLines.Any(l => l.EndsWith("[db].[dbo].[t].[c] IS NOT NULL")), string.Join(" | ", seek.SeekPredicateLines));
        }

        [TestMethod]
        public void ZeroRowEstimate_IsAnInfiniteSkew()
        {
            // 0 rows estimated against real rows is a skew (infinite ratio), 0 against 0 is nothing
            var zero = PlanParser.Parse(Samples.Text(Samples.Actual).PatchRegex("\\bEstimateRows=\"[^\"]*\"", "EstimateRows=\"0\""));
            // Compute Scalar with inherited rows is skewed too, but the warning stays on the input it took them from
            var big = zero.AllOperators.Where(o => o.ActualRows > Thresholds.CardinalityWarningMinRows && !o.ActualRowsInherited).ToList();
            Assert.IsTrue(big.Count > 0);
            Assert.IsTrue(zero.AllOperators.Where(o => o.ActualRowsInherited && o.ActualRows > Thresholds.CardinalityWarningMinRows).All(o => o.HasEstimateSkew && !o.Warnings.Any(w => w.Type == "CardinalityEstimate")));
            foreach (var op in big)
            {
                Assert.IsTrue(double.IsPositiveInfinity(op.EstimateSkew.Value) && op.HasEstimateSkew, "node " + op.NodeId);
                // Reported where it starts: an operator whose input is as far off (and large enough to be reported) carries it on
                var carried = op.Children.Any(c => c.ActualRows > Thresholds.CardinalityWarningMinRows);
                Assert.AreEqual(!carried, op.Warnings.Any(w => w.Type == "CardinalityEstimate" && w.Message.Contains("estimated 0 rows")), "node " + op.NodeId);
            }
            Assert.IsTrue(big.Any(op => op.Warnings.Any(w => w.Type == "CardinalityEstimate")), "the operators it starts at");
            Assert.IsTrue(zero.AllOperators.Where(o => o.ActualRows == 0).All(o => !o.HasEstimateSkew));
        }

        #endregion

        #region What few plans have

        // Rare_*: shapes no fixture has, made by patching the fixtures (FixturePatch: a patch that changes nothing
        // fails the test) or written by hand; a positive check for every rare branch of the parser

        // Key lookup statement of SQL_2022_Actual alone
        private static string KeyXml => Samples.FirstStatement(Samples.Actual);

        [TestMethod]
        public void Rare_NoJoinPredicate_IsABooleanWarningAttribute()
        {
            // Boolean warning stored as an attribute of <Warnings>, on the root operator
            var noJoin = PlanParser.Parse(KeyXml.PatchRegex("(<RelOp [^>]*>)", "$1<Warnings NoJoinPredicate=\"true\" />"));
            var rootWarning = noJoin.Statements[0].Root.Warnings.Single(w => w.Type == "NoJoinPredicate");
            Assert.IsTrue(rootWarning.Message == "No Join Predicate" && !rootWarning.Derived && rootWarning.NodeId == noJoin.Statements[0].Root.NodeId, rootWarning.Message);
            Assert.IsTrue(noJoin.AllOperators.Sum(o => o.Warnings.Count(w => w.Type == "NoJoinPredicate")) >= 1);
        }

        [TestMethod]
        public void Rare_PartitionsAccessed_CountAndRanges()
        {
            // Count and ranges ("start..end", a single partition as "start"), in the model and the tooltip
            var partitioned = PlanParser.Parse(KeyXml.PatchRegex("(<RelOp [^>]*>)",
                "$1<RunTimePartitionSummary><PartitionsAccessed PartitionCount=\"3\"><PartitionRange Start=\"1\" End=\"2\" /><PartitionRange Start=\"5\" End=\"5\" /><PartitionRange End=\"9\" /></PartitionsAccessed></RunTimePartitionSummary>"));
            var pRoot = partitioned.Statements[0].Root;
            Assert.AreEqual(3, pRoot.PartitionsAccessed);
            CollectionAssert.AreEqual(new[] { "1..2", "5" }, pRoot.PartitionRanges.ToList(), "a range without Start is skipped");
            Assert.AreEqual("3 (1..2, 5)", Samples.TipValue(DiagramData.Tooltip(pRoot), "Partitions Accessed"));
        }

        [TestMethod]
        public void Rare_Pre2012SeekShape_ReadsLikeTheNewOne()
        {
            var key = KeyXml;
            // Pre-2012 seek shape (ranges right inside SeekPredicate, no SeekKeys) reads the same as the new one
            var oldXml = key.PatchRegex(@"<SeekPredicateNew>\s*<SeekKeys>", "<SeekPredicate>").PatchRegex(@"</SeekKeys>\s*</SeekPredicateNew>", "</SeekPredicate>");
            var oldSeek = PlanParser.Parse(oldXml);
            Assert.IsTrue(key.Contains("<SeekPredicateNew>") && !oldXml.Contains("SeekKeys"), "the patch removed every SeekKeys");
            foreach (var op in PlanParser.Parse(key).AllOperators.Where(o => o.SeekPredicateLines.Count > 0))
            {
                var old = oldSeek.AllOperators.Single(o => o.NodeId == op.NodeId);
                CollectionAssert.AreEqual(op.SeekPredicateLines.ToList(), old.SeekPredicateLines.ToList(), "node " + op.NodeId);
                Assert.AreEqual(op.SeekPredicate, old.SeekPredicate, "node " + op.NodeId);
            }
            Assert.IsTrue(oldSeek.AllOperators.Any(o => o.SeekPredicateLines.Count > 0), "the old shape yields seek predicates at all");
        }

        [TestMethod]
        public void Rare_CursorStatements_EveryBranchOfTheCatalog()
        {
            var key = KeyXml;
            // StmtCursor / CursorPlan / Operation around the QueryPlan
            string CursorStatement() => key.Patch("<StmtSimple ", "<StmtCursor ").Patch("</StmtSimple>", "</StmtCursor>");
            string Cursor(string operation, string type) => CursorStatement()
                .Patch("<QueryPlan ", "<CursorPlan CursorActualType=\"" + type + "\"><Operation OperationType=\"" + operation + "\"><QueryPlan ")
                .Patch("</QueryPlan>", "</QueryPlan></Operation></CursorPlan>");
            var fetch = PlanParser.Parse(Cursor("FetchQuery", "Dynamic")).Statements[0];
            Assert.AreEqual("StmtCursor", fetch.StatementKind);
            Assert.AreEqual("FetchQuery", fetch.CursorOperation);
            Assert.AreEqual("Dynamic", fetch.CursorType);
            Assert.AreEqual("FetchQuery", OperatorCatalog.IconKey(fetch));
            Assert.AreEqual("Fetch Query", OperatorCatalog.Label(fetch));
            Assert.IsTrue(OperatorCatalog.Description(fetch).Contains("fetch"), OperatorCatalog.Description(fetch));
            Assert.AreEqual(7, fetch.Operators.Count, "the operator tree is found through the cursor wrapper");
            var populate = PlanParser.Parse(Cursor("PopulateQuery", "FastForward")).Statements[0];
            Assert.AreEqual("Population Query", OperatorCatalog.Label(populate));
            Assert.IsTrue(OperatorCatalog.Description(populate).Contains("populate"));
            Assert.IsNotNull(OperatorCatalog.Description(PlanParser.Parse(Cursor("RefreshQuery", "Keyset")).Statements[0]));
            CollectionAssert.AreEqual(new string[0], Samples.PlanFiles.SelectMany(f => Samples.Plan(f).AllOperators)
                .Where(o => OperatorCatalog.Description(o) == null).Select(o => o.PhysicalOp).Distinct().ToArray(), "every operator of the samples has a description");
            var odd = PlanParser.Parse(Cursor("SomeNewOperation", "SnapShot")).Statements[0];
            Assert.AreEqual("CursorCatchall", OperatorCatalog.IconKey(odd), "an operation the catalog does not know gets the generic cursor icon");
            Assert.AreEqual("Some New Operation", OperatorCatalog.Label(odd), "and a label split from its camel case");
            Assert.AreEqual("A cursor that does not see changes made by others.", OperatorCatalog.Description(odd), "the description then comes from the cursor type");
            var declared = PlanParser.Parse(CursorStatement().Patch("<QueryPlan ", "<CursorPlan CursorActualType=\"Keyset\"><QueryPlan ").Patch("</QueryPlan>", "</QueryPlan></CursorPlan>")).Statements[0];
            Assert.IsNull(declared.CursorOperation, "a QueryPlan right under CursorPlan is no operation");
            Assert.AreEqual("Keyset", OperatorCatalog.IconKey(declared));
            Assert.AreEqual("Keyset", OperatorCatalog.Label(declared));
            Assert.AreEqual("StmtCursor", OperatorCatalog.IconKey(PlanParser.Parse(CursorStatement()).Statements[0]), "a cursor statement without CursorPlan details");
        }

        [TestMethod]
        public void Rare_ThreadSkew_OneThreadCarriesTenTimesItsShare()
        {
            // Worker thread 1 of one parallel operator gets ten times its rows
            var skewed = PlanParser.Parse(Samples.Text(Samples.Actual).PatchRegex("Thread=\"1\" ActualRows=\"(\\d{4,})\"", m => "Thread=\"1\" ActualRows=\"" + (long.Parse(m.Groups[1].Value) * 10) + "\"", 1));
            var skewOp = skewed.AllOperators.First(o => o.Warnings.Any(w => w.Type == "ThreadSkew"));
            Assert.IsTrue(skewOp.ThreadRows.Count >= 2 && skewOp.ThreadRows.Max() >= skewOp.ThreadRows.Average() * Thresholds.ThreadSkewFactor, "node " + skewOp.NodeId);
            var skewWarning = skewOp.Warnings.Single(w => w.Type == "ThreadSkew");
            Assert.IsTrue(skewWarning.Derived && skewWarning.Message.Contains("busiest of " + skewOp.ThreadRows.Count + " threads"), skewWarning.Message);
            Assert.IsFalse(Samples.Plan(Samples.Actual).AllWarnings().Any(w => w.Type == "ThreadSkew"), "the unpatched fixture is evenly spread");
        }

        [TestMethod]
        public void Rare_ExpensiveScan_DominatesItsStatement()
        {
            // Clustered Index Scan of an 18,707-row table costed to dominate its statement
            var scan = PlanParser.Parse(Samples.Text(Samples.Example01).Patch("EstimatedTotalSubtreeCost=\"0.412008\"", "EstimatedTotalSubtreeCost=\"9999999\""));
            var scanOp = scan.AllOperators.Single(o => o.NodeId == 3 && o.PhysicalOp == "Clustered Index Scan");
            Assert.IsTrue(scanOp.CostPercent >= Thresholds.ScanCostPercent, scanOp.CostPercent.ToString("0.0"));
            var scanWarning = scanOp.Warnings.Single(w => w.Type == "ExpensiveScan");
            Assert.IsTrue(scanWarning.Derived && scanWarning.Message.Contains("of [tblTopLevelEvents] accounts for") && scanWarning.Message.Contains("18,707 rows in the table"), scanWarning.Message);
            Assert.IsFalse(Samples.Plan(Samples.Example01).AllWarnings().Any(w => w.Type == "ExpensiveScan"), "the unpatched scan costs nothing");
        }

        // What only some plans carry and the model once left in the XML: memory, segments, adaptive join and
        // interleaved run of an operator's threads (not the HPC offload's, nor when and where a thread ran); procedure,
        // function and cursor of a statement; a linked server's object and column, an online build's and a graph's work
        // table, a computed column, a ValueVector
        [TestMethod]
        public void Rare_WhatOnlySomePlansCarry_IsInTheProperties()
        {
            const string thread = @"ActualRows=""10"" ActualEndOfScans=""1"" ActualExecutions=""1"" InputMemoryGrant=""1024"" OutputMemoryGrant=""512"" UsedMemoryGrant=""{0}""
 SegmentReads=""3"" SegmentSkips=""{1}"" ActualLocallyAggregatedRows=""7"" ActualJoinType=""Hash Match"" IsInterleavedExecuted=""true"" HpcRowCount=""5"" HpcKernelElapsedUs=""2500""
 HpcHostToDeviceBytes=""2048"" HpcDeviceToHostBytes=""1024"" OpenTime=""{2}"" FirstActiveTime=""{2}"" FirstRowTime=""{2}"" LastRowTime=""{3}"" LastActiveTime=""{3}"" CloseTime=""{3}""
 SchedulerId=""{4}"" TaskAddr=""{5}"" BrickId=""1""";
            var xml = @"<ShowPlanXML xmlns=""http://schemas.microsoft.com/sqlserver/2004/07/showplan"" Version=""1.599"" Build=""17.0.1000.7"" ClusteredMode=""true""><BatchSequence><Batch><Statements>
<StmtSimple StatementId=""1"" StatementText=""exec dbo.p"" StatementType=""EXECUTE PROC""><StoredProc ProcName=""[dbo].[p]"" IsNativelyCompiled=""true""><Statements>
<StmtSimple StatementId=""2"" StatementText=""select ..."" StatementType=""SELECT""><QueryPlan>
<RelOp NodeId=""0"" PhysicalOp=""Adaptive Join"" LogicalOp=""Inner Join"" EstimateRows=""10"" EstimateIO=""0"" EstimateCPU=""0"" AvgRowSize=""11"" EstimatedTotalSubtreeCost=""1"" Parallel=""1"" EstimateRebinds=""0"" EstimateRewinds=""0"">
<OutputList/><RunTimeInformation>
<RunTimeCountersPerThread Thread=""1"" " + string.Format(thread, 100, 2, 1000, 1500, 3, 140712345678) + @"/>
<RunTimeCountersPerThread Thread=""2"" " + string.Format(thread, 300, 4, 900, 1700, 5, 140712345999) + @"/>
</RunTimeInformation>
<AdaptiveJoin Optimized=""false""><DefinedValues><DefinedValue><ValueVector><ColumnReference Column=""a""/><ColumnReference Column=""b""/></ValueVector><ScalarOperator ScalarString=""(1, 2)""/></DefinedValue>
<DefinedValue><ColumnReference Server=""[LINK]"" Database=""[db]"" Schema=""[dbo]"" Table=""[t]"" Column=""total"" ComputedColumn=""1""/><ScalarOperator ScalarString=""[x]+[y]""/></DefinedValue></DefinedValues>
<RelOp NodeId=""1"" PhysicalOp=""Clustered Index Scan"" LogicalOp=""Clustered Index Scan"" EstimateRows=""10"" EstimateIO=""0"" EstimateCPU=""0"" AvgRowSize=""11"" EstimatedTotalSubtreeCost=""1"" Parallel=""0"" EstimateRebinds=""0"" EstimateRewinds=""0"">
<OutputList/><IndexScan Ordered=""0""><Object Server=""[LINK]"" Database=""[db]"" Schema=""[dbo]"" Table=""[t]"" Index=""[pk]"" CloneAccessScope=""Primary"" OnlineInbuildIndex=""1"" OnlineIndexBuildMappingIndex=""0"" GraphWorkTableType=""2"" GraphWorkTableIdentifier=""9""/></IndexScan></RelOp>
</AdaptiveJoin></RelOp></QueryPlan></StmtSimple>
<StmtSimple StatementId=""3"" StatementText=""select dbo.f()"" StatementType=""SELECT""><QueryPlan/><UDF ProcName=""[dbo].[f]""><Statements>
<StmtSimple StatementId=""4"" StatementText=""return 1"" StatementType=""RETURN""><QueryPlan/></StmtSimple></Statements></UDF></StmtSimple>
</Statements></StoredProc></StmtSimple>
<StmtCursor StatementId=""5"" StatementText=""declare c cursor"" StatementType=""DECLARE CURSOR""><CursorPlan CursorName=""c"" CursorActualType=""Keyset"" CursorRequestedType=""Dynamic"" CursorConcurrency=""Read Only"" ForwardOnly=""false"">
<Operation OperationType=""FetchQuery""><QueryPlan/></Operation></CursorPlan></StmtCursor>
<ExternalDistributedComputation EdcShowplanXml=""&lt;ShowPlanXML/&gt;""><StmtSimple StatementId=""6"" StatementText=""select 2"" StatementType=""SELECT""><QueryPlan/></StmtSimple></ExternalDistributedComputation>
</Statements></Batch></BatchSequence></ShowPlanXML>";
            var plan = PlanParser.Parse(xml);
            string Value(System.Collections.Generic.IEnumerable<PlanProperty> of, string name) => of.Single(r => r.Name == name).Value;

            // Summed over the threads, a row per thread
            var join = plan.AllOperators.Single(o => o.NodeId == 0);
            var rows = PlanProperties.OfOperator(join);
            Assert.AreEqual("Hash Match", Value(rows, "Actual Join Type"));
            Assert.AreEqual("True", Value(rows, "Is Interleaved Executed"));
            Assert.AreEqual("6", Value(rows, "Actual Segment Reads"));
            Assert.AreEqual("6", Value(rows, "Actual Segment Skips"));
            Assert.AreEqual("14", Value(rows, "Actual Locally Aggregated Rows"));
            Assert.AreEqual("2 MB", Value(rows, "Input Memory Grant"));
            Assert.AreEqual("1 MB", Value(rows, "Output Memory Grant"));
            Assert.AreEqual("400 KB", Value(rows, "Used Memory Grant"));
            Assert.AreEqual(2, rows.Single(r => r.Name == "Used Memory Grant").Children.Count, "a row per thread");
            var notRead = new[] { "Open Time", "First Active Time", "First Row Time", "Last Row Time", "Last Active Time", "Close Time", "Scheduler ID", "Task Address", "Brick ID" };
            Assert.IsFalse(rows.Any(r => r.Name.StartsWith("HPC") || notRead.Contains(r.Name)), "not read: " + string.Join(", ", rows.Select(r => r.Name)));
            // ValueVector's columns at once, a computed column marked, a linked server's column with its server
            CollectionAssert.AreEqual(new[] { "([a], [b]) = (1, 2)", "[LINK].[db].[dbo].[t].[total] (computed) = [x]+[y]" }, join.DefinedValues.ToList());

            var scan = plan.AllOperators.Single(o => o.NodeId == 1);
            var objectRows = PlanProperties.OfOperator(scan).Where(r => r.Category == "Object").Select(r => r.Name + " = " + r.Value).ToList();
            CollectionAssert.AreEqual(new[] { "Server = [LINK]", "Database = [db]", "Schema = [dbo]", "Table = [t]", "Index = [pk]", "Clone Access Scope = Primary",
                "Online Inbuild Index = 1", "Online Index Build Mapping Index = 0", "Graph Work Table Type = 2", "Graph Work Table Identifier = 9" }, objectRows);
            StringAssert.StartsWith(scan.ObjectName, "[LINK].[db].[dbo].[t].[pk]");

            // Procedure a statement calls or is in, the function it is in, the cursor it declares, the document's mode
            var st = plan.Statements.ToDictionary(s => s.StatementId);
            Assert.AreEqual("[dbo].[p]", Value(PlanProperties.OfStatement(st[2]), "Procedure"));
            Assert.AreEqual("True", Value(PlanProperties.OfStatement(st[2]), "Natively Compiled"));
            Assert.AreEqual("[dbo].[f]", Value(PlanProperties.OfStatement(st[4]), "Function"));
            Assert.AreEqual("[dbo].[p]", Value(PlanProperties.OfStatement(st[3]), "Procedure"), "a call of the function inside the procedure");
            var cursor = PlanProperties.OfStatement(st[5]);
            Assert.AreEqual("c", Value(cursor, "Cursor Name"));
            Assert.AreEqual("Keyset", Value(cursor, "Cursor Actual Type"));
            Assert.AreEqual("Dynamic", Value(cursor, "Cursor Requested Type"));
            Assert.AreEqual("Read Only", Value(cursor, "Cursor Concurrency"));
            Assert.AreEqual("False", Value(cursor, "Forward Only"));
            Assert.AreEqual("<ShowPlanXML/>", Value(PlanProperties.OfStatement(st[6]), "External Distributed Computation"));
            Assert.AreEqual("True", Value(PlanProperties.OfStatement(st[6]), "Clustered Mode"), "the document's");
        }

        // What explains why a plan is as it is, or what an operator does, without a property in the model: in words in
        // its group, a switch as True / False (1 / 0 too), an element's object by its name; the rest as the XML names it
        [TestMethod]
        public void Named_WhatTheModelDoesNotName_IsInWordsInItsGroup()
        {
            var xml = @"<ShowPlanXML xmlns=""http://schemas.microsoft.com/sqlserver/2004/07/showplan"" Version=""1.599"" Build=""17.0.1000.7""><BatchSequence><Batch><Statements>
<StmtSimple StatementId=""1"" StatementText=""select ..."" StatementType=""SELECT"" PlanGuideDB=""db"" PlanGuideName=""g"" QueryStoreStatementHintText=""OPTION (MAXDOP 1)"" ParameterizedText=""(@1 int)select"" SomethingNew=""x"">
<QueryPlan UsePlan=""1"" ContainsLedgerTables=""0"" EffectiveDegreeOfParallelism=""2"">
<GuessedSelectivity><Spatial Database=""[db]"" Schema=""[dbo]"" Table=""[geo]"" Index=""[six]""/></GuessedSelectivity>
<RelOp NodeId=""0"" PhysicalOp=""Top"" LogicalOp=""Top"" EstimateRows=""5"" EstimateIO=""0"" EstimateCPU=""0"" AvgRowSize=""11"" EstimatedTotalSubtreeCost=""1"" Parallel=""0"" EstimateRebinds=""0"" EstimateRewinds=""0"">
<OutputList/><Top><OffsetExpression><ScalarOperator ScalarString=""(10)""/></OffsetExpression>
<RelOp NodeId=""1"" PhysicalOp=""Adaptive Join"" LogicalOp=""Inner Join"" EstimateRows=""10"" EstimateIO=""0"" EstimateCPU=""0"" AvgRowSize=""11"" EstimatedTotalSubtreeCost=""1"" Parallel=""0"" EstimateRebinds=""0"" EstimateRewinds=""0""
 IsAdaptive=""1"" EstimatedJoinType=""Hash Match"" AdaptiveThresholdRows=""39.5""><OutputList/><AdaptiveJoin/></RelOp>
</Top></RelOp></QueryPlan></StmtSimple>
</Statements></Batch></BatchSequence></ShowPlanXML>";
            var st = PlanParser.Parse(xml).Statements.Single();
            var rows = PlanProperties.OfStatement(st);
            string Of(System.Collections.Generic.IEnumerable<PlanProperty> of, string name) { var r = of.Single(x => x.Name == name); return r.Category + ": " + r.Value; }
            Assert.AreEqual("Statement: g", Of(rows, "Plan Guide"));
            Assert.AreEqual("Statement: db", Of(rows, "Plan Guide Database"));
            Assert.AreEqual("Statement: OPTION (MAXDOP 1)", Of(rows, "Query Store Hint"));
            Assert.AreEqual("Statement: True", Of(rows, "Use Plan"), "a switch written 1");
            Assert.AreEqual("Statement: False", Of(rows, "Contains Ledger Tables"), "and 0");
            Assert.AreEqual("Statement: (@1 int)select", Of(rows, "Parameterized Text"));
            Assert.AreEqual("Statement: 2", Of(rows, "Effective Degree of Parallelism"));
            Assert.AreEqual("Statement: [db].[dbo].[geo].[six]", Of(rows, "Guessed Selectivity"));
            Assert.AreEqual("Others: x", Of(rows, "SomethingNew"), "the rest as the XML names it");
            // In the order of what they say, before the next group
            var names = rows.Select(r => r.Name).ToList();
            Assert.IsTrue(names.IndexOf("Plan Guide") < names.IndexOf("Plan Guide Database") && names.IndexOf("Guessed Selectivity") < names.IndexOf(rows.First(r => r.Category != "Statement").Name));

            var top = PlanProperties.OfOperator(st.Operators.Single(o => o.NodeId == 0));
            Assert.AreEqual("Other: (10)", Of(top, "Offset Expression"));
            var join = PlanProperties.OfOperator(st.Operators.Single(o => o.NodeId == 1));
            Assert.AreEqual("Other: True", Of(join, "Is Adaptive"));
            Assert.AreEqual("Estimated: Hash Match", Of(join, "Estimated Join Type"));
            Assert.AreEqual("Estimated: 39.5", Of(join, "Adaptive Threshold Rows"));
        }

        #endregion

        #region Input

        [TestMethod]
        public void Input_SameModelFromStringReaderAndFile()
        {
            // Same model from a string and a reader, with a BOM and whitespace ahead of the declaration too
            foreach (var name in new[] { Samples.Actual, Samples.Estimated })
            {
                var xml = Samples.Text(name);
                var fromText = Samples.Fingerprint(PlanParser.Parse(xml));
                using (var reader = new StringReader("\uFEFF  \r\n" + xml))
                    Assert.AreEqual(fromText, Samples.Fingerprint(PlanParser.Parse(reader)), name + ": reader");
                using (var file = new StreamReader(Samples.PathOf(name), new System.Text.UTF8Encoding(false), true))
                    Assert.AreEqual(fromText, Samples.Fingerprint(PlanParser.Parse(file)), name + ": file stream");
                Assert.AreEqual(fromText, Samples.Fingerprint(PlanParser.Parse("\uFEFF \t" + xml)), name + ": BOM in the string");
                // Reader that cannot peek (the base TextReader answers -1) is read to the end instead, BOM and all
                Assert.AreEqual(fromText, Samples.Fingerprint(PlanParser.Parse(new NoPeekReader("\uFEFF " + xml))), name + ": reader without Peek");
            }
            Assert.ThrowsException<FormatException>(() => PlanParser.Parse(new NoPeekReader("")), "an empty reader without Peek is empty, not a plan");
        }

        [TestMethod]
        public void Input_LongText_IsReadAhead()
        {
            // File of many blocks is read ahead of the parser (ReadAhead): the same model wherever a block ends; the caller's
            // reader stays open and is not read on once the parser is through; a broken one's exception comes as it is
            var xml = KeyXml;
            var fromText = Samples.Fingerprint(PlanParser.Parse(xml));
            foreach (var blanks in new[] { 32766, 32767, 32768, 65536, 200001 })
            {
                var longer = xml.Patch("<BatchSequence>", "<BatchSequence>" + new string(' ', blanks));
                Assert.AreEqual(fromText, Samples.Fingerprint(PlanParser.Parse(longer)), blanks + " blanks");
            }

            var unclosed = new SlowReader("<ShowPlanXML><a></b>" + new string(' ', 500000));
            Assert.ThrowsException<FormatException>(() => PlanParser.Parse(unclosed));
            Assert.AreEqual(2, unclosed.Finished, "the first block, and the one on its way when the parser failed");
            Assert.AreEqual(' ', (char)unclosed.Read(), "open, and nowhere near its end");

            using (var broken = new BrokenReader(xml.Patch("<BatchSequence>", "<BatchSequence>" + new string(' ', 200000)), 100000))
                Assert.ThrowsException<IOException>(() => PlanParser.Parse(broken));
        }

        [TestMethod]
        public void Input_BadText_IsAlwaysAFormatException()
        {
            // Always a FormatException, the XML error as the inner one
            var malformed = Assert.ThrowsException<FormatException>(() => PlanParser.Parse("<ShowPlanXML><unclosed>"));
            Assert.IsInstanceOfType(malformed.InnerException, typeof(System.Xml.XmlException));
            Assert.IsTrue(malformed.Message.StartsWith("Not well-formed XML"), malformed.Message);
            Assert.ThrowsException<FormatException>(() => PlanParser.Parse("<html><body>not a plan</body></html>"));
            Assert.ThrowsException<FormatException>(() => PlanParser.Parse(new StringReader("   ")));
            Assert.ThrowsException<FormatException>(() => PlanParser.Parse(new StringReader("<ShowPlanXML><unclosed>")));
        }

        // Operators nested as deep as the parser allows are parsed, laid out and folded on the 1 MB stack of a pool or
        // UI thread (the recursive walks overflowed it and ended the process: the parser from ~250 levels, the layout
        // from ~2,500); deeper is a FormatException
        [TestMethod]
        public void Input_DeeplyNestedOperators_ParseOrAreAFormatException()
        {
            PlanDocument plan = null;
            StatementLayout layout = null;
            Exception tooDeep = null;
            var thread = new System.Threading.Thread(() =>
            {
                plan = PlanParser.Parse(Nested(DeepTree.MaxDepth - 1));
                layout = DiagramLayout.Layout(plan.Statements[0], new FixedMeasurer());
                DiagramLayout.Hotspots(layout, new[] { 1.0, 1, 1, 1 });
                DiagramLayout.CriticalSkeleton(plan.Statements[0], new[] { 1.0, 1, 1, 1 });
                try { PlanParser.Parse(Nested(DeepTree.MaxDepth + 1)); }
                catch (Exception ex) { tooDeep = ex; }
            }, 1024 * 1024);
            thread.Start();
            thread.Join();
            Assert.AreEqual(DeepTree.MaxDepth, plan.Statements[0].Operators.Count, "every operator of the chain");
            Assert.AreEqual(DeepTree.MaxDepth, plan.Statements[0].OperatorDepth);
            var deepest = plan.Statements[0].Root;
            while (deepest.Children.Count > 0) deepest = deepest.Children[0];
            Assert.AreEqual(DeepTree.MaxDepth - 1, deepest.NodeId, "the chain read to its end");
            Assert.AreEqual(DeepTree.MaxDepth + 1, layout.Nodes.Count, "laid out whole: the statement's node and every operator's");
            Assert.IsInstanceOfType(tooDeep, typeof(FormatException), "too deep: " + tooDeep);

            // Statement of Compute Scalars nested depth deep over a Constant Scan
            string Nested(int depth)
            {
                const string costs = "EstimateRows=\"1\" EstimateIO=\"0\" EstimateCPU=\"0\" AvgRowSize=\"9\" EstimatedTotalSubtreeCost=\"1\" Parallel=\"0\" EstimateRebinds=\"0\" EstimateRewinds=\"0\"";
                var sb = new System.Text.StringBuilder("<ShowPlanXML xmlns=\"http://schemas.microsoft.com/sqlserver/2004/07/showplan\" Version=\"1.564\" Build=\"16.0.1000.6\"><BatchSequence><Batch><Statements>"
                    + "<StmtSimple StatementText=\"select 1\" StatementId=\"1\" StatementCompId=\"1\" StatementType=\"SELECT\" StatementSubTreeCost=\"1\"><QueryPlan>");
                for (var i = 0; i < depth; i++)
                    sb.Append("<RelOp NodeId=\"").Append(i).Append("\" PhysicalOp=\"Compute Scalar\" LogicalOp=\"Compute Scalar\" ").Append(costs).Append("><OutputList/><ComputeScalar>");
                sb.Append("<RelOp NodeId=\"").Append(depth).Append("\" PhysicalOp=\"Constant Scan\" LogicalOp=\"Constant Scan\" ").Append(costs).Append("><OutputList/><ConstantScan/></RelOp>");
                for (var i = 0; i < depth; i++) sb.Append("</ComputeScalar></RelOp>");
                return sb.Append("</QueryPlan></StmtSimple></Statements></Batch></BatchSequence></ShowPlanXML>").ToString();
            }
        }

        // Plan SQL Server gives 1,003 operators deep, on the 1 MB stack of a pool or UI thread. The server compiles
        // plans up to 1,603 deep (800 scalar subqueries in a select list, 900 no longer compile): one such, 37 MB, was
        // parsed, laid out, anonymized and read from the server. Input_DeeplyNestedOperators_ParseOrAreAFormatException
        // goes deeper (4,999 levels)
        [TestMethod]
        public void Input_TheServersDeepPlan_ParsesAndLaysOut()
        {
            StatementLayout layout = null;
            var thread = new System.Threading.Thread(() => layout = DiagramLayout.Layout(Samples.Plan(Samples.ExampleDeep).Statements[0], new FixedMeasurer()), 1024 * 1024);
            thread.Start();
            thread.Join();
            Assert.AreEqual(1003, layout.Statement.OperatorDepth);
            Assert.AreEqual(layout.Statement.Operators.Count + 1, layout.Nodes.Count, "laid out whole");
        }

        // Takes its time over a block and counts those it is through with
        private sealed class SlowReader : StringReader
        {
            public volatile int Finished;
            public SlowReader(string text) : base(text) { }
            public override int Read(char[] buffer, int index, int count)
            {
                System.Threading.Thread.Sleep(100);
                var n = base.Read(buffer, index, count);
                Finished++;
                return n;
            }
        }

        // Fails after that many characters, like a file on a lost network share
        private sealed class BrokenReader : StringReader
        {
            private int _left;
            public BrokenReader(string text, int left) : base(text) { _left = left; }
            public override int Read(char[] buffer, int index, int count) =>
                (_left -= count) < 0 ? throw new IOException("The network path is gone.") : base.Read(buffer, index, count);
        }

        // Overrides Read only, so Peek is the base class's -1: what a custom reader looks like to the parser
        private sealed class NoPeekReader : TextReader
        {
            private readonly string _text;
            private int _pos;
            public NoPeekReader(string text) { _text = text; }
            public override int Read() => _pos < _text.Length ? _text[_pos++] : -1;
        }

        #endregion
    }
}
