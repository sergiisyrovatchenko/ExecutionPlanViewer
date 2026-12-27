using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ExecutionPlan.Core;
using ExecutionPlan.Core.Diagram;

namespace ExecutionPlan.Tests
{
    // PlanRules, and the colour of an arrow by how far its operator's estimate is off (PlanOperator.EstimateDivergence)
    [TestClass]
    public class RulesTests
    {
        #region Rules on the samples

        private static PlanWarning Rule(PlanDocument plan, string type, int statementId, int? nodeId) =>
            plan.AllWarnings().SingleOrDefault(w => w.Type == type && w.StatementId == statementId && w.NodeId == nodeId);

        // Every finding is a derived warning on the statement or the operator it is about
        [TestMethod]
        public void Rules_FindWhatTheSamplesDo()
        {
            var example02 = Samples.Plan(Samples.Example02);
            Assert.IsNotNull(Rule(example02, "TopAboveScan", 3, 2), "a Top over a Clustered Index Scan");
            Assert.IsNull(Rule(example02, "TopAboveScan", 3, 5), "the same Top, but its scan stopped after 49 rows");
            var filter = Rule(example02, "LateFilter", 6, 28);
            Assert.IsNotNull(filter, "a Filter that throws most of its rows away");
            StringAssert.Contains(filter.Message, "thrown away (553,548 rows came in, 528 went on). A predicate");
            Assert.IsNotNull(Rule(example02, "SerialPlan", 6, null), "CouldNotGenerateValidParallelPlan on a statement worth parallelism");
            Assert.IsFalse(example02.AllWarnings().Any(w => w.NodeId == 27 && w.StatementId == 1), "CONVERT() over a column of a 24-row table: nothing worth an index");
            StringAssert.Contains(Rule(example02, "LocalVariables", 4, null).Message, "@min_interval_id");
            StringAssert.Contains(Rule(Samples.Plan(Samples.Example01), "LocalVariables", 1, null).Message, "@FromDate");
            var actual = Samples.Plan(Samples.Actual);
            StringAssert.Contains(Rule(actual, "LargeMemoryGrant", 9, null).Message, "1.36 GB");
            // One grant, one warning: most of it unused says so with the consumers (unless the server did, MemoryGrantWarning), and the large grant is not said again
            Assert.IsNull(Rule(actual, "UnusedMemoryGrant", 9, null), "the server's Excessive Grant says it");
            var unused = PlanParser.Parse(Samples.Text(Samples.Actual).PatchRegex("<MemoryGrantWarning [^>]*(/>|></MemoryGrantWarning>)", ""));
            StringAssert.Contains(Rule(unused, "UnusedMemoryGrant", 9, null).Message, "used only 40.19 MB (34.8x more than needed)");
            StringAssert.Contains(Rule(unused, "UnusedMemoryGrant", 9, null).Message, "Largest consumers: Hash Match (node 9), Sort (node 7), Sort (node 4)");
            Assert.IsNull(Rule(unused, "LargeMemoryGrant", 9, null));
            // The consumers it names are marked, with what is wrong with the grant and what each used
            CollectionAssert.AreEquivalent(new[] { 9, 7, 4 }, actual.AllWarnings().Where(w => w.Type == "LargeMemoryConsumer" && w.StatementId == 9).Select(w => w.NodeId.Value).ToList());
            StringAssert.Contains(Rule(actual, "LargeMemoryConsumer", 9, 7).Message, "memory grant (1.36 GB, only 40.19 MB used): it used 23.08 MB");
            Assert.IsTrue(actual.AllWarnings().Where(w => w.Type == "LargeMemoryConsumer").All(w => w.StatementId == 9), "no other statement has a large grant");
            // Plan of SQL Server 2008 R2: the grant only in QueryPlan/@MemoryGrant, no MemoryGrantInfo; still a large one
            var old = PlanParser.Parse(Samples.Text(Samples.Actual).PatchRegex("<MemoryGrantInfo [^>]*(/>|></MemoryGrantInfo>)", ""));
            Assert.IsNull(old.Statements.Single(s => s.StatementId == 9).MemoryGrant);
            StringAssert.Contains(Rule(old, "LargeMemoryGrant", 9, null).Message, "1.36 GB");

            foreach (var name in Samples.PlanFiles)
            {
                var plan = Samples.Plan(name);
                Assert.IsTrue(plan.AllWarnings().Where(w => w.Derived).All(w => w.Message.Length > 0 && w.Statement != null), name + ": every finding says something");
                // Trivial plan, or a cost under 1: no word about parallelism
                Assert.IsFalse(plan.AllWarnings().Any(w => w.Message.EndsWith(".")), name + ": no period at the end");
                Assert.IsFalse(plan.Statements.Any(s => (s.SubtreeCost < 1 || s.OptimizationLevel == "TRIVIAL") && s.Warnings.Any(w => w.Type == "SerialPlan")), name);
            }
        }

        // What a warning rests on is marked in its node's tooltip: the rows the Properties panel marks (PlanProperties.Summary)
        [TestMethod]
        public void WarningEvidence_IsMarkedInTheTooltip()
        {
            var marked = 0;
            foreach (var name in Samples.PlanFiles)
            {
                var plan = Samples.Plan(name);
                foreach (var st in plan.Statements)
                {
                    CheckStatement(st, DiagramData.Tooltip(st), name + " statement " + st.StatementId);
                    foreach (var op in st.Operators) CheckOperator(op, DiagramData.Tooltip(op), name + " node " + op.NodeId);
                }
            }
            Assert.IsTrue(marked > 0, "some sample has a warning with figures to mark");

            // Statement's tooltip: the marked rows are in its property table or a key/value section
            void CheckStatement(PlanStatement st, DiagramTooltip tip, string where)
            {
                var summaryMarked = PlanProperties.Summary(st).Where(r => r.Marked).Select(r => r.Name).ToList();
                CollectionAssert.AreEquivalent(summaryMarked, tip.Marked.ToList(), where + ": the tooltip marks what the Properties panel marks");
                var rows = tip.Props.Concat(tip.Sections.Where(s => s.Pairs != null).SelectMany(s => s.Pairs)).Select(p => p.Key).ToList();
                Assert.IsTrue(summaryMarked.All(rows.Contains), where + ": the marked rows are in the tooltip");
                if (st.Warnings.Any(w => w.Evidence.Count > 0)) Assert.IsTrue(summaryMarked.Count > 0, where + ": " + string.Join(", ", st.Warnings.SelectMany(w => w.Evidence)));
                marked += summaryMarked.Count;
            }
            void CheckOperator(PlanOperator op, DiagramTooltip tip, string where)
            {
                var summaryMarked = PlanProperties.Summary(op).Where(r => r.Marked).Select(r => r.Name).ToList();
                CollectionAssert.AreEquivalent(summaryMarked, tip.Marked.ToList(), where + ": the tooltip marks what the Properties panel marks");
                if (op.Warnings.Any(w => w.Evidence.Count > 0)) Assert.IsTrue(summaryMarked.Count > 0 || op.Warnings.SelectMany(w => w.Evidence).All(l => l == "Estimated Rows To Be Read"),
                    where + ": a warning resting on figures marks some: " + string.Join(", ", op.Warnings.SelectMany(w => w.Evidence)));
                marked += summaryMarked.Count;
            }
            // Residual I/O alone (not with the scan's share of the cost): both figures marked
            var residual = Samples.Plan(Samples.Actual).AllOperators.First(o => o.Warnings.Any(w => w.Type == "ResidualIO" && !w.Message.Contains("of the statement cost")));
            var marks = DiagramData.Tooltip(residual).Marked;
            Assert.IsTrue(marks.Contains("Estimated Number of Rows for All Executions") && marks.Contains("Estimated Number of Rows to be Read")
                || marks.Contains("Actual Number of Rows for All Executions") && marks.Contains("Actual Number of Rows Read"), string.Join(", ", marks));
            // Warning's own text marks the same figures: both counts of the residual I/O, nothing else
            var text = residual.Warnings.First(w => w.Type == "ResidualIO").Message;
            var figures = DiagramData.Tooltip(residual).MarkedFigures(text).Select(f => text.Substring(f.Key, f.Value)).ToList();
            Assert.AreEqual(2, figures.Count, text + " -> " + string.Join(" | ", figures));
            Assert.IsTrue(figures.All(f => System.Text.RegularExpressions.Regex.IsMatch(f, @"^\d[\d,]*$")), string.Join(" | ", figures));
        }

        // A sample has one, with a worktable that was read
        [TestMethod]
        public void Rules_ManyToManyMerge()
        {
            foreach (var name in Samples.PlanFiles)
            {
                var plan = Samples.Plan(name);
                foreach (var op in plan.AllOperators)
                {
                    var many = op.Warnings.Any(w => w.Type == "ManyToManyMerge");
                    Assert.AreEqual(op.ManyToMany && (!op.ActualRows.HasValue || op.ActualLogicalReads > 0), many, name + " node " + op.NodeId);
                }
            }
            var merge = Samples.Plan(Samples.Example02).AllOperators.Single(o => o.ManyToMany);
            StringAssert.Contains(merge.Warnings.Single(w => w.Type == "ManyToManyMerge").Message, "logical reads");
        }

        // Rules that would say the same thing twice on an operator say it once
        [TestMethod]
        public void Rules_SayEachPlaceOnce()
        {
            foreach (var name in Samples.PlanFiles)
                foreach (var op in Samples.Plan(name).AllOperators)
                    Assert.IsTrue(op.Warnings.Count(w => w.Type == "ResidualIO" || w.Type == "ExpensiveScan") <= 1, name + " node " + op.NodeId + ": a scan has one of the two");

            // Nested Loops over a Key Lookup: the lookup has the warning (a covering index), the join does not
            var example01 = Samples.Plan(Samples.Example01);
            Assert.IsNotNull(Rule(example01, "ExpensiveLookup", 1, 27));
            Assert.IsNull(Rule(example01, "NestedLoopsExecutions", 1, 22), "its inner side is the lookup");
            foreach (var node in new[] { 2, 21, 31 }) Assert.IsNotNull(Rule(example01, "NestedLoopsExecutions", 1, node), "no lookup below node " + node);

            // Scan that reads far more than it returns and dominates its statement: one warning with both sentences
            var scan = Samples.Plan(Samples.Example02).AllOperators.Single(o => o.Statement.StatementId == 5 && o.NodeId == 15);
            var residual = scan.Warnings.Single(w => w.Type == "ResidualIO");
            Assert.IsFalse(scan.Warnings.Any(w => w.Type == "ExpensiveScan"));
            StringAssert.Contains(residual.Message, "the number of rows returned is 3,473. Clustered Index Scan of [plan_persist_runtime_stats] accounts for 96.6% of the statement cost");
            CollectionAssert.AreEqual(new[] { "Actual Rows", "Actual Rows Read", "Estimated Operator Cost", "Table Cardinality" }, residual.Evidence.ToList());

            // Lazy spool that misses its cache: the spool's own warning says it, with the rebinds and rewinds
            var lazy = PlanParser.Parse(Samples.Text(Samples.Example02).Patch("LogicalOp=\"Eager Spool\"", "LogicalOp=\"Lazy Spool\"")
                .Patch("ActualRebinds=\"1\" ActualRewinds=\"651\"", "ActualRebinds=\"600\" ActualRewinds=\"52\""));
            var spool = lazy.AllOperators.Single(o => o.PhysicalOp == "Table Spool" && o.LogicalOp == "Lazy Spool" && o.ActualRebinds == 600);
            var spoolWarning = spool.Warnings.Single(w => w.Type == "Spool");
            StringAssert.Contains(spoolWarning.Message, "600 rebinds (the input ran again) against 52 rewinds");
            CollectionAssert.IsSubsetOf(new[] { "Actual Rebinds", "Actual Rewinds" }, spoolWarning.Evidence.ToList());
            Assert.IsFalse(Samples.Plan(Samples.Example02).AllWarnings().Any(w => w.Message.Contains("rebinds")), "an eager spool replays nothing: no cache to judge");

            // Eager spool of an INSERT that reads the table it changes (the batch's last statement): Halloween protection, expected
            var halloween = Samples.Plan(Samples.Actual).Statements.Last().Operators.Single(o => o.PhysicalOp == "Table Spool").Warnings.Single(w => w.Type == "Spool");
            StringAssert.Contains(halloween.Message, "Halloween protection: the statement changes [#ProductSales]");
            Assert.IsFalse(Samples.Plan(Samples.Example02).AllWarnings().Any(w => w.Message.Contains("Halloween")), "a SELECT changes nothing");
        }

        #endregion

        #region Rules on small plans

        // OR in a join condition: the lookups the optimizer builds per alternative read the outer row; the same shape over an IN list of parameters is not a join OR
        [TestMethod]
        public void Rules_JoinOrClause()
        {
            var plan = PlanParser.Parse(OrJoin("[o].[A]", "[o].[B]"));
            StringAssert.Contains(Rule(plan, "JoinOrClause", 1, 4).Message, "2 separate lookups");
            Assert.IsNull(Rule(PlanParser.Parse(OrJoin("[@p1]", "[@p2]")), "JoinOrClause", 1, 4), "an IN list of parameters");
        }

        private static string OrJoin(string first, string second) => @"<ShowPlanXML xmlns=""http://schemas.microsoft.com/sqlserver/2004/07/showplan"" Version=""1.564"" Build=""16.0.1000.6"">
<BatchSequence><Batch><Statements>
<StmtSimple StatementText=""select * from o join u on u.Id = o.A or u.Id = o.B"" StatementId=""1"" StatementCompId=""1"" StatementType=""SELECT"" StatementSubTreeCost=""5"" StatementEstRows=""100"" StatementOptmLevel=""FULL"">
<QueryPlan>
<RelOp NodeId=""0"" PhysicalOp=""Nested Loops"" LogicalOp=""Inner Join"" EstimateRows=""100"" EstimateIO=""0"" EstimateCPU=""0.1"" AvgRowSize=""11"" EstimatedTotalSubtreeCost=""5"" Parallel=""0"" EstimateRebinds=""0"" EstimateRewinds=""0"">
<OutputList/><NestedLoops Optimized=""0"">
<RelOp NodeId=""1"" PhysicalOp=""Table Scan"" LogicalOp=""Table Scan"" EstimateRows=""100"" EstimateIO=""1"" EstimateCPU=""0.1"" AvgRowSize=""11"" EstimatedTotalSubtreeCost=""1"" Parallel=""0"" EstimateRebinds=""0"" EstimateRewinds=""0"">
<OutputList/><TableScan Ordered=""0"" ForcedIndex=""0"" ForceScan=""0"" NoExpandHint=""0""><DefinedValues/><Object Database=""[db]"" Schema=""[dbo]"" Table=""[o]""/></TableScan></RelOp>
<RelOp NodeId=""2"" PhysicalOp=""Merge Interval"" LogicalOp=""Merge Interval"" EstimateRows=""2"" EstimateIO=""0"" EstimateCPU=""0"" AvgRowSize=""11"" EstimatedTotalSubtreeCost=""1"" Parallel=""0"" EstimateRebinds=""0"" EstimateRewinds=""0"">
<OutputList/><MergeInterval>
<RelOp NodeId=""3"" PhysicalOp=""Sort"" LogicalOp=""TopN Sort"" EstimateRows=""2"" EstimateIO=""0"" EstimateCPU=""0"" AvgRowSize=""11"" EstimatedTotalSubtreeCost=""1"" Parallel=""0"" EstimateRebinds=""0"" EstimateRewinds=""0"">
<OutputList/><TopSort Distinct=""0"" Rows=""0""><OrderBy/>
<RelOp NodeId=""4"" PhysicalOp=""Concatenation"" LogicalOp=""Concatenation"" EstimateRows=""2"" EstimateIO=""0"" EstimateCPU=""0"" AvgRowSize=""11"" EstimatedTotalSubtreeCost=""1"" Parallel=""0"" EstimateRebinds=""0"" EstimateRewinds=""0"">
<OutputList/><Concat>
<RelOp NodeId=""5"" PhysicalOp=""Compute Scalar"" LogicalOp=""Compute Scalar"" EstimateRows=""1"" EstimateIO=""0"" EstimateCPU=""0"" AvgRowSize=""11"" EstimatedTotalSubtreeCost=""0"" Parallel=""0"" EstimateRebinds=""0"" EstimateRewinds=""0"">
<OutputList/><ComputeScalar><DefinedValues><DefinedValue><ColumnReference Column=""Expr1005""/><ScalarOperator ScalarString=""" + first + @"""/></DefinedValue></DefinedValues>
<RelOp NodeId=""6"" PhysicalOp=""Constant Scan"" LogicalOp=""Constant Scan"" EstimateRows=""1"" EstimateIO=""0"" EstimateCPU=""0"" AvgRowSize=""11"" EstimatedTotalSubtreeCost=""0"" Parallel=""0"" EstimateRebinds=""0"" EstimateRewinds=""0""><OutputList/><ConstantScan/></RelOp>
</ComputeScalar></RelOp>
<RelOp NodeId=""7"" PhysicalOp=""Compute Scalar"" LogicalOp=""Compute Scalar"" EstimateRows=""1"" EstimateIO=""0"" EstimateCPU=""0"" AvgRowSize=""11"" EstimatedTotalSubtreeCost=""0"" Parallel=""0"" EstimateRebinds=""0"" EstimateRewinds=""0"">
<OutputList/><ComputeScalar><DefinedValues><DefinedValue><ColumnReference Column=""Expr1006""/><ScalarOperator ScalarString=""" + second + @"""/></DefinedValue></DefinedValues>
<RelOp NodeId=""8"" PhysicalOp=""Constant Scan"" LogicalOp=""Constant Scan"" EstimateRows=""1"" EstimateIO=""0"" EstimateCPU=""0"" AvgRowSize=""11"" EstimatedTotalSubtreeCost=""0"" Parallel=""0"" EstimateRebinds=""0"" EstimateRewinds=""0""><OutputList/><ConstantScan/></RelOp>
</ComputeScalar></RelOp>
</Concat></RelOp>
</TopSort></RelOp>
</MergeInterval></RelOp>
</NestedLoops></RelOp>
</QueryPlan>
</StmtSimple>
</Statements></Batch></BatchSequence></ShowPlanXML>";

        // Rules no sample has a case of, on a small plan; words inside comments and strings are not code
        [TestMethod]
        public void Rules_OnASmallPlan()
        {
            var plan = PlanParser.Parse(SmallPlan);
            var st = plan.Statements.Single();
            Assert.IsNotNull(Rule(plan, "ScalarUdf", 1, 0), "the Compute Scalar calls a scalar UDF");
            StringAssert.Contains(Rule(plan, "ScalarUdf", 1, 0).Message, "[dbo].[f]");
            Assert.IsNull(Rule(plan, "TableVariable", 1, 1), "a table variable is only read");
            Assert.IsFalse(plan.AllWarnings().Any(w => w.Message.Contains("UPPER()")), "the scan of 1,000 rows is cheap: no index to ask for");
            var wide = Rule(PlanParser.Parse(SmallPlan.Patch("TableCardinality=\"1000\"", "TableCardinality=\"100000\"")), "ExpensiveScan", 1, 1);
            StringAssert.Contains(wide.Message, "UPPER()", "the scan of 100,000 rows says why it scans");
            Assert.IsNotNull(Rule(plan, "HighCompileCpu", 1, null));
            StringAssert.Contains(Rule(plan, "MemoryGrantWait", 1, null).Message, "waited 2.5 s for");
            Assert.IsNull(Rule(PlanParser.Parse(SmallPlan.Patch("GrantWaitTime=\"2500\"", "GrantWaitTime=\"4\"")), "MemoryGrantWait", 1, null), "4 ms, not seconds");
            StringAssert.Contains(Rule(plan, "SerialPlan", 1, null).Message, "T-SQL scalar UDF");
            Assert.IsNotNull(Rule(plan, "OptimizeForUnknown", 1, null), "the hint in the code");
            Assert.IsNull(Rule(plan, "LocalVariables", 1, null), "RECOMPILE in the text");
            Assert.IsTrue(st.Warnings.Concat(st.Operators.SelectMany(o => o.Warnings)).All(w => w.Derived));

            // Hint only in a comment and a string: nothing to say
            var quiet = PlanParser.Parse(SmallPlan.Replace("option (optimize for unknown, recompile)", "/* optimize for unknown */ where c = 'optimize for unknown'"));
            Assert.IsNull(Rule(quiet, "OptimizeForUnknown", 1, null), "words in a comment or a string are not code");
            Assert.IsNull(Rule(quiet, "LocalVariables", 1, null), "a variable the query compares with nothing");
        }

        // Reported when the query compares the variable with something and no hint says what to do with its value
        [TestMethod]
        public void Rules_LocalVariables_AndTheHints()
        {
            const string hint = "option (optimize for unknown, recompile)";
            string Compared(string text) => SmallPlan.Patch("upper([c])=N'X'", "[c]=[@v]").Patch(hint, text);
            PlanWarning Local(string xml) => Rule(PlanParser.Parse(xml), "LocalVariables", 1, null);
            PlanWarning Unknown(string xml) => Rule(PlanParser.Parse(xml), "OptimizeForUnknown", 1, null);
            StringAssert.Contains(Local(Compared("")).Message, "Local variables @v:");
            Assert.IsNotNull(Local(Compared("order by recompile_count")), "a name, not the hint");
            Assert.IsNull(Local(Compared("option (maxdop 1, recompile)")));
            Assert.IsNotNull(Local(Compared("option (optimize for (@v = 5))")));
            foreach (var ignored in new[] { "option (optimize for (@v unknown))", "option (optimize for unknown)", "option (use hint ('DISABLE_PARAMETER_SNIFFING'))" })
            {
                Assert.IsNull(Local(Compared(ignored)), ignored);
                Assert.IsNotNull(Unknown(Compared(ignored)), ignored);
            }
            StringAssert.Contains(Unknown(Compared("option (optimize for (@v unknown, @w = 5))")).Message, "OPTIMIZE FOR (@v UNKNOWN) makes");
            Assert.IsNotNull(Local(Compared("option (optimize for (@w unknown))")), "the hint is about another one");
            // Through a value computed below the scan's operator
            var computed = OrJoin("[@v]", "[@p2]").Patch("<QueryPlan>", "<QueryPlan><ParameterList><ColumnReference Column=\"@v\"/></ParameterList>");
            Assert.IsNull(Local(computed));
            Assert.IsNotNull(Local(computed.Patch("<TableScan Ordered=\"0\" ForcedIndex=\"0\" ForceScan=\"0\" NoExpandHint=\"0\"><DefinedValues/><Object Database=\"[db]\" Schema=\"[dbo]\" Table=\"[o]\"/></TableScan>",
                "<TableScan><DefinedValues><DefinedValue><ColumnReference Column=\"Expr1005\"/><ScalarOperator ScalarString=\"[@v]+(1)\"/></DefinedValue></DefinedValues><Object Table=\"[o]\"/><Predicate><ScalarOperator ScalarString=\"[o].[A]=[@v]\"/></Predicate></TableScan>")));
        }

        // NOT IN over a nullable column: said once, on the join that looks for the NULLs or its spool; NOT EXISTS beside a list of values is not it
        [TestMethod]
        public void Rules_NotInNullable()
        {
            string Plan(string text, string inner, string predicate) => SmallPlan
                .Patch("select dbo.f(c) from @t where upper(c) = N'X' option (optimize for unknown, recompile)", text)
                .Patch("PhysicalOp=\"Compute Scalar\" LogicalOp=\"Compute Scalar\"", "PhysicalOp=\"Nested Loops\" LogicalOp=\"Left Anti Semi Join\"")
                .PatchRegex("(?s)<ComputeScalar>.*?(<RelOp NodeId=\"1\".*</RelOp>)\\s*</ComputeScalar>", m => "<NestedLoops Optimized=\"0\">" + m.Groups[1].Value
                    + "<RelOp NodeId=\"2\" PhysicalOp=\"" + inner + "\" LogicalOp=\"" + inner + "\" EstimateRows=\"1\" EstimatedTotalSubtreeCost=\"1\"><OutputList/><Top><RelOp NodeId=\"3\" PhysicalOp=\"Table Scan\" LogicalOp=\"Table Scan\" EstimateRows=\"1\" EstimatedTotalSubtreeCost=\"1\"><OutputList/>"
                    + "<TableScan><Object Table=\"[s]\"/><Predicate><ScalarOperator ScalarString=\"" + predicate + "\"/></Predicate></TableScan></RelOp></Top></RelOp></NestedLoops>");
            const string subquery = "select 1 from t where id not in (select n from s)";
            Assert.IsNotNull(Rule(PlanParser.Parse(Plan(subquery, "Top", "[s].[n] IS NULL")), "NotInNullable", 1, 0), "no spool: on the join");
            var spool = PlanParser.Parse(Plan(subquery, "Row Count Spool", "[s].[n] IS NULL"));
            StringAssert.Contains(Rule(spool, "NotInNullable", 1, 2).Message, "adds this spool");
            Assert.AreEqual(1, spool.AllWarnings().Count(w => w.Type == "NotInNullable"));
            Assert.IsNull(Rule(PlanParser.Parse(Plan(subquery, "Top", "[s].[n]=(1)")), "NotInNullable", 1, 0));
            Assert.IsNull(Rule(PlanParser.Parse(Plan("select 1 from t where id not in (1, 2) and not exists (select 1 from s where n is null)", "Top", "[s].[n] IS NULL")), "NotInNullable", 1, 0));
        }

        // A scan its parent stopped early, a Filter that lets every row through, a recursive CTE's spools, columnstore segments, the server's own aggregates
        [TestMethod]
        public void Rules_NoFalseAlarms()
        {
            string Ran(string counters) => SmallPlan.Patch("EstimateRows=\"100\" EstimateIO=\"4\"", "EstimateRows=\"100000\" EstimateIO=\"4\"")
                .Patch("<TableScan ", "<RunTimeInformation><RunTimeCountersPerThread Thread=\"0\" ActualExecutions=\"1\" ActualRows=\"501\" " + counters + "/></RunTimeInformation><TableScan ");
            Assert.IsNull(Rule(PlanParser.Parse(Ran("ActualEndOfScans=\"0\"")), "CardinalityEstimate", 1, 1), "stopped early");
            Assert.IsNotNull(Rule(PlanParser.Parse(Ran("ActualEndOfScans=\"1\"")), "CardinalityEstimate", 1, 1), "read to the end");
            var large = Ran("ActualEndOfScans=\"0\" ActualRowsRead=\"501\"").Patch("TableCardinality=\"1000\"", "TableCardinality=\"100000\"");
            Assert.IsNull(Rule(PlanParser.Parse(large), "ExpensiveScan", 1, 1), "501 rows read");

            foreach (var name in Samples.PlanFiles)
                foreach (var op in Samples.Plan(name).AllOperators)
                {
                    if (op.Warnings.Any(w => w.Type == "LateFilter") && op.ActualRows.HasValue) Assert.IsTrue(op.ActualRows < op.Children[0].ActualRows, name + " node " + op.NodeId + ": every row went on");
                    if (op.Stack == true) Assert.IsFalse(op.Warnings.Any(w => w.Type == "Spool"), name + " node " + op.NodeId + ": a recursive CTE");
                }

            var column = SmallPlan.Patch("TableCardinality=\"1000\"", "TableCardinality=\"1000\" EstimatedRowsRead=\"1500000\"");
            Assert.IsNotNull(Rule(PlanParser.Parse(column), "ResidualIO", 1, 1), "an estimated plan");
            column = column.Patch("<TableScan ", "<RunTimeInformation><RunTimeCountersPerThread Thread=\"0\" ActualRows=\"100\" ActualExecutions=\"1\"/></RunTimeInformation><TableScan Storage=\"ColumnStore\" ");
            Assert.IsNull(Rule(PlanParser.Parse(column), "ResidualIO", 1, 1), "the rows a columnstore read are not in the plan");

            Assert.IsNull(Rule(PlanParser.Parse(SmallPlan.Patch("[db].[dbo].[f](", "[sys].[GeographyUnionAggregate](")), "ScalarUdf", 1, 0));
        }

        // INSERT ... EXEC: said on the scan of the worktable the module's rows went through, with their count in an actual plan
        [TestMethod]
        public void Rules_InsertExec()
        {
            var scan = SmallPlan.Patch("PhysicalOp=\"Table Scan\" LogicalOp=\"Table Scan\"", "PhysicalOp=\"Parameter Table Scan\" LogicalOp=\"Parameter Table Scan\"");
            StringAssert.Contains(Rule(PlanParser.Parse(scan), "InsertExec", 1, 1).Message, "then to the target table. Insert");
            var actual = scan.Patch("<TableScan ", "<RunTimeInformation><RunTimeCountersPerThread Thread=\"0\" ActualRows=\"2650\" ActualExecutions=\"1\"/></RunTimeInformation><TableScan ");
            var warning = Rule(PlanParser.Parse(actual), "InsertExec", 1, 1);
            StringAssert.Contains(warning.Message, "(2,650 rows)");
            CollectionAssert.AreEqual(new[] { "Actual Rows" }, warning.Evidence.ToList());
            Assert.IsFalse(Samples.PlanFiles.Select(Samples.Plan).SelectMany(p => p.AllWarnings()).Any(w => w.Type == "InsertExec"), "no sample has one");
        }

        // A plain Top stops its scan early: said only of one that reads far more than it returns, and about the predicate; a Top N Sort reads it all
        [TestMethod]
        public void Rules_TopAboveScan_OnlyWhenItReadsMore()
        {
            const string predicate = "<Predicate><ScalarOperator ScalarString=\"upper([c])=N'X'\"/></Predicate>", rows = "TableCardinality=\"1000\"";
            var top = SmallPlan.Patch("PhysicalOp=\"Compute Scalar\" LogicalOp=\"Compute Scalar\"", "PhysicalOp=\"Top\" LogicalOp=\"Top\"");
            PlanWarning Said(string xml) => Rule(PlanParser.Parse(xml), "TopAboveScan", 1, 0);
            Assert.IsNull(Said(top.Patch(predicate, "")), "no predicate: only the rows returned are read");
            Assert.IsNull(Said(top.Patch(rows, rows + " EstimatedRowsRead=\"100\"")), "a predicate every row passes");
            StringAssert.Contains(Said(top.Patch(rows, rows + " EstimatedRowsRead=\"1000000\"")).Message, "An index on the predicate columns");
            Assert.IsNotNull(Said(top), "an old plan does not tell the rows read");
            StringAssert.Contains(Said(top.Patch("PhysicalOp=\"Table Scan\" LogicalOp=\"Table Scan\"", "PhysicalOp=\"Index Scan\" LogicalOp=\"Index Scan\"")).Message, "rows of the Index Scan");
            var sort = Said(top.Patch(predicate, "").Patch("PhysicalOp=\"Top\" LogicalOp=\"Top\"", "PhysicalOp=\"Sort\" LogicalOp=\"TopN Sort\""));
            StringAssert.Contains(sort.Message, "Top N Sort reads all rows of the Table Scan (node 1) to return a few. An index on the ORDER BY columns");
        }

        // The small plan as run: rows of its two operators, and what else they are to have
        private static string Ran(string plan, int rows, int scanned, string scanCounters = "")
        {
            string Counters(int n, string more) => "<RunTimeInformation><RunTimeCountersPerThread Thread=\"0\" ActualRows=\"" + n + "\" ActualExecutions=\"1\" ActualEndOfScans=\"1\" " + more + "/></RunTimeInformation>";
            return plan.PatchRegex("(NodeId=\"0\"[^>]*>\\s*<OutputList/>)", "$1" + Counters(rows, "")).PatchRegex("(NodeId=\"1\"[^>]*>\\s*<OutputList/>)", "$1" + Counters(scanned, scanCounters));
        }

        private static string As(string physical, string logical) =>
            SmallPlan.Patch("PhysicalOp=\"Compute Scalar\" LogicalOp=\"Compute Scalar\"", "PhysicalOp=\"" + physical + "\" LogicalOp=\"" + logical + "\"");

        // SELECT @x = column of many rows; not one row, nor variables that gather the rows
        [TestMethod]
        public void Rules_VariableFromManyRows()
        {
            PlanWarning Said(string text, int rows) => Rule(PlanParser.Parse(Ran(SmallPlan, rows, rows)
                .Patch("select dbo.f(c) from @t where upper(c) = N'X' option (optimize for unknown, recompile)", text)), "VariableFromManyRows", 1, null);
            StringAssert.Contains(Said("select @id = a from t", 20777).Message, "SELECT assigns @id from 20,777 rows");
            Assert.IsNotNull(Said("with x as (select a from t) select top (50) @id = a, @b = b from x where @id > 1", 50));
            Assert.IsNull(Said("select @id = a from t", 1));
            foreach (var other in new[] { "select a from t where b = @id", "select @s += a from t", "select @s = @s + a from t", "select @id = a, @s = isnull(@s + ',', '') + a from t", "select @id = a, @n -= 1 from t", "select a /* select @id = a */ from t" })
                Assert.IsNull(Said(other, 50), other);
            Assert.IsNull(Rule(PlanParser.Parse(SmallPlan.Patch("select dbo.f(c) from", "select @id = c from")), "VariableFromManyRows", 1, null), "an estimated plan has no rows");
        }

        // A parallel plan with as much CPU time as elapsed, 10% either way: more is a gain, much less is waiting
        [TestMethod]
        public void Rules_ParallelNoGain()
        {
            PlanWarning Said(int dop, int cpu, int elapsed) => Rule(PlanParser.Parse(SmallPlan.Patch("<QueryPlan NonParallelPlanReason=\"TSQLUserDefinedFunctionsNotParallelizable\"", "<QueryPlan DegreeOfParallelism=\"" + dop + "\"")
                .Patch("<ParameterList>", "<QueryTimeStats ElapsedTime=\"" + elapsed + "\" CpuTime=\"" + cpu + "\"/><ParameterList>")), "ParallelNoGain", 1, null);
            var said = Said(12, 3731, 3521);
            StringAssert.Contains(said.Message, "(DOP 12) without a gain: 3.7 s of CPU in 3.5 s");
            CollectionAssert.IsSubsetOf(new[] { "Actual Elapsed Time", "Actual Elapsed CPU Time", "Degree of Parallelism" },
                PlanProperties.Summary(said.Statement).Where(r => r.Marked).Select(r => r.Name).ToList());
            Assert.IsNotNull(Said(2, 900, 1000));
            Assert.IsNotNull(Said(2, 1100, 1000));
            Assert.IsNull(Said(2, 1101, 1000), "some gain");
            Assert.IsNull(Said(12, 899, 1000), "it waited");
            Assert.IsNull(Said(1, 1000, 1000), "one thread");
            Assert.IsNull(Said(12, 99, 99), "short");
        }

        // DISTINCT and UNION that met no duplicates: as many rows out as in, and none removed by a first pass either
        [TestMethod]
        public void Rules_NoDuplicates()
        {
            var actual = Samples.Plan(Samples.Actual);
            StringAssert.Contains(Rule(actual, "NoDuplicates", 7, 22).Message, "DISTINCT removed no duplicates: 20,474 rows");
            const string select = "select dbo.f(c) from", nothing = "<DefinedValues><DefinedValue><ColumnReference Column=\"Expr1001\"/><ScalarOperator ScalarString=\"[db].[dbo].[f]([c])\"/></DefinedValue></DefinedValues>";
            PlanWarning Said(string logical, string text, int rows, int scanned) =>
                Rule(PlanParser.Parse(Ran(As("Sort", logical), rows, scanned).Patch(nothing, "").Patch(select, text)), "NoDuplicates", 1, 0);
            Assert.IsNotNull(Said("Distinct Sort", "select distinct c from", 5000, 5000));
            Assert.IsNull(Said("Distinct Sort", "select distinct c from", 4999, 5000), "one was removed");
            Assert.IsNull(Said("Distinct Sort", "select distinct c from", 500, 500), "few rows");
            Assert.IsNull(Said("Distinct Sort", "select c from", 5000, 5000), "the optimizer's own");
            Assert.IsNull(Said("Sort", "select distinct c from", 5000, 5000));
            StringAssert.Contains(Said("Union", "select c from b union select c from", 5000, 5000).Message, "UNION ALL returns the same");
            Assert.IsNull(Said("Union", "select c from b union all select c from", 5000, 5000));
        }

        // Memory for rows of the declared length, not of the data; said in the large consumer's warning when there is one
        [TestMethod]
        public void Rules_WideRows()
        {
            var consumer = Rule(Samples.Plan(Samples.Actual), "LargeMemoryConsumer", 9, 7).Message;
            StringAssert.Contains(consumer, "sized for rows of 7.94 KB");
            Assert.IsFalse(consumer.Contains("The statement got"), "the size of the grant is there already");
            PlanWarning Said(int width, int used, int rows) => Rule(PlanParser.Parse(Ran(As("Sort", "Sort"), rows, rows)
                .Patch("EstimateRows=\"100\" EstimateIO=\"0\" EstimateCPU=\"0.1\" AvgRowSize=\"11\"", "EstimateRows=\"50000\" EstimateIO=\"0\" EstimateCPU=\"0.1\" AvgRowSize=\"" + width + "\"")
                .Patch("GrantedMemory=\"1024\" MaxUsedMemory=\"100\"", "GrantedMemory=\"141016\" MaxUsedMemory=\"" + used + "\"")), "WideRows", 1, 0);
            StringAssert.Contains(Said(2015, 4144, 50000).Message, "sized for rows of 1.97 KB");
            Assert.IsNull(Said(2015, 100000, 50000), "the data is that wide");
            Assert.IsNull(Said(60, 4144, 50000), "narrow rows");
            Assert.IsNull(Said(2015, 4144, 500), "the row count was off, not the width");
        }

        // A scan that was to end early and read on: a sentence of its residual I/O
        [TestMethod]
        public void Rules_RowGoal()
        {
            string Said(double without, int read) => Rule(PlanParser.Parse(Ran(SmallPlan, 1, 1, "ActualRowsRead=\"" + read + "\"")
                .Patch("TableCardinality=\"1000\"", "TableCardinality=\"1000\" EstimatedRowsRead=\"300000\" EstimateRowsWithoutRowGoal=\"" + without + "\"")), "ResidualIO", 1, 1).Message;
            StringAssert.Contains(Said(100000, 300000), "after about 300 of the 300,000 rows it read");
            Assert.IsFalse(Said(110, 300000).Contains("row goal"), "most of it was to be read anyway");
            Assert.IsFalse(Said(100000, 2900).Contains("row goal"), "few rows");
        }

        [TestMethod]
        public void Rules_DeepPaging()
        {
            string Page(string offset) => As("Top", "Top").Patch("<ComputeScalar>", "<Top>" + offset).Patch("</ComputeScalar>", "</Top>");
            var paged = Page("<OffsetExpression><ScalarOperator ScalarString=\"(250000)\"/></OffsetExpression>");
            StringAssert.Contains(Rule(PlanParser.Parse(Ran(paged, 10, 250010)), "DeepPaging", 1, 0).Message, "OFFSET skips 250,000 rows to return 10");
            Assert.IsNull(Rule(PlanParser.Parse(Ran(paged, 10, 110)), "DeepPaging", 1, 0), "the first pages");
            Assert.IsNull(Rule(PlanParser.Parse(Ran(Page(""), 10, 250010)), "DeepPaging", 1, 0), "no OFFSET");
        }

        [TestMethod]
        public void Rules_IgnoreDupKey()
        {
            StringAssert.Contains(Rule(PlanParser.Parse(Ran(As("Clustered Index Insert", "Insert"), 1000, 300001)), "IgnoreDupKey", 1, 0).Message, "threw away 299,001 of 300,001 rows");
            Assert.IsNull(Rule(PlanParser.Parse(Ran(As("Clustered Index Insert", "Insert"), 5000, 5000)), "IgnoreDupKey", 1, 0));
            Assert.IsNull(Rule(PlanParser.Parse(Ran(As("Table Insert", "Insert"), 1000, 300001)), "IgnoreDupKey", 1, 0), "not a clustered index");
        }

        // What the plan shows to be known or cheap is not called a guess or a cost
        [TestMethod]
        public void Rules_SayNothingFalse()
        {
            var example04 = Samples.Plan(Samples.Example04).AllOperators.Where(o => o.PhysicalOp == "Filter").ToList();
            Assert.IsTrue(example04.Any(o => o.StartupExpression == true), "the sample has startup filters");
            Assert.IsFalse(example04.Any(o => o.StartupExpression == true && o.Warnings.Any(w => w.Type == "LateFilter")), "they decide whether their input runs");

            var large = SmallPlan.Patch("TableCardinality=\"1000\"", "TableCardinality=\"100000\"");
            Assert.IsNull(Rule(PlanParser.Parse(large.Patch("StatementSubTreeCost=\"5\"", "StatementSubTreeCost=\"0.4\"")), "ExpensiveScan", 1, 1), "a cheap statement");

            var function = SmallPlan.Patch("PhysicalOp=\"Table Scan\" LogicalOp=\"Table Scan\"", "PhysicalOp=\"Table-valued function\" LogicalOp=\"Table-valued function\"")
                .Patch("<Object Table=\"[@t]\"/>", "<Object Database=\"[db]\" Schema=\"[dbo]\" Table=\"[f]\"/>");
            Assert.IsNotNull(Rule(PlanParser.Parse(function), "TableValuedFunction", 1, 1));
            var interleaved = function.Patch("<TableScan ",
                "<RunTimeInformation><RunTimeCountersPerThread Thread=\"0\" ActualRows=\"100\" ActualExecutions=\"1\" IsInterleavedExecuted=\"1\"/></RunTimeInformation><TableScan ");
            Assert.IsNull(Rule(PlanParser.Parse(interleaved), "TableValuedFunction", 1, 1), "interleaved execution: its rows are known");
        }

        // No index can seek on the scan's own column inside a function or a CASE; over a parameter, a computed value or
        // another table's column the scan's column is bare
        [TestMethod]
        public void Rules_NonSargable_OnlyOverTheScansOwnColumn()
        {
            string Advice(string predicate) => Rule(PlanParser.Parse(SmallPlan
                .Patch("TableCardinality=\"1000\"", "TableCardinality=\"100000\"")
                .Patch("<Object Table=\"[@t]\"/>", "<Object Database=\"[db]\" Schema=\"[dbo]\" Table=\"[T]\" Alias=\"[a]\"/>")
                .Patch("upper([c])=N'X'", predicate)), "ExpensiveScan", 1, 1).Message;
            const string id = "[db].[dbo].[T].[Id] as [a].[Id]", other = "[db].[dbo].[Other].[Id] as [o].[Id]", self = "[db].[dbo].[T].[Id] as [b].[Id]";
            foreach (var bare in new[]
            {
                id + "&gt;=CONVERT(datetime,[@d],0)", id + "=isnull([@p],(0))", id + "=isnull([Expr1003],(0))", id + "=isnull(" + other + ",(0))",
                id + "=isnull(" + self + ",(0))", id + "=CASE WHEN [@p]=(1) THEN (5) ELSE (6) END", "CASE WHEN [@End]=(1) THEN 'CASE' ELSE 'x' END='x' AND " + id + "=(1)",
            })
                Assert.IsFalse(Advice(bare).Contains("tests every row"), bare);
            foreach (var function in new[] { "isnull(" + id + ",(0))=(1)", id + "=isnull([@p],(0)) AND isnull([db].[dbo].[T].[Id],(0))=(1)", "isnull([@p]," + id + ")=(1)" })
                StringAssert.Contains(Advice(function), "the function ISNULL() over a column", function);
            StringAssert.Contains(Advice("dateadd(day,[@n]," + id + ")=[@d]"), "the function DATEADD() over a column");
            StringAssert.Contains(Advice("CONVERT(char(8)," + id + ",(112))='20130716'"), "the function CONVERT() over a column", "a type with a length");
            StringAssert.Contains(Advice("datediff(day,CONVERT_IMPLICIT(datetimeoffset(3)," + id + ",0),[@d])&lt;(5)"), "the function DATEDIFF() over a column");
            foreach (var calculation in new[] { id + "*(2)=(10)", "((1)+" + id + ")=(10)", id + "&amp;(32)=(32)" })
                StringAssert.Contains(Advice(calculation), "a calculation over a column", calculation);
            Assert.IsFalse(Advice(id + "=(-5)+[@p]").Contains("tests every row"), "the column is bare");
            var like = Advice(id + " like N'%x'");
            Assert.IsTrue(like.Contains("full-text index") && !like.Contains("other side"), like);
            foreach (var inCase in new[] { "CASE WHEN " + id + "=(1) THEN (5) ELSE (6) END=(5)", "CASE WHEN CASE WHEN [@p]=(1) THEN (1) END=(1) THEN " + id + " END=(5)" })
                StringAssert.Contains(Advice(inCase), "a CASE expression over a column", inCase);
        }

        #endregion

        #region Arrow colour

        // Arrow's colour: the model says how far and which way (-3..3: rows read against rows returned first, else the estimate; 0 within the skew rule), the layout carries it as it is
        [TestMethod]
        public void ArrowColour_FollowsTheEstimate()
        {
            foreach (var name in Samples.PlanFiles)
            {
                var plan = Samples.Plan(name);
                foreach (var op in plan.AllOperators)
                {
                    var d = op.EstimateDivergence;
                    Assert.AreEqual(op.HasEstimateSkew, d != 0, name + " node " + op.NodeId + ": the estimate's colour exactly when the row count is red");
                    if (d != 0)
                    {
                        Assert.IsTrue(d >= -3 && d <= 3);
                        Assert.AreEqual(op.ActualRows.Value > op.EstimateRowsTotal, d > 0, name + " node " + op.NodeId + ": warm for more rows than estimated");
                    }
                    var r = op.ReadDivergence;
                    Assert.IsTrue(r >= 0 && r <= 3, name + ": rows read are never fewer than returned");
                    if (r > 0) Assert.IsTrue(op.ActualRowsRead.Value >= op.ActualRows.Value * Thresholds.SkewRatio, name + " node " + op.NodeId);
                    Assert.AreEqual(r != 0 ? r : d, op.ArrowDivergence, name + " node " + op.NodeId + ": rows read first, then the estimate");
                }
                foreach (var st in plan.Statements.Where(s => s.Root != null))
                    foreach (var a in DiagramLayout.Layout(st, new FixedMeasurer()).Arrows)
                        Assert.AreEqual(a.Child.Operator.ArrowDivergence, a.Divergence, name);
            }
            // Bands: x10, x100, x1000 either way
            var example01 = Samples.Plan(Samples.Example01);
            Assert.IsTrue(example01.AllOperators.Any(o => o.EstimateDivergence == -3) && example01.AllOperators.Any(o => o.EstimateDivergence == -2), "fewer rows than estimated, by x100 and x1000");
            Assert.IsTrue(Samples.Plan(Samples.Example02).AllOperators.Any(o => o.EstimateDivergence == 2), "more rows than estimated, by x100");
            // Rows read against rows returned win over the estimate
            var readFar = Samples.PlanFiles.Select(Samples.Plan).SelectMany(p => p.AllOperators).Where(o => o.ReadDivergence > 0).ToList();
            Assert.IsTrue(readFar.Count > 0, "some sample reads far more rows than it returns");
            Assert.IsTrue(readFar.All(o => o.ArrowDivergence == o.ReadDivergence));
        }

        #endregion

        #region The small plan

        private const string SmallPlan = @"<ShowPlanXML xmlns=""http://schemas.microsoft.com/sqlserver/2004/07/showplan"" Version=""1.564"" Build=""16.0.1000.6"">
<BatchSequence><Batch><Statements>
<StmtSimple StatementText=""select dbo.f(c) from @t where upper(c) = N'X' option (optimize for unknown, recompile)"" StatementId=""1"" StatementCompId=""1"" StatementType=""SELECT"" StatementSubTreeCost=""5"" StatementEstRows=""100"" StatementOptmLevel=""FULL"">
<QueryPlan NonParallelPlanReason=""TSQLUserDefinedFunctionsNotParallelizable"" CompileCPU=""2500"" CompileTime=""2600"">
<MemoryGrantInfo SerialRequiredMemory=""512"" SerialDesiredMemory=""1024"" RequiredMemory=""512"" DesiredMemory=""1024"" RequestedMemory=""1024"" GrantWaitTime=""2500"" GrantedMemory=""1024"" MaxUsedMemory=""100""/>
<ParameterList><ColumnReference Column=""@v""/></ParameterList>
<RelOp NodeId=""0"" PhysicalOp=""Compute Scalar"" LogicalOp=""Compute Scalar"" EstimateRows=""100"" EstimateIO=""0"" EstimateCPU=""0.1"" AvgRowSize=""11"" EstimatedTotalSubtreeCost=""5"" Parallel=""0"" EstimateRebinds=""0"" EstimateRewinds=""0"">
<OutputList/>
<ComputeScalar>
<DefinedValues><DefinedValue><ColumnReference Column=""Expr1001""/><ScalarOperator ScalarString=""[db].[dbo].[f]([c])""/></DefinedValue></DefinedValues>
<RelOp NodeId=""1"" PhysicalOp=""Table Scan"" LogicalOp=""Table Scan"" EstimateRows=""100"" EstimateIO=""4"" EstimateCPU=""0.8"" AvgRowSize=""11"" EstimatedTotalSubtreeCost=""4.9"" TableCardinality=""1000"" Parallel=""0"" EstimateRebinds=""0"" EstimateRewinds=""0"">
<OutputList/>
<TableScan Ordered=""0"" ForcedIndex=""0"" ForceScan=""0"" NoExpandHint=""0"">
<DefinedValues/>
<Object Table=""[@t]""/>
<Predicate><ScalarOperator ScalarString=""upper([c])=N'X'""/></Predicate>
</TableScan>
</RelOp>
</ComputeScalar>
</RelOp>
</QueryPlan>
</StmtSimple>
</Statements></Batch></BatchSequence></ShowPlanXML>";

        #endregion
    }
}
