using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ExecutionPlan.Core;
using ExecutionPlan.Core.Compare;
using ExecutionPlan.Core.Diagram;

namespace ExecutionPlan.Tests
{
    // PlanComparison: two plans of a batch statement by statement. Compare_02 and Compare_01 are one report on
    // AdventureWorks2022 before and after tuning: a predicate made SARGable, correlated subqueries made one GROUP BY,
    // an OR split in two, a debug count removed, an index added, two statements swapped
    [TestClass]
    public class CompareTests
    {
        #region Statements

        private static string Shape(PlanComparison c) =>
            string.Join("; ", c.Pairs.Select(p => p.Caption + " " + p.Match + (p.Moved ? " moved" : "")));

        [TestMethod]
        public void Compare_TheSameBatch_PairsEveryStatementWithItself()
        {
            var plan = Samples.Plan(Samples.Example02);
            var c = PlanComparison.Of(plan, PlanParser.Parse(Samples.Text(Samples.Example02)));
            Assert.IsTrue(c.ByDuration);
            Assert.AreEqual(plan.Statements.Count, c.Pairs.Count, Shape(c));
            Assert.IsTrue(c.Pairs.All(p => p.Match == StatementMatch.Same && !p.Moved && p.A[0].Index == p.B[0].Index), Shape(c));
            Assert.AreEqual(0, Delta(c), 1e-9);
            // Repeated FETCH (statements 2 and 7, one QueryHash) pairs in its order
            Assert.AreEqual("B7 → A7", c.Pairs[6].Caption);
        }

        [TestMethod]
        public void Compare_TheTunedReport_FindsWhatChanged()
        {
            var c = PlanComparison.Of(Samples.Plan(Samples.Compare02), Samples.Plan(Samples.Compare01));
            Assert.IsTrue(c.ByDuration);
            Assert.AreEqual(
                "B1 → A1 Rewritten; B2 OnlyA; A2 OnlyB; B3 → A4 Rewritten moved; B4 → A3 Rewritten; B5 → A5 + A6 Split; B6 → A7 Same",
                Shape(c));
            var removed = c.Pairs.Single(p => p.Match == StatementMatch.OnlyA);
            Assert.AreEqual(-removed.ValueA ?? 0, removed.Delta.Value, 1e-9, "a removed statement saves all it took");
        }

        [TestMethod]
        public void Compare_EstimatedPlans_CompareCosts()
        {
            var estimated = Samples.Plan(Samples.Example04);
            var c = PlanComparison.Of(estimated, Samples.Plan(Samples.Example02));
            Assert.IsFalse(c.ByDuration, "one plan estimated: costs, not durations");
            Assert.IsTrue(c.Pairs.Where(p => p.A.Count > 0).All(p => p.ValueA == p.A.Sum(s => s.SubtreeCost)));
        }

        [TestMethod]
        public void Compare_MovedRemovedAndRewritten_Example_02()
        {
            // Second plan: statement 3 (SELECT) goes to the end, the second INSERT is removed, SELECT TOP becomes SELECT DISTINCT TOP with another QueryHash (a rewrite)
            var xml = XDocument.Parse(Samples.Text(Samples.Example02));
            XNamespace ns = "http://schemas.microsoft.com/sqlserver/2004/07/showplan";
            // One statement a batch
            var sequence = xml.Descendants(ns + "BatchSequence").First();
            var batches = sequence.Elements(ns + "Batch").ToList();
            batches[2].Remove();
            sequence.Add(batches[2]);
            batches[4].Remove();
            var top = batches[7].Descendants(ns + "StmtSimple").First();
            top.SetAttributeValue("QueryHash", "0x0000000000000001");
            top.SetAttributeValue("StatementText", ((string)top.Attribute("StatementText")).Replace("SELECT TOP(1000)", "SELECT DISTINCT TOP(1000)"));
            var c = PlanComparison.Of(Samples.Plan(Samples.Example02), PlanParser.Parse(xml.ToString()));

            Assert.AreEqual("B1 → A1 Same; B2 → A2 Same; B3 → A7 Same moved; B4 → A3 Same; B5 OnlyA; B6 → A4 Same; B7 → A5 Same; B8 → A6 Rewritten",
                Shape(c));
        }

        #endregion

        #region Operators of a pair

        [TestMethod]
        public void Compare_OperatorsOfAPair_MatchedWithWhatChanged()
        {
            var c = PlanComparison.Of(Samples.Plan(Samples.Compare02), Samples.Plan(Samples.Compare01));
            // OR split in two: the hash join became a merge join, the scans of two indexes seeks; the second statement's join is new
            var split = c.Pairs.Single(p => p.Match == StatementMatch.Split);
            var m = OperatorMatch.Of(split.A, split.B);
            var a5 = split.A[0];
            Assert.AreEqual("Hash Match → Merge Join", OperatorMatch.WhatChanged(a5.Root, m.CounterpartOf(a5.Root)));
            var scan = a5.Operators.Single(op => op.Object?.Index == "[IX_EmailAddress_EmailAddress]");
            Assert.AreEqual("Index Scan → Index Seek", OperatorMatch.WhatChanged(scan, m.CounterpartOf(scan)));
            Assert.AreSame(split.B[1], m.CounterpartOf(scan).Statement);
            Assert.AreEqual((3, 0, 4), Changes(m, split));
            Assert.AreEqual(OperatorChange.Added, m.ChangeOf(split.B[1].Root));
            Assert.AreSame(split.B[0], m.CounterpartOf(a5));
            // Correlated subqueries made one GROUP BY: their joins and scans removed, the sort kept
            var grouped = c.Pairs.Single(p => p.Caption == "B3 → A4");
            m = OperatorMatch.Of(grouped.A, grouped.B);
            Assert.AreEqual(OperatorChange.Same, m.ChangeOf(grouped.B[0].Root));
            var changes = Changes(m, grouped);
            Assert.AreEqual((0, 0), (changes.Added, grouped.B[0].Operators.Count(op => m.CounterpartOf(op) == null)));
            Assert.IsTrue(changes.Removed > 5, changes.Removed.ToString());
        }

        // Plan before is B, the one after A (StatementPair.Letter): an operator's row names the other plan
        [TestMethod]
        public void Compare_TheTooltip_NamesTheOtherPlanByItsLetter()
        {
            var c = PlanComparison.Of(Samples.Plan(Samples.Compare02), Samples.Plan(Samples.Compare01));
            var split = c.Pairs.Single(p => p.Match == StatementMatch.Split);
            var m = OperatorMatch.Of(split.A, split.B);
            string First(PlanOperator op)
            {
                var row = m.Tooltip(DiagramLayout.Layout(op.Statement, new FixedMeasurer()).NodeOf(op.NodeId)).Props[0];
                return row.Key + " = " + row.Value;
            }
            var before = split.A[0].Root;
            var after = m.CounterpartOf(before);
            StringAssert.StartsWith(First(before), "In A = A5, node " + after.NodeId + ": ");
            StringAssert.StartsWith(First(after), "In B = B5, node " + before.NodeId + ": ");
            Assert.AreEqual("Compared = Added: not in B", First(split.B[1].Root));

            var grouped = c.Pairs.Single(p => p.Caption == "B3 → A4");
            m = OperatorMatch.Of(grouped.A, grouped.B);
            Assert.AreEqual("Compared = Removed: not in A", First(grouped.A[0].Operators.First(op => m.ChangeOf(op) == OperatorChange.Removed)));
        }

        // Parent without a counterpart is not "matched" to the missing parent of a root: the nearest operator wins
        [TestMethod]
        public void Compare_ARoot_IsNoNeighbourOfAnUnmatchedParent()
        {
            string Op(int id, string name, string input = "") => "<RelOp NodeId=\"" + id + "\" PhysicalOp=\"" + name + "\" LogicalOp=\"" + name + "\">" + input + "</RelOp>";
            string Statement(string root) => "<StmtSimple StatementText=\"SELECT 1\"><QueryPlan>" + root + "</QueryPlan></StmtSimple>";
            PlanDocument Plan(string statements) => PlanParser.Parse("<ShowPlanXML xmlns=\"http://schemas.microsoft.com/sqlserver/2004/07/showplan\"><BatchSequence><Batch><Statements>"
                + statements + "</Statements></Batch></BatchSequence></ShowPlanXML>");
            var a = Plan(Statement(Op(0, "Filter", "<Filter>" + Op(1, "Compute Scalar") + "</Filter>")));
            var b = Plan(Statement(Op(0, "Compute Scalar")) + Statement(Op(0, "Top", "<Top>" + Op(1, "Compute Scalar") + "</Top>")));

            var m = OperatorMatch.Of(a.Statements, b.Statements);
            Assert.IsNull(m.CounterpartOf(a.Statements[0].Root), "the Filter has none");
            Assert.AreSame(b.Statements[1].Root.Children[0], m.CounterpartOf(a.Statements[0].Root.Children[0]));
        }

        // Estimated rows compared are those of all executions, as the diagram and the grids show them
        [TestMethod]
        public void Compare_Tooltip_EstimatedRowsAreOfAllExecutions()
        {
            var st = Samples.Plan(Samples.Estimated).Statements.First(s => s.Operators.Any(o => o.EstimateRowsTotal > o.EstimateRows + 1));
            var again = PlanParser.Parse(Samples.Text(Samples.Estimated)).Statements[st.Index];
            var op = st.Operators.First(o => o.EstimateRowsTotal > o.EstimateRows + 1);
            var node = DiagramLayout.Layout(st, new FixedMeasurer()).NodeOf(op.NodeId);
            var rows = DiagramText.Rows(op.EstimateRowsTotal);
            Assert.AreEqual(rows + " → " + rows, Samples.TipValue(OperatorMatch.Of(new[] { st }, new[] { again }).Tooltip(node), "Estimated Rows"));
        }

        // B against A over the whole plans: the pairs' differences summed
        private static double Delta(PlanComparison c) => c.Pairs.Sum(p => p.Delta ?? 0);

        // How many of the pair's operators changed, were removed (A's) and added (B's)
        private static (int Changed, int Removed, int Added) Changes(OperatorMatch m, StatementPair pair)
        {
            var a = pair.A.SelectMany(s => s.Operators).Select(m.ChangeOf).ToList();
            return (a.Count(c => c == OperatorChange.Changed), a.Count(c => c == OperatorChange.Removed),
                pair.B.SelectMany(s => s.Operators).Count(op => m.ChangeOf(op) == OperatorChange.Added));
        }

        #endregion

        #region Warnings and statistics

        [TestMethod]
        public void Compare_WarningsOfAPair_GoneNewAndStill()
        {
            var c = PlanComparison.Of(Samples.Plan(Samples.Compare02), Samples.Plan(Samples.Compare01));
            var pair = c.Pairs.Single(p => p.Caption == "B4 → A3");
            var diffs = WarningDiff.Of(pair.A, pair.B, OperatorMatch.Of(pair.A, pair.B));
            string Shape(WarningDiff d) => d.Change + " " + (d.Warning?.Type ?? "MissingIndex");
            Assert.AreEqual("Gone ExpensiveScan; New ResidualIO; New MissingIndex; Still OptimizerEarlyAbort; Still MissingIndex",
                string.Join("; ", diffs.Select(Shape)));
            // Temporary table by its own name, not tempdb's
            Assert.AreEqual("ON [dbo].[#orders] ([SalesOrderID]), impact 13.8%", diffs[2].Text);
            Assert.AreSame(pair.B[0], diffs[1].Statement);
            Assert.AreSame(pair.A[0], diffs[0].Statement);
        }

        [TestMethod]
        public void Compare_StatisticsOfAPair_GoneNewChangedAndSame()
        {
            var c = PlanComparison.Of(Samples.Plan(Samples.Compare02), Samples.Plan(Samples.Compare01));
            var pair = c.Pairs.Single(p => p.Caption == "B4 → A3");
            var diffs = StatisticsDiff.Of(pair.A, pair.B);
            string Shape(StatisticsDiff d) => d.Change + " " + d.Table + "." + (d.B ?? d.A).Statistics;
            Assert.AreEqual("New [Product].[AK_Product_Name]; Same [#orders].[_WA_Sys_00000001_AB721A30]; Same [Product].[PK_Product_ProductID]; "
                + "Same [SalesOrderDetail].[AK_SalesOrderDetail_rowguid]; Same [SalesOrderDetail].[IX_SalesOrderDetail_ProductID]; "
                + "Same [SalesOrderDetail].[PK_SalesOrderDetail_SalesOrderID_SalesOrderDetailID]", string.Join("; ", diffs.Select(Shape)));
            // Temporary table's auto-created statistics: another table, object id and last update each run, the same
            // column: no change
            Assert.AreNotEqual(diffs[1].A.Table, diffs[1].B.Table);
            Assert.AreNotEqual(diffs[1].A.Statistics, diffs[1].B.Statistics);
            Assert.AreNotEqual(diffs[1].A.LastUpdate, diffs[1].B.LastUpdate);
            Assert.IsFalse(diffs[1].LastUpdateChanged || diffs[1].SamplingChanged || diffs[1].ModificationsChanged);
            // In use: a side's heaviest operator on the index of that name, A's too though A did not load the statistics
            Assert.IsNull(diffs[0].A);
            Assert.AreEqual(6, diffs[0].OperatorA.NodeId);
            Assert.AreEqual(3, diffs[0].OperatorB.NodeId);
            Assert.IsNull(diffs[1].OperatorA);
            Assert.AreEqual(9, diffs[5].OperatorA.NodeId);
            Assert.AreEqual(8, diffs[5].OperatorB.NodeId);
        }

        // Another run of the same script: the server names the keys of temporary tables and table variables anew
        [TestMethod]
        public void Compare_KeysOfTemporaryTables_AreTheSameOnAnotherRun()
        {
            var text = Samples.Text(Samples.Actual);
            var again = Regex.Replace(text, @"\[PK__#([0-9A-F]{7}|[^\]]{1,8})__([0-9A-F]{8})[0-9A-F]{8}\]",
                m => "[PK__#" + (Regex.IsMatch(m.Groups[1].Value, "^[0-9A-F]{7}$") ? "0A1B2C3" : m.Groups[1].Value) + "__" + m.Groups[2].Value + "0123ABCD]");
            Assert.AreNotEqual(text, again);
            var c = PlanComparison.Of(PlanParser.Parse(text), PlanParser.Parse(again));
            foreach (var pair in c.Pairs)
            {
                Assert.AreEqual((0, 0, 0), Changes(OperatorMatch.Of(pair.A, pair.B), pair), pair.Caption);
                Assert.IsTrue(StatisticsDiff.Of(pair.A, pair.B).All(d => d.Change == StatisticsChange.Same), pair.Caption);
            }
            // Keys on other columns are two indexes
            var other = PlanParser.Parse(text.Replace("__B14003C2", "__B14003C3"));
            Assert.AreNotEqual(0, PlanComparison.Of(PlanParser.Parse(text), other).Pairs.Sum(p => Changes(OperatorMatch.Of(p.A, p.B), p).Changed));
        }

        #endregion

        #region Paired by hand

        [TestMethod]
        public void Compare_SwappedAndPairedByHand_TheTunedReport()
        {
            var c = PlanComparison.Of(Samples.Plan(Samples.Compare02), Samples.Plan(Samples.Compare01));
            PlanStatement A(int n) => c.A.Statements[n - 1];
            PlanStatement B(int n) => c.B.Statements[n - 1];

            var swapped = c.Swapped();
            Assert.AreSame(c.B, swapped.A);
            Assert.AreEqual(1, swapped.Pairs.Count(p => p.Match == StatementMatch.Merged), Shape(swapped));
            Assert.AreEqual(Shape(c), Shape(swapped.Swapped()));
            Assert.AreEqual(-Delta(c), Delta(swapped), 1e-6);

            // Removed statement and the added one paired
            Assert.AreEqual("B1 → A1 Rewritten; B2 → A2 Rewritten; B3 → A4 Rewritten moved; B4 → A3 Rewritten; B5 → A5 + A6 Split; B6 → A7 Same",
                Shape(c.Link(A(2), B(2))));
            // A4 joins B4's pair: B3 is left alone
            var joined = c.Link(A(4), B(4), c.Pairs.Single(p => p.A.Contains(A(4))));
            Assert.IsTrue(joined.Pairs.Any(p => p.Caption == "B4 → A3 + A4" && p.Match == StatementMatch.Split), Shape(joined));
            Assert.IsTrue(joined.Pairs.Any(p => p.Caption == "B3" && p.Match == StatementMatch.OnlyA), Shape(joined));
            // A6 out of the split: an added statement on its own
            var unlinked = c.Unlink(B(6), false);
            Assert.IsTrue(unlinked.Pairs.Any(p => p.Caption == "B5 → A5" && p.Match == StatementMatch.Rewritten), Shape(unlinked));
            Assert.IsTrue(unlinked.Pairs.Any(p => p.Caption == "A6" && p.Match == StatementMatch.OnlyB), Shape(unlinked));
            Assert.AreEqual(Delta(c), Delta(unlinked), 1e-6, "the same statements, paired otherwise: B against A the same");
        }

        #endregion
    }
}
