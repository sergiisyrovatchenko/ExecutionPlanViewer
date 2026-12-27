using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ExecutionPlan.Core;
using ExecutionPlan.Core.Diagram;

namespace ExecutionPlan.Tests
{
    // What the diagram shows of the model besides its geometry: header lines, node texts, tooltips, icons, modes
    [TestClass]
    public class DiagramTests
    {
        #region Shades and figures

        // Colours of an operator within its statement: its own time as a part of the heaviest operator's (that one
        // full), its percentage as a part of the highest in the mode
        [TestMethod]
        public void Shades_AreParts_OfTheStatementsHeaviest()
        {
            var plan = Samples.Plan(Samples.Example02);
            var timed = 0;
            foreach (var st in plan.Statements)
            {
                var nodes = DiagramLayout.Layout(st, new FixedMeasurer()).Nodes.Where(n => n.Operator != null && !n.IsStub).ToList();
                foreach (var kind in new[] { ShareKind.Duration, ShareKind.Cpu })
                {
                    var heaviest = DiagramLayout.HeaviestOwn(st, kind);
                    Assert.AreEqual(st.Operators.Max(o => DiagramLayout.Own(o, kind) ?? 0), heaviest, "#" + st.Index + " " + kind + ": the statement's heaviest own figure");
                    if (heaviest > 0) { timed++; Assert.AreEqual(1, nodes.Max(n => (kind == ShareKind.Duration ? n.DurationShade : n.CpuShade) ?? 0), "#" + st.Index + " " + kind + ": its heaviest is full"); }
                    foreach (var n in nodes)
                    {
                        var own = DiagramLayout.Own(n.Operator, kind);
                        var shade = kind == ShareKind.Duration ? n.DurationShade : n.CpuShade;
                        Assert.AreEqual(own.HasValue && heaviest > 0, shade.HasValue, n + ": " + kind);
                        if (shade.HasValue) Assert.AreEqual(own.Value / heaviest, shade.Value, 1e-9, n + ": " + kind);
                    }
                }
                foreach (var mode in DiagramCostMode.All)
                {
                    if (DiagramLayout.HeaviestShare(st, mode) > 0) Assert.AreEqual(1, nodes.Max(n => n.ShareShade(mode) ?? 0), 1e-9, "#" + st.Index + " " + mode + ": the highest percentage is full");
                    Assert.IsTrue(nodes.All(n => !(n.ShareShade(mode) < 0) && !(n.ShareShade(mode) > 1)), mode + ": parts");
                }
            }
            Assert.IsTrue(timed > 2, "statements with times, each with its own full colour");
            // Statement's node by what it adds on top of its operators; its total alone gets no colour
            int added = 0, plain = 0;
            foreach (var st in plan.Statements)
            {
                var node = DiagramLayout.Layout(st, new FixedMeasurer()).StatementNode;
                Assert.AreEqual(DiagramLayout.Part(st.ElapsedStepMs, DiagramLayout.HeaviestOwn(st, ShareKind.Duration)), node.DurationShade, "#" + st.Index + ": the statement's duration line");
                Assert.AreEqual(DiagramLayout.Part(st.CpuStepMs, DiagramLayout.HeaviestOwn(st, ShareKind.Cpu)), node.CpuShade, "#" + st.Index + ": its CPU line");
                if (node.DurationText == null) continue;
                if (node.DurationText.StartsWith("+")) added++;
                else { plain++; Assert.IsFalse(DiagramLayout.Tinted(node.DurationShade), "#" + st.Index + ": a total alone is not coloured"); }
            }
            Assert.IsTrue(added > 0 && plain > 0, "both in the sample: " + added + " / " + plain);
            Assert.IsNull(DiagramLayout.Part(5, 0), "no heaviest: no colour");
            Assert.IsFalse(DiagramLayout.Tinted(0.01), "under 2 % of the heaviest: none");
            Assert.IsTrue(DiagramLayout.Tinted(0.02));
        }

        // Logical reads (LOB included): beside the icon without inputs, else a line under the times; as deep a green as
        // they are near the statement's heaviest; short from ten thousand on
        [TestMethod]
        public void Reads_BesideTheIcon_OrUnderTheTimes()
        {
            var plan = Samples.Plan(Samples.Example02);
            int beside = 0, under = 0;
            foreach (var st in plan.Statements)
            {
                var heaviest = DiagramLayout.HeaviestOwn(st, ShareKind.Reads);
                foreach (var n in DiagramLayout.Layout(st, new FixedMeasurer()).Nodes.Where(n => n.Operator != null && !n.IsStub))
                {
                    var reads = DiagramLayout.Own(n.Operator, ShareKind.Reads);
                    Assert.AreEqual(reads > 0, n.ReadsText != null, n + ": a text when it read");
                    if (n.ReadsText == null) continue;
                    Assert.AreEqual(DiagramText.Reads(reads.Value), n.ReadsText, n.ToString());
                    Assert.AreEqual(n.Operator.Children.Count == 0, n.ReadsBeside, n + ": beside the icon without inputs");
                    Assert.AreEqual(reads.Value / heaviest, n.ReadsShade.Value, 1e-9, n + ": a part of the heaviest");
                    var times = (n.DurationText != null ? 1 : 0) + (n.CpuText != null ? 1 : 0);
                    Assert.AreEqual(times + (n.ReadsBeside ? 0 : 1), n.StatLines, n + ": a line under the times with inputs");
                    if (n.ReadsBeside) beside++; else under++;
                }
            }
            Assert.IsTrue(beside > 0 && under > 0, "both places in the sample: " + beside + " / " + under);
            Assert.IsNull(DiagramLayout.Layout(Samples.Plan(Samples.Estimated).Statements[0], new FixedMeasurer()).Nodes.FirstOrDefault(n => n.ReadsText != null), "an estimated plan has no reads");
            Assert.AreEqual("1 read", DiagramText.Reads(1));
            Assert.AreEqual("9,999 reads", DiagramText.Reads(9999));
            Assert.AreEqual("12.3K reads", DiagramText.Reads(12345));
            Assert.AreEqual("345K reads", DiagramText.Reads(345123));
            Assert.AreEqual("1.2M reads", DiagramText.Reads(1234567));
            Assert.AreEqual("3B reads", DiagramText.Reads(3e9));
        }

        [TestMethod]
        public void HeaderLines_FiguresAndStatementText()
        {
            var key = Samples.Plan(Samples.Actual);
            var st = key.Statements[0];
            // The status bar's times and reads, in its order and wording (no plan size, grant or threads)
            var figures = DiagramData.StatementFigures(st);
            var kinds = figures.Select(f => f.Kind).ToList();
            var order = new[] { StatementFigureKind.Compile, StatementFigureKind.Duration, StatementFigureKind.Cpu, StatementFigureKind.Waits, StatementFigureKind.Reads };
            CollectionAssert.AreEqual(order.Where(kinds.Contains).ToList(), kinds, string.Join(" | ", figures.Select(f => f.Kind + "=" + f.Text)));
            Assert.AreEqual(Figures.Duration(st.DurationMs), figures.Single(f => f.Kind == StatementFigureKind.Duration).Text);
            Assert.AreEqual(Figures.Count(st.TotalLogicalReads), figures.Single(f => f.Kind == StatementFigureKind.Reads).Text);
            // Estimated plan: no figures, not even its compile time; the header is the text and missing indexes
            var estimated = DiagramData.StatementFigures(Samples.Plan(Samples.Estimated).Statements[0]).Select(f => f.Kind).ToList();
            Assert.AreEqual(0, estimated.Count, string.Join(",", estimated));
            Assert.AreEqual("SELECT @From = MIN(h.OrderDate) , @To = MAX(h.OrderDate) , @MinTotal = AVG(h.TotalDue) FROM Sales.SalesOrderHeader AS h WHERE h.SalesPersonID = 274 AND h.OnlineOrderFlag = 0", DiagramData.StatementLine(key.Statements[0].StatementText, 200), "the second header line is the statement on one line");
        }

        // "Heaviest by ...": operators by their own figure, the heaviest first, those without it left out; an estimated
        // plan has the cost only
        [TestMethod]
        public void Heaviest_ByOwnFigure()
        {
            var plan = Samples.Plan(Samples.Example02);
            var all = plan.Statements.SelectMany(s => s.Operators).ToList();
            var byDuration = DiagramLayout.Heaviest(plan.Statements, ShareKind.Duration);
            Assert.IsTrue(byDuration.Count > 1, "an actual plan has operators with time of their own");
            CollectionAssert.AreEqual(byDuration.Select(o => o.ElapsedStepMs).ToList(), byDuration.Select(o => o.ElapsedStepMs).OrderByDescending(v => v).ToList(), "the heaviest first");
            Assert.AreEqual(all.Count(o => o.ElapsedStepMs > 0), byDuration.Count, "every operator with time of its own, no other");
            Assert.AreEqual(all.Max(o => o.CpuStepMs), DiagramLayout.Heaviest(plan.Statements, ShareKind.Cpu)[0].CpuStepMs, "its own CPU, not with its inputs");
            Assert.AreEqual(all.Max(o => o.OperatorCost), DiagramLayout.Heaviest(plan.Statements, ShareKind.Cost)[0].OperatorCost, "its own cost");
            var estimated = Samples.Plan(Samples.Example04);
            Assert.AreEqual(0, DiagramLayout.Heaviest(estimated.Statements, ShareKind.Duration).Count, "an estimated plan has no duration");
            Assert.IsTrue(DiagramLayout.Heaviest(estimated.Statements, ShareKind.Cost).Count > 0, "but its costs");
        }

        #endregion

        #region Tooltip, properties and predicates

        // Operator's tooltip opens with the Properties panel's Common, Actual, Estimated and Object rows: the same names,
        // values and order (both from PlanProperties.Summary), a line between the groups; every operator of every sample
        [TestMethod]
        public void Tooltip_OpensWithThePropertiesGroups()
        {
            var groups = new[] { "Common", "Actual", "Estimated", "Object" };
            var checkedOps = 0;
            foreach (var name in Samples.PlanFiles)
            {
                var plan = Samples.Plan(name);
                foreach (var st in plan.Statements)
                {
                    foreach (var op in st.Operators)
                    {
                        var rows = PlanProperties.OfOperator(op).Where(r => groups.Contains(r.Category)).ToList();
                        if (rows.Any(r => r.Name == "Object")) continue; // Several objects: the panel lists them, the tooltip shows the first
                        var tip = DiagramData.Tooltip(op);
                        var where = name + " #" + st.StatementId + " node " + op.NodeId;
                        // Share in a column of its own: the value without it, the share kept with the row
                        CollectionAssert.AreEqual(rows.Select(r => r.Name + " = " + r.Value).ToList(),
                            tip.Props.Take(rows.Count).Select((p, i) => p.Key + " = " + p.Value + (tip.Props.Shares.TryGetValue(i, out var share) ? Figures.Share(share.Key) : "")).ToList(), where);
                        CollectionAssert.AreEqual(rows.Select(r => r.ShareKind).ToList(), Enumerable.Range(0, rows.Count).Select(i => tip.Props.Shares.TryGetValue(i, out var share) ? share.Value : ShareKind.None).ToList(), where);
                        // A line where the group changes, none inside a group
                        var changes = Enumerable.Range(1, rows.Count - 1).Where(i => rows[i].Category != rows[i - 1].Category).ToList();
                        CollectionAssert.AreEqual(changes, tip.Props.Breaks.Where(i => i < rows.Count).ToList(), where + ": the lines between the groups");
                        // Then the panel's Other rows where each says: a figure or a set switch as a table row, an
                        // expression or a list as a section; a switch not set, the warnings (the window draws them) and
                        // the panel's own nowhere
                        foreach (var r in PlanProperties.Other(op))
                        {
                            if (r.Show == TipShow.None)
                                Assert.IsTrue(!tip.Sections.Any(s => s.Title == r.Name) && Samples.TipValue(tip, r.Name) == null, where + ": " + r.Name);
                            else if (r.Show != TipShow.Row) Assert.IsTrue(tip.Sections.Any(s => s.Title == r.Name && s.Code), where + ": " + r.Name);
                            else Assert.AreEqual(r.Value, Samples.TipValue(tip, r.Name), where + ": " + r.Name);
                            Assert.IsFalse(r.Show != TipShow.None && r.Value == "False", where + ": " + r.Name + " False is not shown");
                        }
                        checkedOps++;
                    }
                }
            }
            Assert.IsTrue(checkedOps > 100, "checked " + checkedOps);
        }

        // Lists of columns: short in the tooltip, qualified in the panel
        [TestMethod]
        public void Tooltip_HasColumnsAsItsOutputList_ThePanelTheirFullNames()
        {
            Assert.AreEqual("d.ProductID", OperatorCatalog.ShortColumn("[db].[Sales].[SalesOrderDetail].[ProductID] as [d]"));
            Assert.AreEqual("q.query_id Descending", OperatorCatalog.ShortColumn("[#tblQueries].[query_id] as [q] Descending"));
            Assert.AreEqual("#ProductSales.ProductID", OperatorCatalog.ShortColumn("[#ProductSales].[ProductID]"), "no alias: the table");
            Assert.AreEqual("Expr1011", OperatorCatalog.ShortColumn("[Expr1011]"));

            var hash = Samples.Plan(Samples.Actual).AllOperators.Single(o => o.Statement.StatementId == 5 && o.NodeId == 8);
            Assert.AreEqual("h.SalesOrderID", DiagramData.Tooltip(hash).Sections.Single(s => s.Title == "Hash Keys Build").Lines.Single());
            Assert.AreEqual("[AdventureWorks2022].[Sales].[SalesOrderHeader].[SalesOrderID] as [h]", PlanProperties.Other(hash).Single(r => r.Name == "Hash Keys Build").Value);
        }

        // Properties panel: SSMS's names and values for an operator (counters summed, a row per thread) and its statement
        [TestMethod]
        public void Properties_AsSsmsListsThem()
        {
            var plan = Samples.Plan(Samples.Actual);
            var st = plan.Statements[0];

            // Groups and their rows, in order: "group: row | row | ..."
            List<string> Groups(IEnumerable<PlanProperty> list) =>
                list.GroupBy(r => r.Category).Select(g => g.Key + ": " + string.Join(" | ", g.Select(r => r.Name))).ToList();

            var seek = st.Operators.First(o => o.PhysicalOp == "Index Seek");
            var rows = PlanProperties.OfOperator(seek);
            string Value(string name) => rows.Single(r => r.Name == name).Value;
            // Common: as the tooltip opens, without its description. Actual: times first (without inputs there is no
            // Operator Elapsed / CPU Time: they are its Actual ones), executions and rows, I/O. Estimated: costs (no
            // subtree cost: it is the operator cost), executions and rows. Object: a group of its own. Other: in the
            // tooltip's order, the output last
            CollectionAssert.AreEqual(new[]
            {
                "Common: Node ID | Physical / Logical Operation | Estimated / Actual Execution Mode",
                "Actual: Actual Elapsed Time | Actual Elapsed CPU Time | Number of Executions | Actual Number of Rows Read | Actual Number of Rows for All Executions"
                    + " | Actual Number of Batches | Actual Logical Reads | Actual Physical Reads | Actual Read Aheads | Actual LOB Logical Reads | Actual LOB Physical Reads"
                    + " | Actual LOB Read Aheads | Actual Scans | Actual End of Scans | Actual Data Size",
                "Estimated: Estimated Operator Cost | Estimated CPU Cost | Estimated I/O Cost | Estimated Number of Executions | Estimated Number of Rows to be Read"
                    + " | Estimated Number of Rows for All Executions | Estimated Rebinds | Estimated Rewinds | Estimated Row Size | Estimated Data Size",
                "Object: Alias | Database | Schema | Table | Index | Index Kind | Storage | Table Cardinality",
                "Other: Ordered | Scan Direction | Forced Index | Force Scan | Force Seek | No Expand | Seek Predicates | Defined Values | Output List",
            }, Groups(rows));
            Assert.IsNull(Samples.TipValue(DiagramData.Tooltip(seek), "Estimated Subtree Cost"), "nor in the tooltip");
            CollectionAssert.AreEqual(PlanProperties.Other(seek).Select(r => r.Name).ToList(), rows.Where(r => r.Category == "Other").Select(r => r.Name).ToList(),
                "one order for the panel and the tooltip");
            foreach (var name in new[] { "Estimated CPU Cost", "Estimated I/O Cost" })
            {
                var row = rows.Single(r => r.Name == name);
                Assert.IsTrue(row.Share == null && row.ShareKind == ShareKind.None, name + ": the figure alone, no share nor colour");
                Assert.AreEqual(row.Value, Samples.TipValue(DiagramData.Tooltip(seek), name), name + ": nor in the tooltip");
            }
            // Empty element (a Table Insert's <OutputList/>) is no row
            var insertPlan = Samples.Plan(Samples.Example02);
            var insert = insertPlan.AllOperators.First(o => o.PhysicalOp == "Table Insert");
            Assert.AreEqual(0, insert.OutputList.Count, "the sample's insert outputs nothing");
            Assert.IsFalse(PlanProperties.OfOperator(insert).Any(r => r.Name == "Output List"), "no empty Output List row");
            // Other rows, from the model; internal ids and columns (Primary Node ID, Segment Column, Action Column) and
            // the internal info nowhere, not even in the model
            IEnumerable<KeyValuePair<PlanOperator, IReadOnlyList<PlanProperty>>> RowsOf(PlanStatement s) =>
                s.Operators.Select(o => new KeyValuePair<PlanOperator, IReadOnlyList<PlanProperty>>(o, PlanProperties.OfOperator(o)));
            var all = insertPlan.Statements.SelectMany(RowsOf).Select(x => new { Op = x.Key, Rows = x.Value }).ToList();
            var hidden = new[] { "PrimaryNodeId", "SegmentColumn", "ActionColumn", "InternalInfo", "Primary Node ID", "Segment Column", "Action Column" };
            Assert.IsFalse(all.SelectMany(x => x.Rows).Any(r => hidden.Contains(r.Name)));
            Assert.IsFalse(Samples.PlanFiles.Select(Samples.Plan).SelectMany(p => p.AllOperators).SelectMany(o => o.Extras).Any(e => hidden.Contains(e.Name)), "not in the model");
            var merge = all.First(x => x.Op.OuterSideJoinColumns.Count > 0);
            var outerSide = merge.Rows.Single(r => r.Name == "Outer Side Join Columns");
            Assert.AreEqual(string.Join(", ", merge.Op.OuterSideJoinColumns), outerSide.Value);
            Assert.AreEqual(merge.Op.OuterSideJoinColumns.Count > 1 ? merge.Op.OuterSideJoinColumns.Count : 0, outerSide.Children.Count, "the columns under it when there are several");
            Assert.IsFalse(DiagramData.Tooltip(merge.Op).Sections.Any(s => s.Title.EndsWith("Side Join Columns")), "the panel's only, not the tooltip's");
            // Update's assignments: an item each, a line each in the tooltip, there without the paths
            List<string> Short(PlanOperator op, IEnumerable<string> items) => items.Select(i => ExecutionPlan.Core.Text.PredicateFormatter.ShortenAssignment(i, op.Object?.Table)).ToList();
            var update = all.First(x => x.Op.SetPredicates.Count == 1);
            var assignments = ExecutionPlan.Core.Text.PredicateFormatter.Items(update.Op.SetPredicates[0].Value);
            Assert.IsTrue(assignments.Count > 1, update.Op.SetPredicates[0].Value);
            var setRow = update.Rows.Single(r => r.Name == "Set Predicate");
            CollectionAssert.AreEqual(assignments.ToList(), setRow.Children.Select(r => r.Value).ToList());
            CollectionAssert.AreEqual(Short(update.Op, assignments), Samples.TipLines(DiagramData.Tooltip(update.Op), "Set Predicate").ToList());
            // MERGE, or an UPDATE of a key column: what it inserts and what it updates, apart
            var merged = Samples.Plan(Samples.Actual).AllOperators.First(o => o.SetPredicates.Count == 2);
            foreach (var set in merged.SetPredicates)
            {
                var name = "Set Predicate (" + set.Key + ")";
                var expected = ExecutionPlan.Core.Text.PredicateFormatter.Items(set.Value).ToList();
                CollectionAssert.AreEqual(expected, PlanProperties.OfOperator(merged).Single(r => r.Name == name).Children.Select(r => r.Value).ToList());
                CollectionAssert.AreEqual(Short(merged, expected), Samples.TipLines(DiagramData.Tooltip(merged), name).ToList());
            }
            CollectionAssert.AreEqual(new[] { "Insert", "Update" }, merged.SetPredicates.Select(s => s.Key).ToList());
            var build = all.First(x => x.Op.BuildResidual != null);
            Assert.AreEqual(build.Op.BuildResidual, build.Rows.Single(r => r.Name == "Build Residual").Value);
            // Hash join's residual and a merge's, each under its own name, in the panel and the tooltip
            var hash = all.First(x => x.Op.ProbeResidual != null);
            Assert.IsNull(hash.Op.Residual);
            Assert.AreEqual(hash.Op.ProbeResidual, hash.Rows.Single(r => r.Name == "Probe Residual").Value);
            Assert.IsFalse(hash.Rows.Any(r => r.Name == "Residual"));
            Assert.IsTrue(DiagramData.Tooltip(hash.Op).Sections.Any(s => s.Title == "Probe Residual"), "the tooltip names it as the panel does");
            var mergeResidual = all.First(x => x.Op.Residual != null);
            Assert.IsNull(mergeResidual.Op.ProbeResidual);
            Assert.AreEqual(mergeResidual.Op.Residual, mergeResidual.Rows.Single(r => r.Name == "Residual").Value);
            var large = Samples.Plan(LargeFixture.FileName).Statements.First(s => s.Operators.Any(o => o.BitmapCreator.HasValue));
            var bitmap = RowsOf(large).First(x => x.Key.BitmapCreator.HasValue);
            Assert.AreEqual(bitmap.Key.BitmapCreator.Value ? "True" : "False", bitmap.Value.Single(r => r.Name == "Bitmap Creator").Value);
            var top = all.First(x => x.Op.WithTies.HasValue);
            Assert.AreEqual("False", top.Rows.Single(r => r.Name == "With Ties").Value);
            Assert.AreEqual("False", all.First(x => x.Op.DmlRequestSort.HasValue).Rows.Single(r => r.Name == "DML Request Sort").Value, "True / False as the other switches");
            var tvf = all.First(x => x.Op.ParameterList.Count > 0 && x.Op.MemoryFractionInput.HasValue);
            Assert.AreEqual(string.Join(", ", tvf.Op.ParameterList), tvf.Rows.Single(r => r.Name == "Parameter List").Value);
            var fractions = tvf.Rows.Single(r => r.Name == "Memory Fractions");
            var same = tvf.Op.MemoryFractionInput == tvf.Op.MemoryFractionOutput;
            Assert.IsTrue((same ? fractions.Value.StartsWith("IN/OUT: ") && !fractions.Value.Contains(", ") : fractions.Value.StartsWith("IN: ") && fractions.Value.Contains(", OUT: ")) && fractions.Children.Count == 0, "one short row, one figure when the two are the same: " + fractions.Value);
            Assert.IsFalse(all.Where(x => !x.Op.Parallel).SelectMany(x => x.Rows).Any(r => r.Name == "Parallel"), "Parallel only when it is");
            // Operator with inputs: its own times after those with the inputs, its subtree cost before its own cost
            var loop = st.Operators.Single(o => o.PhysicalOp == "Nested Loops");
            // Data size that went through is the figure on the arrow out of it, in the tooltip too
            var loopRows = PlanProperties.OfOperator(loop);
            CollectionAssert.AreEqual(new[]
            {
                "Actual: Actual Elapsed Time | Actual Elapsed CPU Time | Operator Elapsed Time | Operator CPU Time | Number of Executions"
                    + " | Actual Number of Rows for All Executions | Actual Number of Batches | Actual Cumulative Total Reads | Actual End of Scans | Actual Data Size",
                "Estimated: Estimated Subtree Cost | Estimated Operator Cost | Estimated CPU Cost | Estimated I/O Cost | Estimated Number of Executions"
                    + " | Estimated Number of Rows for All Executions | Estimated Rebinds | Estimated Rewinds | Estimated Row Size | Estimated Data Size",
            }, Groups(loopRows).Where(g => g.StartsWith("Actual") || g.StartsWith("Estimated")).ToList());
            var dataSize = loopRows.Single(r => r.Name == "Actual Data Size").Value;
            Assert.AreEqual(Figures.Bytes(loop.AvgRowSize.Value * (double)loop.ActualRows.Value), dataSize);
            Assert.AreEqual(dataSize, Samples.TipValue(DiagramData.Tooltip(loop), "Actual Data Size"));
            var subtree = loopRows.Single(r => r.Name == "Estimated Subtree Cost");
            Assert.IsTrue(subtree.Share.HasValue && subtree.ShareKind == ShareKind.Cost && subtree.Value.EndsWith("%)"), "the subtree cost with its share of the statement, an amber bar: " + subtree.Value);
            Assert.AreEqual(DiagramData.Operation(seek).Value, Value("Physical / Logical Operation"), "as the tooltip writes it");
            Assert.AreEqual("True", Value("Ordered"), "the IndexScan element's attributes, as True / False");
            Assert.AreEqual("[IX_SalesOrderHeader_SalesPersonID]", Value("Index"));
            Assert.AreEqual("NonClustered", Value("Index Kind"));
            Assert.AreEqual("11 B", Value("Estimated Row Size"));
            var reads = rows.Single(r => r.Name == "Actual Logical Reads"); // With the other counters, not in a group
            Assert.AreEqual(seek.ActualLogicalReads?.ToString(System.Globalization.CultureInfo.InvariantCulture) + " (" + Figures.Percent(ExecutionPlan.Core.Diagram.DiagramLayout.Share(seek, DiagramCostMode.Io).Value) + ")", reads.Value, "the reads with their share, as the diagram writes it");
            Assert.AreEqual(0, reads.Children.Count, "one thread: the row alone, no \"All threads\" under it");

            // Parallel operator: a row per thread, in thread order, each with its share of the threads' sum
            var granted = Samples.Plan(Samples.Actual).Statements.Single(s => s.Warnings.Any(w => w.Type == "LargeMemoryGrant"));
            var parallel = granted.Operators.First(o => o.Parallel && o.ActualRows > 0);
            var counted = PlanProperties.OfOperator(parallel).Single(r => r.Name == "Actual Number of Rows for All Executions");
            var numbers = counted.Children.Select(c => int.Parse(c.Name.Substring("Thread ".Length), System.Globalization.CultureInfo.InvariantCulture)).ToList();
            Assert.IsTrue(numbers.Count > 1, "several threads");
            CollectionAssert.AreEqual(numbers.OrderBy(n => n).ToList(), numbers, "in thread order");
            Assert.IsTrue(counted.Children.Where(c => !c.Value.StartsWith("0")).All(c => Regex.IsMatch(c.Value, @"^\d[\d,]* \(\d+\.\d%\)$")), string.Join(" | ", counted.Children.Select(c => c.Value)));
            Assert.IsTrue(Value("Seek Predicates").Contains("(274)"), Value("Seek Predicates"));

            var stmt = PlanProperties.OfStatement(st);
            Assert.AreEqual("48 KB", stmt.Single(r => r.Name == "Cached Plan Size").Value);
            var notShown = new[] { "Physical Operation", "Statement Comp ID", "Cursor Operation", "Cursor Type", "Security Policy Applied", "Statement Parameterization Type", "Statistics Used", "Missing Indexes", "Warnings", "Parameter List" };
            Assert.IsFalse(Samples.PlanFiles.Select(Samples.Plan).SelectMany(p => p.Statements).SelectMany(s => PlanProperties.OfStatement(s)).Any(r => notShown.Contains(r.Name)), "not shown");
            var statements0 = Samples.PlanFiles.Select(Samples.Plan).SelectMany(p => p.Statements).ToList();
            foreach (var s in statements0)
            {
                var memory = PlanProperties.OfStatement(s);
                Assert.AreEqual(s.MemoryGrantKb.HasValue && (s.MemoryGrant?.GrantedMemory == null || s.MemoryGrant.GrantedMemory != s.MemoryGrantKb), memory.Any(r => r.Name == "Memory Grant"),
                    "@MemoryGrant only when MemoryGrantInfo does not say it or says another figure");
                Assert.IsFalse(memory.Any(r => r.Name == "Estimated Operator Cost" || r.Name == "Estimated Number of Rows Per Execution"), "a statement's operator cost is 0, its rows one execution's");
            }
            Assert.AreEqual("1 MB", Figures.Size(1024), "a size in KB in the unit it reads best in");
            // Statement's groups in order, XML names as words: parallelism with the statement, compilation with the actual
            // figures, the optimizer's view of the server with the estimates, the grant's details and SET options a row each
            CollectionAssert.AreEqual(new[]
            {
                "Statement: Statement ID | Statement Type | Statement | Query Hash | Query Plan Hash | Degree of Parallelism",
                "Actual: Actual Elapsed Time | Actual Elapsed CPU Time | Operator Elapsed Time | Operator CPU Time | Compile Time | Compile CPU | Compile Memory"
                    + " | Max Compile Memory | Cached Plan Size | Optimization Level | Reason For Early Termination Of Statement Optimization | Cardinality Estimation Model"
                    + " | Retrieved From Cache",
                "Estimated: Estimated Subtree Cost | Estimated CPU Cost | Estimated I/O Cost | Estimated Number of Rows for All Executions"
                    + " | Estimated Available Degree of Parallelism | Estimated Available Memory Grant | Estimated Pages Cached",
                "Memory Grant: Max Used Memory | Granted Memory | Serial Required Memory | Serial Desired Memory",
                "Options: QUOTED_IDENTIFIER | ARITHABORT | CONCAT_NULL_YIELDS_NULL | ANSI_NULLS | ANSI_PADDING | ANSI_WARNINGS | NUMERIC_ROUNDABORT",
            }, Groups(stmt));
            Assert.AreEqual("True", stmt.Single(r => r.Name == "ANSI_NULLS").Value);
            var statements = Samples.PlanFiles.Select(Samples.Plan).SelectMany(p => p.Statements).ToList();
            Assert.IsFalse(statements.SelectMany(s => s.Extras).Any(), "every attribute and element of the samples' statements is in the model: "
                + string.Join(", ", statements.SelectMany(s => s.Extras).Select(e => e.Name).Distinct()));
            Assert.IsFalse(statements.SelectMany(s => PlanProperties.OfStatement(s)).Any(r => string.IsNullOrEmpty(r.Value) && r.Children.Count == 0), "no empty row");
            // Waits one row each, the longest first
            var waited = Samples.Plan(Samples.Example02).Statements.First(s => s.Waits.Count > 1);
            var waitRows = PlanProperties.OfStatement(waited).Where(r => r.Category == "Waits").ToList();
            CollectionAssert.AreEqual(waited.Waits.OrderByDescending(w => w.WaitTimeMs).Select(w => w.WaitType).ToList(), waitRows.Select(r => r.Name).ToList());
            // Parallel plan's threads
            var threadStat = PlanProperties.OfStatement(granted);
            Assert.AreEqual("3", threadStat.Single(r => r.Name == "Branches").Value);
            Assert.AreEqual("35", threadStat.Single(r => r.Name == "Used Threads").Value);
            // Trace flag a row: its number, scope and when it was on (compile, run); by number
            var flagsXml = @"<ShowPlanXML xmlns=""http://schemas.microsoft.com/sqlserver/2004/07/showplan""><BatchSequence><Batch><Statements>
<StmtSimple StatementId=""1"" StatementText=""select 1"" StatementType=""SELECT""><QueryPlan>
<TraceFlags IsCompileTime=""true""><TraceFlag Value=""3226"" Scope=""Global""/><TraceFlag Value=""1118"" Scope=""Global""/></TraceFlags>
<TraceFlags IsCompileTime=""false""><TraceFlag Value=""3226"" Scope=""Global""/></TraceFlags>
</QueryPlan></StmtSimple></Statements></Batch></BatchSequence></ShowPlanXML>";
            var flagPlan = PlanParser.Parse(flagsXml);
            var flagRows = PlanProperties.OfStatement(flagPlan.Statements[0]).Where(r => r.Category == "Trace Flags").Select(r => r.Name + " = " + r.Value).ToList();
            CollectionAssert.AreEqual(new[] { "Global/Compile = 1118", "Global/Compile/Run = 3226" }, flagRows, "a row per scope and when, the flags by number");

            // Values a warning rests on are marked, as in the tooltip
            var grant = PlanProperties.OfStatement(granted);
            Assert.IsFalse(grant.Any(r => r.Name == "Memory Grant"), "the same figure as Granted Memory");
            Assert.IsTrue(grant.Single(r => r.Name == "Granted Memory").Marked);
            Assert.IsFalse(grant.Single(r => r.Name == "Desired Memory").Marked);
            var scan = Samples.Plan(Samples.Example02).AllOperators.Single(o => o.Statement.StatementId == 5 && o.NodeId == 15);
            var marked = PlanProperties.OfOperator(scan).Where(r => r.Marked).Select(r => r.Name).ToList();
            // This scan also dominates its statement (its cost and its table's rows too), and its estimate is off
            CollectionAssert.AreEquivalent(new[] { "Actual Number of Rows for All Executions", "Actual Number of Rows Read", "Estimated Number of Rows for All Executions", "Estimated Operator Cost", "Table Cardinality" }, marked);
            // Rows for all executions always, one execution's only when they differ, actual and estimated alike
            foreach (var each in Samples.PlanFiles.Select(Samples.Plan).SelectMany(p => p.AllOperators))
            {
                var eachRows = PlanProperties.OfOperator(each);
                Assert.IsTrue(eachRows.Any(r => r.Name == "Estimated Number of Rows for All Executions"), "node " + each.NodeId);
                Assert.AreEqual(Figures.Grouped(each.EstimateRowsTotal) != Figures.Grouped(each.EstimateRows),
                    eachRows.Any(r => r.Name == "Estimated Number of Rows Per Execution"), "node " + each.NodeId);
                var actualPer = eachRows.FirstOrDefault(r => r.Name == "Actual Number of Rows Per Execution");
                if (actualPer != null) Assert.AreNotEqual(eachRows.Single(r => r.Name == "Actual Number of Rows for All Executions").Value, actualPer.Value, "node " + each.NodeId);
                else Assert.IsTrue(!(each.ActualExecutions > 1) || Figures.Grouped(each.ActualRows.Value / (double)each.ActualExecutions.Value) == Figures.Grouped(each.ActualRows.Value), "node " + each.NodeId);
            }
        }

        // What the model does not name (a newer schema's attribute or element) is kept as an extra and shown last in Other, by
        // name, in the panel and the tooltip; a hidden one is not read, an input under an unknown element is still an input
        [TestMethod]
        public void Properties_ShowWhatTheModelDoesNotName()
        {
            var text = Samples.FirstStatement(Samples.Actual);
            var seekAt = Regex.Match(text, "<IndexScan ").Index;
            var patched = text.Substring(0, seekAt) + "<IndexScan ZetaFlag=\"true\" PrimaryNodeId=\"3\" " + text.Substring(seekAt + "<IndexScan ".Length);
            patched = Regex.Replace(patched, "(<IndexScan [^>]*>)", "$1<AlphaInfo Level=\"2\"><ColumnReference Table=\"[t]\" Column=\"c\" /></AlphaInfo><SegmentColumn><ColumnReference Column=\"Segment1\" /></SegmentColumn>", RegexOptions.None, TimeSpan.FromSeconds(5));
            var seek = PlanParser.Parse(patched).Statements[0].Operators.First(o => o.PhysicalOp == "Index Seek");
            CollectionAssert.AreEqual(new[] { "ZetaFlag = true", "AlphaInfo = Level: 2, [t].[c]" }, seek.Extras.Select(e => e.Name + " = " + e.Value).ToList());
            var other = PlanProperties.OfOperator(seek).Where(r => r.Category == "Other").Select(r => r.Name + " = " + r.Value).ToList();
            CollectionAssert.AreEqual(new[] { "AlphaInfo = Level: 2, [t].[c]", "ZetaFlag = True" }, other.Skip(other.Count - 2).ToList(), string.Join(" | ", other));
            Assert.AreEqual("True", Samples.TipValue(DiagramData.Tooltip(seek), "ZetaFlag"), "in the tooltip too");

            // Input under an element the parser does not know
            var loopText = Regex.Replace(text, "<NestedLoops ([^>]*)>", "<NestedLoops $1><Wrapper>", RegexOptions.None, TimeSpan.FromSeconds(5));
            loopText = loopText.Insert(loopText.IndexOf("</NestedLoops>", StringComparison.Ordinal), "</Wrapper>");
            var plain = Samples.Plan(Samples.Actual).Statements[0];
            var wrapped = PlanParser.Parse(loopText).Statements[0];
            Assert.AreEqual(plain.Operators.Count, wrapped.Operators.Count, "the inputs inside the unknown element parsed");
            Assert.AreEqual(plain.Root.Children.Count, wrapped.Root.Children.Count);
        }

        // Assignment in the tooltip: the table changed is named above it, the others by their alias or name alone
        [TestMethod]
        public void PredicateFormatter_ShortensAnAssignment()
        {
            string Short(string assignment) => ExecutionPlan.Core.Text.PredicateFormatter.ShortenAssignment(assignment, "[#t]");
            Assert.AreEqual("[a] = [Expr1001]", Short("[#t].[a] = [Expr1001]"));
            Assert.AreEqual("[a] = [ps].[a]", Short("[#t].[a] = #t.[a] as [ps].[a]"), "a temporary table without brackets");
            Assert.AreEqual("[a] = RaiseIfNullUpdate([ps].[a])", Short("[tempdb].[dbo].[#t].[a] as [ps].[a] = RaiseIfNullUpdate([tempdb].[dbo].[#t].[a] as [ps].[a])"));
            Assert.AreEqual("[a] = [t2].[b]+[#t].[a]", Short("[#t].[a] = [db].[dbo].[t2].[b]+[#t].[a]"), "no alias: the table's name");
            Assert.AreEqual("[CWT].[a] = (1)", Short("[CWT].[a] = (1)"), "another table than the one named");
            Assert.AreEqual("[a] = [db].[dbo].[f]([x].[b],N'it''s [q].[w].[e]')", Short("[#t].[a] = [db].[dbo].[f]([db].[dbo].[t2].[b] as [x].[b],N'it''s [q].[w].[e]')"), "a function's name and a literal stay");
            Assert.AreEqual("[a]]b] = [x].[c]]d]", Short("[#t].[a]]b] = [db].[dbo].[t2].[c]]d] as [x].[c]]d]"));
        }

        // Comma inside parentheses, CASE ... END, a string or [brackets] does not separate a list's items
        [TestMethod]
        public void PredicateFormatter_ItemsOfAList()
        {
            CollectionAssert.AreEqual(new[] { "[t].[a] = [Expr1001]", "[t].[b] = CONVERT(int,[x],0)", "[t].[c] = CASE WHEN [y]=(1) THEN 'a,b' ELSE N'c' END", "[t].[d,e] = (1)" },
                ExecutionPlan.Core.Text.PredicateFormatter.Items("[t].[a] = [Expr1001],[t].[b] = CONVERT(int,[x],0), [t].[c] = CASE WHEN [y]=(1) THEN 'a,b' ELSE N'c' END,[t].[d,e] = (1)").ToList());
            Assert.AreEqual(0, ExecutionPlan.Core.Text.PredicateFormatter.Items(" ").Count);
        }

        #endregion

        #region Shares and waits

        // Bars: an operator's logical reads with its inputs' (from where reads first appear) of the statement's; memory
        // figures of the largest of them (not Max Query Memory, a limit); each wait of all the waits
        [TestMethod]
        public void Shares_CumulativeReadsMemoryAndWaits()
        {
            var st = Samples.Plan(Samples.Example02).Statements.Last();
            long? Own(PlanOperator o) => o.ActualLogicalReads.HasValue || o.ActualLobLogicalReads.HasValue ? (o.ActualLogicalReads ?? 0) + (o.ActualLobLogicalReads ?? 0) : (long?)null;
            foreach (var o in st.Operators)
            {
                var under = o.Children.Where(c => c.ActualReadsCumulative.HasValue).Select(c => c.ActualReadsCumulative.Value).ToList();
                Assert.AreEqual(Own(o).HasValue || under.Count > 0 ? (Own(o) ?? 0) + under.Sum() : (long?)null, o.ActualReadsCumulative, "node " + o.NodeId);
            }
            Assert.AreEqual(st.OperatorReadsTotal, st.Root.ActualReadsCumulative, "the root's are all the reads");
            var rootRows = PlanProperties.OfOperator(st.Root).Select(r => r.Name).ToList();
            var root = PlanProperties.OfOperator(st.Root).Single(r => r.Name == "Actual Cumulative Total Reads");
            Assert.IsTrue(root.Share == 100 && root.ShareKind == ShareKind.Reads, root.Value);
            Assert.IsTrue(DiagramData.Tooltip(st.Root).Props.Any(p => p.Key == "Actual Cumulative Total Reads"), "in the tooltip too");
            foreach (var o in st.Operators)
            {
                var names = PlanProperties.OfOperator(o).Select(r => r.Name).ToList();
                Assert.AreEqual(o.Children.Any(c => c.ActualReadsCumulative.HasValue), names.Contains("Actual Cumulative Total Reads"), "only when an input read: node " + o.NodeId);
                if (names.Contains("Actual Cumulative Total Reads") && names.Contains("Actual Logical Reads"))
                    Assert.IsTrue(names.IndexOf("Actual Cumulative Total Reads") < names.IndexOf("Actual Logical Reads"), "above the operator's own");
            }

            var grant = Samples.Plan(Samples.Example02).Statements.First(s => s.Waits.Count > 1 && s.MemoryGrant != null);
            var rows = PlanProperties.OfStatement(grant);
            var memory = rows.Where(r => r.Category == "Memory Grant" && r.Share.HasValue).ToList();
            Assert.IsTrue(memory.Count > 0 && memory.All(r => r.ShareKind == ShareKind.Memory && !r.Value.Contains("%")) && memory.Max(r => r.Share) == 100, "a bar, no percent: " + string.Join(" | ", memory));
            var grantNames = rows.Where(r => r.Category == "Memory Grant").Select(r => r.Name).ToList();
            Assert.AreEqual(0, grantNames.IndexOf("Max Used Memory"), "Max Used first");
            var top = grant.Waits.OrderByDescending(w => w.WaitTimeMs).First();
            Assert.AreEqual(top.WaitType + Figures.Share(top.WaitTimeMs * 100.0 / grant.TotalWaitMs.Value), StatementColumns.All.Single(c => c.Header == StatementColumns.TopWaitHeader).Value(grant), "the top wait with its share, no time");
            var lone = Samples.Plan(Samples.Example02).Statements.First(s => s.Waits.Count == 1);
            Assert.AreEqual(lone.TopWait.WaitType, StatementColumns.All.Single(c => c.Header == StatementColumns.TopWaitHeader).Value(lone), "a lone wait has no share");
            Assert.IsNull(rows.Single(r => r.Name == "Max Query Memory").Share, "the limit has no share");
            var waits = rows.Where(r => r.Category == "Waits").ToList();
            Assert.IsTrue(waits.All(r => r.ShareKind == ShareKind.Wait && !r.Value.Contains("waits")), string.Join(" | ", waits));
            Assert.AreEqual(100, waits.Sum(r => r.Share.Value), 0.001, "the waits' shares of all the waits");
        }

        // Waits a grid's tooltip shows (Statements, Overview): the rows of the statement tooltip's Wait Stats; a plan's
        // are its statements' summed by wait type, its Top wait the longest
        [TestMethod]
        public void WaitStats_AreTheStatementTooltipsTable_AndAPlansAreSummed()
        {
            var plan = Samples.Plan(Samples.Example02);
            var st = plan.Statements.First(s => s.Waits.Count > 1);
            var tip = DiagramData.WaitStats(st.Waits);
            var section = tip.Sections.Single();
            Assert.AreEqual("Wait Stats", section.Title);
            var own = DiagramData.Tooltip(st).Sections.Single(s => s.Title == "Wait Stats");
            CollectionAssert.AreEqual(own.Pairs.ToList(), section.Pairs.ToList(), "the rows of the statement's tooltip");
            CollectionAssert.AreEqual(((TooltipPairs)own.Pairs).Shares.ToList(), ((TooltipPairs)section.Pairs).Shares.ToList(), "their shares and bars");
            Assert.IsNull(DiagramData.WaitStats(new PlanWait[0]), "no waits, no tooltip");
            // Two waits past a long together: their shares, no OverflowException
            var huge = new PlanWait { WaitType = "WRITELOG", WaitTimeMs = 6000000000000000000 };
            CollectionAssert.AreEqual(new double?[] { 50, 50 }, PlanProperties.WaitRows(new[] { huge, huge }).Select(r => r.Share).ToArray());

            var summed = plan.Totals.Waits;
            var types = plan.Statements.SelectMany(s => s.Waits).Select(w => w.WaitType).Distinct().ToList();
            Assert.AreEqual(types.Count, summed.Count, "a row per wait type");
            foreach (var w in summed)
            {
                var all = plan.Statements.SelectMany(s => s.Waits).Where(x => x.WaitType == w.WaitType).ToList();
                Assert.AreEqual(all.Sum(x => x.WaitTimeMs), w.WaitTimeMs, w.WaitType + ": the time summed");
                Assert.AreEqual(all.Sum(x => x.WaitCount), w.WaitCount, w.WaitType + ": the count summed");
            }
            CollectionAssert.AreEqual(summed.Select(w => w.WaitTimeMs).OrderByDescending(x => x).ToList(), summed.Select(w => w.WaitTimeMs).ToList(), "the longest first");
            var top = summed[0];
            Assert.AreEqual(top.WaitType + Figures.Share(top.WaitTimeMs * 100.0 / plan.Totals.WaitMs.Value), StatementColumns.TopWait(summed), "the plan's top wait with its share");
            Assert.IsNull(StatementColumns.TopWait(new PlanWait[0]));
        }

        // Grids' tooltips over Cost, Duration, CPU and Reads: the figure by kind of operator or by table, the nine
        // biggest, the rest summed in a tenth row, each with its share of them all
        [TestMethod]
        public void FigureParts_AreTheTopNine_AndTheRestSummed()
        {
            foreach (var name in new[] { Samples.Example02, Samples.Actual, Samples.Estimated })
            {
                var plan = Samples.Plan(name);
                var operators = plan.Statements.SelectMany(s => s.Operators).ToList();
                foreach (var kind in new[] { ShareKind.Cost, ShareKind.Duration, ShareKind.Cpu })
                {
                    double? Own(PlanOperator o) => kind == ShareKind.Cost ? o.OperatorCost : kind == ShareKind.Duration ? (double?)o.ElapsedStepMs : o.CpuStepMs;
                    var kinds = operators.Where(o => Own(o) > 0).GroupBy(OperatorCatalog.Label)
                        .Select(g => new { g.Key, Sum = g.Sum(o => Own(o).Value) }).OrderByDescending(g => g.Sum).ToList();
                    var tip = DiagramData.ByOperator(operators, kind);
                    var who = name + ", " + kind;
                    if (kinds.Count == 0) { Assert.IsNull(tip, who + ": none, no tooltip"); continue; }
                    var table = (TooltipPairs)tip.Sections.Single().Pairs;
                    StringAssert.EndsWith(tip.Sections[0].Title, "by operator", who);
                    Assert.AreEqual(Math.Min(kinds.Count, 10), table.Count, who + ": ten rows at most");
                    Assert.AreEqual(kinds[0].Key, table[0].Key, who + ": the costliest kind first");
                    Assert.AreEqual(100, table.Shares.Values.Sum(s => s.Key), 0.001, who + ": the shares of all of them");
                    Assert.IsTrue(table.Shares.Values.All(s => s.Value == kind), who);
                    if (kinds.Count > 10)
                    {
                        Assert.AreEqual("Other " + (kinds.Count - 9) + " operators", table[9].Key, who + ": the rest in one row");
                        Assert.AreEqual(kinds.Skip(9).Sum(g => g.Sum) * 100 / kinds.Sum(g => g.Sum), table.Shares[9].Key, 0.001, who);
                    }
                    else Assert.IsFalse(table.Any(p => p.Key.StartsWith("Other ")), who + ": every kind itself");
                }

                var reads = DiagramData.ReadsByTable(TableAccess.Of(operators, TableGrouping.Table));
                var read = TableAccess.Of(operators, TableGrouping.Table).Where(a => (a.ActualLogicalReads ?? 0) + (a.ActualLobLogicalReads ?? 0) > 0).Select(a => a.Name).Distinct().Count();
                if (read == 0) { Assert.IsNull(reads, name + ": no reads, no tooltip"); continue; }
                Assert.AreEqual("Reads by table", reads.Sections.Single().Title);
                Assert.AreEqual(Math.Min(read, 10), reads.Sections[0].Pairs.Count, name + ": reads, ten rows at most");
            }
            Assert.IsNotNull(DiagramData.ByOperator(Samples.Plan(Samples.Estimated).Statements.SelectMany(s => s.Operators), ShareKind.Cost), "an estimated plan has its cost");
            Assert.IsNull(DiagramData.ByOperator(Samples.Plan(Samples.Estimated).Statements.SelectMany(s => s.Operators), ShareKind.Duration), "and no duration");

            // The Statements grid's columns that have such a tooltip
            var st = Samples.Plan(Samples.Actual).Statements.First(s => s.Waits.Count > 0 && s.TotalLogicalReads > 0);
            CollectionAssert.AreEqual(new[] { "SubtreeCost", "DurationMs", "CpuMs", "WaitMs", "TopWait", "LogicalReads" },
                StatementColumns.All.Select(c => c.Name).Where(c => DiagramData.FigureTip(c, st.Operators, st.Waits) != null).ToList());
        }

        // Estimated plan: the cost alone above the operators. Its CPU and I/O are one execution's: times the executions
        // they would overstate an operator run again and again
        [TestMethod]
        public void EstimatedPlan_HasTheCostOnly()
        {
            var st = Samples.Plan(Samples.Estimated).Statements[0];
            Assert.IsFalse(st.Plan.IsActual);
            foreach (var n in DiagramLayout.Layout(st, new FixedMeasurer()).Nodes.Where(n => n.Operator != null))
            {
                Assert.AreEqual(n.CostPct, n.SharePct(DiagramCostMode.Cost).Value, 1e-9, "node " + n.Operator.NodeId);
                foreach (var mode in new[] { DiagramCostMode.Duration, DiagramCostMode.Cpu, DiagramCostMode.Io })
                    Assert.IsNull(n.SharePct(mode), "node " + n.Operator.NodeId + ": no " + mode + " in an estimated plan");
            }
        }

        // Show Cumulative Costs: an operator's figure with its inputs' as a share of the statement's (in the cost mode
        // the subtree cost's); the root's is the whole statement's
        [TestMethod]
        public void CumulativeCosts_AreTheOperatorsWithTheirInputs()
        {
            var st = Samples.Plan(Samples.Example02).Statements.First(s => s.Root?.Children.Count > 0 && s.Plan.IsActual);
            var nodes = DiagramLayout.Layout(st, new FixedMeasurer()).Nodes.Where(n => n.Operator != null).ToList();
            foreach (var n in nodes)
            {
                Assert.AreEqual(n.Operator.SubtreeCostPercent, n.TotalPct(DiagramCostMode.Cost).Value, 1e-9, "node " + n.Operator.NodeId);
                foreach (var mode in DiagramCostMode.All)
                {
                    Assert.AreEqual(DiagramLayout.TotalShare(n.Operator, mode), n.TotalPct(mode), "node " + n.Operator.NodeId + " " + mode);
                    Assert.IsTrue(!(n.TotalShade(mode) < 0) && !(n.TotalShade(mode) > 1), mode + ": parts");
                    if (n.Operator.Children.Count == 0 && mode == DiagramCostMode.Cost)
                        Assert.AreEqual(n.SharePct(mode).Value, n.TotalPct(mode).Value, 1e-6, "an operator without inputs: its own");
                }
            }
            var root = nodes.Single(n => n.Operator == st.Root);
            Assert.AreEqual(100, root.TotalPct(DiagramCostMode.Cost).Value, 0.5, "the root: the whole statement");
            Assert.IsTrue(nodes.All(n => n.TotalPct(DiagramCostMode.Cost) <= root.TotalPct(DiagramCostMode.Cost) + 1e-9), "no operator above it");
            Assert.IsNull(DiagramLayout.Layout(st, new FixedMeasurer()).Nodes.Single(n => n.Operator == null && !n.IsStub).TotalPct(DiagramCostMode.Cost), "the statement's node: its cost, no percentage");
        }

        #endregion

        #region Statement header and tooltips

        [TestMethod]
        public void MissingIndexes_OneHeaderLineEach()
        {
            // One green header line each (SSMS wording)
            var suggested = Samples.Plan(Samples.Example01);
            var miLine = suggested.Statements[0].MissingIndexes[0].HeaderLine;
            Assert.IsTrue(miLine.StartsWith("Missing Index (Impact 95.8%): CREATE NONCLUSTERED INDEX [IX_tblQAEvents_") && miLine.Contains("] ON [DB].[dbo].[tblQAEvents] (") && miLine.Contains(") INCLUDE (") && !miLine.Contains("\n") && !miLine.EndsWith(";"), miLine);
            Assert.AreEqual(0, Samples.Plan(Samples.Actual).Statements[0].MissingIndexes.Count, "none when the plan has none");
        }

        [TestMethod]
        public void Tooltips_ExecutionModeCostsAndNoWarningsSection()
        {
            var key = Samples.Plan(Samples.Actual);
            Assert.IsTrue(Samples.HasTipPair(key.Statements, "Estimated / Actual Execution Mode", "Row"), "the tooltip carries the runtime mode in one row with the estimated one (equal: one value)");
            var estimatedOnly = Samples.Plan(Samples.Estimated).Statements;
            Assert.IsTrue(Samples.HasTipPair(estimatedOnly, "Estimated Execution Mode", "Row"), "an estimated plan has only the estimated mode");
            Assert.IsFalse(Samples.Tooltips(estimatedOnly).SelectMany(t => t.AllPairs()).Any(p => p.Key.Contains("Actual Execution Mode")), "no actual mode row without runtime figures");
            Assert.IsTrue(Samples.HasTipPair(key.Statements, "Estimated Subtree Cost", "0.1483"), "costs as the plan writes them (Figures.Cost)");
            foreach (var name in Samples.PlanFiles)
                foreach (var t in Samples.Tooltips(Samples.Plan(name).Statements))
                {
                    Assert.IsFalse(t.AllPairs().Any(p => p.Key.EndsWith("Cost") && !Regex.IsMatch(p.Value, @"^-?\d{1,3}(,\d{3})*(\.\d{4})?(\s|$)")), name + ": costs with thousands separators, four decimals or none (Figures.Cost; an I/O cost may be negative)");
                    Assert.IsFalse(t.AllPairs().Any(p => Regex.IsMatch(p.Value, @"\(\d+(\.\d{2,})?%\)")), name + ": shares with one decimal, as the diagram writes them");
                    Assert.IsFalse(t.Sections.Any(s => s.Title == "Warnings"), name + ": the warnings are the node's, drawn by the window before the sections, not a section of the tooltip data");
                    Assert.IsFalse(t.AllPairs().Any(p => string.IsNullOrEmpty(p.Value)), name + ": no empty row");
                }
        }

        #endregion

        #region Costs and times

        [TestMethod]
        public void Costs_StatementSplitIntoCpuAndIo()
        {
            // Actual and estimated plan alike: the subtree cost, its CPU (the operators' EstimateCPU times their
            // executions) and the rest, the I/O; figures alone in the panel and the tooltip, no share nor colour
            foreach (var st in new[] { Samples.Plan(Samples.Actual).Statements[0], Samples.Plan(Samples.Estimated).Statements[0] })
            {
                var rows = PlanProperties.OfStatement(st).Where(r => r.Category == "Estimated").ToList();
                CollectionAssert.AreEqual(new[] { "Estimated Subtree Cost", "Estimated CPU Cost", "Estimated I/O Cost" }, rows.Take(3).Select(r => r.Name).ToList());
                var cpu = rows[1]; var io = rows[2];
                Assert.IsTrue(new[] { cpu, io }.All(r => r.Share == null && r.ShareKind == ShareKind.None), "no shares nor colours");
                Assert.AreEqual(Figures.Cost(st.EstimateCpuTotal), cpu.Value);
                Assert.AreEqual(st.SubtreeCost, st.EstimateCpuTotal + double.Parse(io.Value, System.Globalization.CultureInfo.InvariantCulture), 1e-3, "the two make the cost");
                Assert.AreEqual(cpu.Value, Samples.TipValue(DiagramData.Tooltip(st), "Estimated CPU Cost"), "the tooltip says the same");
                Assert.AreEqual(io.Value, Samples.TipValue(DiagramData.Tooltip(st), "Estimated I/O Cost"), "the tooltip says the same");
            }
            // Row goal took the cost below the CPU: the I/O is negative, as in the Statements grid
            var goal = Samples.Plan(Samples.Example01).Statements[0];
            Assert.IsTrue(goal.IoCost < 0, "the sample still has a row goal");
            var goalRows = PlanProperties.OfStatement(goal).Where(r => r.Name == "Estimated CPU Cost" || r.Name == "Estimated I/O Cost").ToList();
            Assert.AreEqual(2, goalRows.Count);
            Assert.IsTrue(goalRows.All(r => r.Share == null), "no shares");
        }

        [TestMethod]
        public void Times_StatementTotalsAndOperatorShares()
        {
            var timed = Samples.Plan(Samples.Example01).Statements[0];
            // Statement's totals and what they add on top of the root operator (480 vs 478 ms, 474 vs 472 ms)
            var node = DiagramLayout.Layout(timed, new FixedMeasurer()).StatementNode;
            Assert.AreEqual("+2 ms = 480 ms", node.DurationText, "statement duration with the remainder over the root as the step");
            Assert.AreEqual("+2 ms = 474 ms", node.CpuText);
            var untimed = PlanParser.Parse(Samples.WithoutQueryTimeStats(Samples.Actual)).Statements[0];
            Assert.IsNotNull(untimed.Root.ElapsedCumulativeMs);
            Assert.AreEqual(DiagramText.Ms(untimed.Root.ElapsedCumulativeMs), DiagramLayout.Layout(untimed, new FixedMeasurer()).StatementNode.DurationText, "without QueryTimeStats the statement total is the root's figure, nothing on top");
            Assert.IsNull(DiagramLayout.Layout(Samples.Plan(Samples.Estimated).Statements[0], new FixedMeasurer()).StatementNode.DurationText, "an estimated plan has no statement time");
            // Operator's own time carries its share of the statement's, like the cost; without inputs it has none (its
            // Actual Elapsed Time is its own)
            var elapsed = timed.Operators.Select(o => Samples.TipValue(DiagramData.Tooltip(o), "Operator Elapsed Time")).Where(v => v != null).ToList();
            var cpu = timed.Operators.Select(o => Samples.TipValue(DiagramData.Tooltip(o), "Operator CPU Time")).Where(v => v != null).ToList();
            Assert.IsTrue(elapsed.Count > 0 && elapsed.All(v => Regex.IsMatch(v, @"^([\d:. ]+\.\d{3}|\d{1,3})$")), string.Join(" | ", elapsed));
            Assert.IsTrue(cpu.Count > 0 && cpu.All(v => Regex.IsMatch(v, @"^([\d:. ]+\.\d{3}|\d{1,3})$")), string.Join(" | ", cpu));
            // Shares beside them: a column and a bar of their own
            Assert.IsTrue(timed.Operators.Where(o => o.Children.Count > 0 && o.ElapsedStepMs.HasValue).All(o =>
            {
                var t = DiagramData.Tooltip(o);
                var at = t.Props.FindIndex(p => p.Key == "Operator Elapsed Time");
                return at < 0 || t.Props.Shares.TryGetValue(at, out var share) && share.Value == ShareKind.Duration;
            }), "the operator's own time with its share");
            Assert.IsTrue(timed.Operators.Where(o => o.Children.Count == 0).All(o => Samples.TipValue(DiagramData.Tooltip(o), "Operator Elapsed Time") == null), "none without inputs");
            var shares = timed.Operators.Sum(o => DiagramLayout.Share(o, DiagramCostMode.Duration) ?? 0);
            Assert.IsTrue(shares > 99 && shares < 101, "the operators' own times add up to 100 % of their sum: " + shares);
            var grants = Samples.Plan(Samples.Example02).Statements.First(s => s.MemoryGrant?.MemoryGrantFeedbackAdjusted != null);
            Assert.AreEqual("No: First Execution", Samples.TipValue(DiagramData.Tooltip(grants), "Memory Grant Feedback Adjusted"), "the tooltip shows the feedback state as the server reports it");
        }

        #endregion

        #region Tooltip texts

        [TestMethod]
        public void StatementTooltip_SetOptionsTraceFlagsStatisticsAndTheCutText()
        {
            // Set options and trace flags as key/value tables
            var tip = DiagramData.Tooltip(Samples.Plan(Samples.Example01).Statements[0]);
            var options = tip.Sections.Single(s => s.Title == "Set Options").Pairs.Select(p => p.Key + "=" + p.Value).ToList();
            CollectionAssert.AreEqual(new[] { "ANSI_NULLS=True", "ANSI_PADDING=True" }, options.Take(2).ToList(), "set options in document order, as the panel writes them");
            Assert.IsTrue(options.Contains("NUMERIC_ROUNDABORT=False"), string.Join(", ", options));
            CollectionAssert.AreEqual(new[] { "Global/Compile/Run=3226" }, tip.Sections.Single(s => s.Title == "Trace Flags").Pairs.Select(p => p.Key + "=" + p.Value).ToList(), "a row per flag, as the panel's");
            Assert.IsNull(Samples.TipValue(tip, "Statistics Used"), "the Stats tab lists them; not the tooltip");
            // Warnings after the memory grant and the waits, before the options
            Assert.AreEqual(tip.Sections.TakeWhile(s => s.Title != "Set Options").Count(), tip.WarningsAt);
            Assert.IsTrue(tip.Sections.Take(tip.WarningsAt).Any(s => s.Title == "Wait Stats"));
            var keyTip = DiagramData.Tooltip(Samples.Plan(Samples.Actual).Statements[0]);
            Assert.IsTrue(keyTip.Sections.Any(s => s.Title == "Set Options") && !keyTip.Sections.Any(s => s.Title == "Trace Flags"),
                "no empty sections for a plan without trace flags");
            // Query cut at 8,000 characters (statement texts run to hundreds of KB; the panel has it whole)
            var longText = new string('x', 8000) + "TAIL";
            var longTip = DiagramData.Tooltip(PlanParser.Parse(Samples.Text(Samples.Actual).PatchRegex("StatementText=\"[^\"]*\"", "StatementText=\"" + longText + "\"")).Statements[0]);
            CollectionAssert.AreEqual(new[] { new string('x', 8000) + "…" }, Samples.TipLines(longTip, "Statement").ToList(), "the tooltip keeps the first 8,000 characters and an ellipsis");
        }

        [TestMethod]
        public void SortAndTopNodes_ShowTheirOperationAndKeys()
        {
            // Logical operation on the first line, the sort columns (alias.column, DESC) or the TOP on the second
            var example = Samples.Plan(Samples.Example02);
            PlanOperator Node(int statementId, int nodeId) => example.Statements.Single(s => s.StatementId == statementId).Operators.Single(o => o.NodeId == nodeId);
            var topN = Node(8, 0);
            Assert.AreEqual(1000, topN.TopRows);
            Assert.AreEqual("TopN Sort", OperatorCatalog.Label(topN));
            Assert.AreEqual("s.total_cpu_time_ms DESC", OperatorCatalog.Label2(topN));
            Assert.AreEqual("1,000", Samples.TipValue(DiagramData.Tooltip(topN), "Top Rows"), "the N of the TopN Sort is in the tooltip");
            Assert.AreEqual("Distinct Sort", OperatorCatalog.Label(Node(6, 18)));
            Assert.AreEqual("Union1021", OperatorCatalog.Label2(Node(6, 18)));
            Assert.AreEqual("Sort", OperatorCatalog.Label(Node(6, 11)));
            Assert.AreEqual("P.query_id, …", OperatorCatalog.Label2(Node(6, 11)), "the first key, the rest as …");
            Assert.AreEqual("q.query_id, …", OperatorCatalog.Label2(Node(8, 4)));
            Assert.AreEqual("Top", OperatorCatalog.Label(Node(3, 2)));
            Assert.AreEqual("1", OperatorCatalog.Label2(Node(3, 2)), "the row count alone, without TOP and parentheses");
            // Object operator without inputs has the alias beside its icon, so not in its second line; with inputs it keeps it
            var aliased = Samples.Plan(Samples.Example01).AllOperators.First(o => o.Object?.Alias != null && o.Children.Count == 0);
            Assert.IsFalse(OperatorCatalog.Label2(aliased).Contains(" AS "), OperatorCatalog.Label2(aliased));
            Assert.IsNotNull(DiagramLayout.Layout(aliased.Statement, new FixedMeasurer()).Nodes.Single(n => n.Operator == aliased).Alias, "the node draws the alias beside its icon");
            Assert.IsNull(Node(3, 2).TopRows);
            // Long first key is cut to the node, the "…" for the other keys kept
            var wide = PlanParser.Parse(Samples.Text(Samples.Example02).PatchRegex("<OrderByColumn Ascending=\"false\">\\s*<ColumnReference Table=\"#tblStats\" Alias=\"\\[s\\]\" Column=\"total_cpu_time_ms\" />\\s*</OrderByColumn>",
                m => "<OrderByColumn Ascending=\"true\"><ColumnReference Table=\"[#tblStats]\" Alias=\"[s]\" Column=\"a_rather_long_column_name_that_goes_on_and_on\" /></OrderByColumn>" + m.Value));
            var wideSort = wide.Statements.Single(s => s.StatementId == 8).Operators.Single(o => o.NodeId == 0);
            Assert.AreEqual(2, wideSort.OrderBy.Count, "the patch added a column");
            var wideLabel = OperatorCatalog.Label2(wideSort);
            Assert.IsTrue(wideLabel.StartsWith("s.a_rather_long") && wideLabel.EndsWith("…, …") && wideLabel.Length <= 38, wideLabel);
            foreach (var op in Samples.PlanFiles.Select(Samples.Plan).SelectMany(p => p.AllOperators))
                Assert.IsTrue((OperatorCatalog.Label2(op) ?? "").Length <= 40, OperatorCatalog.Label2(op));
            // "]" in a bracketed name is written "]]": the sort key regex must take it, the label shows the plain name
            var escaped = PlanParser.Parse(Samples.Text(Samples.Example02).PatchRegex("<OrderByColumn Ascending=\"false\">\\s*<ColumnReference Table=\"#tblStats\" Alias=\"\\[s\\]\" Column=\"total_cpu_time_ms\" />",
                "<OrderByColumn Ascending=\"false\"><ColumnReference Table=\"#tblStats\" Alias=\"[s]\" Column=\"a]]b\" />"));
            var escapedSort = escaped.Statements.Single(s => s.StatementId == 8).Operators.Single(o => o.NodeId == 0);
            Assert.AreEqual("[#tblStats].[a]]b] as [s] Descending", escapedSort.OrderBy[0], "the parser brackets the name as is");
            Assert.AreEqual("s.a]b DESC", OperatorCatalog.Label2(escapedSort));
        }

        #endregion

        #region Modes and compact plan

        [TestMethod]
        public void ArrowModes()
        {
            Assert.AreEqual(DiagramArrowMode.ActualRows, DiagramArrowMode.Normalize("bogus"), "an unknown mode falls back to the actual rows");
            var m = new FixedMeasurer();
            var st = Samples.PlanFiles.Select(Samples.Plan).SelectMany(p => p.Statements).First(s => s.Plan.IsActual && s.Operators.Count > 3);
            ExecutionPlan.Core.Diagram.DiagramArrow Of(StatementLayout l, PlanOperator o) => l.Arrows.Single(a => a.Child.Operator == o && !a.Child.IsStub);

            var actual = DiagramLayout.Layout(st, m);
            var estimated = DiagramLayout.Layout(st, m, null, DiagramArrowMode.EstimatedRows);
            foreach (var o in st.Operators)
            {
                Assert.AreEqual(o.ActualRows ?? o.EstimateRowsTotal, Of(actual, o).Weight, "the default: the rows that went through, node " + o.NodeId);
                Assert.AreEqual(DiagramText.Rows(o.EstimateRowsTotal), Of(estimated, o).RowsText, "the estimate above the arrow");
                Assert.AreEqual(o.EstimatedDataSize > 0 ? Figures.Bytes(o.EstimatedDataSize.Value) : null, Of(estimated, o).DataSizeText, "the estimate's size below it");
                Assert.AreEqual(o.EstimateRowsTotal, Of(estimated, o).Weight, "the estimate's thickness");
            }

            var est = Samples.Plan(Samples.Estimated).Statements[0];
            var plain = DiagramLayout.Layout(est, m);
            var asked = DiagramLayout.Layout(est, m, null, DiagramArrowMode.EstimatedRows);
            CollectionAssert.AreEqual(plain.Arrows.Select(a => a.RowsText + "|" + a.DataSizeText + "|" + a.StrokeWidth).ToList(), asked.Arrows.Select(a => a.RowsText + "|" + a.DataSizeText + "|" + a.StrokeWidth).ToList(), "an estimated plan: the same arrows in every mode");
        }

        // What "Compact plan" folds, whole: subtrees whose operators together have under 1 % of the time, CPU and reads
        // (an estimated plan: of the cost), and what never ran
        [TestMethod]
        public void CriticalSkeleton_FoldsTheSubtreesUnderOnePercentTogether()
        {
            int costOnly = 0, together = 0;
            foreach (var plan in Samples.PlanFiles.Select(Samples.Plan))
            {
                var parts = DiagramLayout.HeatWeights(plan.Statements);
                foreach (var st in plan.Statements)
                {
                    var measured = plan.IsActual && (st.OperatorElapsedTotal ?? st.OperatorCpuTotal ?? (double?)st.OperatorReadsTotal) != null;
                    var shares = DiagramLayout.HeatShares(st);
                    // Each operator's subtree, inputs before their parent: its shares summed and the largest share of one operator
                    var order = st.Operators.Where(o => o.Parent == null).ToList();
                    for (var i = 0; i < order.Count; i++) order.AddRange(order[i].Children);
                    var subtree = new Dictionary<PlanOperator, (double[] Sum, double Largest)>();
                    foreach (var o in Enumerable.Reverse(order))
                    {
                        var own = Enumerable.Range(0, 4).Select(k => o.ActualExecutions != 0 && measured == k < 3 ? shares[o.NodeId][k] * parts[st][k] : 0).ToArray();
                        subtree[o] = (own.Select((v, k) => v + o.Children.Sum(c => subtree[c].Sum[k])).ToArray(), o.Children.Select(c => subtree[c].Largest).Append(own.Max()).Max());
                    }
                    var layout = DiagramLayout.Layout(st, new FixedMeasurer(), DiagramLayout.CriticalSkeleton(st, parts[st]));
                    foreach (var n in layout.Nodes.Where(n => n.Operator != null && n.HasToggle))
                    {
                        var at = "statement " + st.Index + ", operator " + n.Operator.NodeId;
                        var sum = subtree[n.Operator].Sum.Max();
                        if (n.IsStub) Assert.IsTrue(sum < 1 + 1e-9, at + ": folded with " + sum + " %");
                        else Assert.IsTrue(sum > 1 - 1e-9, at + ": open with " + sum + " %");
                        if (!n.IsStub && subtree[n.Operator].Largest < 1) together++;
                        if (n.IsStub && measured && n.Inside.Any(o => shares[o.NodeId][3] * parts[st][3] >= 2)) costOnly++;
                    }
                }
            }
            Assert.IsTrue(together > 0, "open by what its operators have together");
            Assert.IsTrue(costOnly > 0, "an actual plan's estimated cost keeps nothing open");
        }

        [TestMethod]
        public void CompactPlan_HidesComputeScalarsOnTheArrows()
        {
            var m = new FixedMeasurer();
            var st = Samples.PlanFiles.Select(Samples.Plan).SelectMany(p => p.Statements).First(s => DiagramLayout.CompactHidden(s).Count > 0);
            var hidden = DiagramLayout.CompactHidden(st);
            Assert.IsTrue(hidden.All(id => st.Operator(id).Children.Count == 1 && new[] { "Compute Scalar", "UDX", "Segment", "Sequence Project" }.Contains(st.Operator(id).PhysicalOp)));
            // Actual plan keeps those that never ran (folded) and those with time, CPU or logical reads of their own
            foreach (var s in Samples.PlanFiles.Select(Samples.Plan).Where(p => p.IsActual).SelectMany(p => p.Statements))
                Assert.IsTrue(DiagramLayout.CompactHidden(s).Select(s.Operator).All(o => o.ActualExecutions != 0 && !(o.ElapsedStepMs > 0) && !(o.CpuStepMs > 0) && !(o.ActualLogicalReads > 0) && !(o.ActualLobLogicalReads > 0)), "statement " + s.Index);
            var full = DiagramLayout.Layout(st, m);
            var compact = DiagramLayout.Layout(st, m, hidden: hidden);
            Assert.AreEqual(full.Nodes.Count - hidden.Count, compact.Nodes.Count, "the hidden ones are off the diagram");
            Assert.IsTrue(hidden.All(id => compact.NodeOf(id) == null));
            Assert.AreEqual(full.Arrows.Count - hidden.Count, compact.Arrows.Count);
            var passing = compact.Arrows.Where(a => a.Hidden != null).ToList();
            CollectionAssert.AreEquivalent(hidden.ToList(), passing.SelectMany(a => a.Hidden).Select(n => n.Operator.NodeId).ToList(), "every hidden one on an arrow");
            foreach (var a in passing)
            {
                // Arrow goes from the input to the parent of the top hidden one
                Assert.AreSame(a.Hidden[0].Operator.Parent, a.Parent.Operator, "past the hidden ones");
                Assert.AreSame(a.Hidden[a.Hidden.Count - 1].Operator.Children[0], a.Child.Operator);
                // A "+" for each: side by side on the run, or one above the other up the descent where the run is short
                var last = a.HiddenGlyph(a.Hidden.Count - 1);
                if (a.HiddenStep.Y == 0)
                {
                    Assert.IsTrue(a.HiddenAt.Value.X >= a.ShaftStart && last.X + DiagramLayout.ToggleSize <= a.EndX, "on the run");
                    Assert.AreEqual(a.EndY - DiagramLayout.ToggleSize / 2, a.HiddenAt.Value.Y, "centred on the line");
                }
                else Assert.IsTrue(a.Lower && a.HiddenAt.Value.Y > a.TipY && last.Y + DiagramLayout.ToggleSize < a.EndY, "up the descent");
            }
            Assert.IsTrue(compact.Arrows.Where(a => a.Hidden == null).All(a => a.HiddenAt == null));
        }

        // "+" glyphs stand right after the head or the bend, past the fork of a parent with other inputs, and cover no
        // label of the arrow, node or collapse glyph
        [TestMethod]
        public void CompactPlan_GlyphsStandByTheHead_ClearOfTheLabels()
        {
            var m = new FixedMeasurer();
            const double size = DiagramLayout.ToggleSize;
            var several = 0;
            foreach (var st in Samples.PlanFiles.Select(Samples.Plan).SelectMany(p => p.Statements))
            {
                var hidden = DiagramLayout.CompactHidden(st);
                if (hidden.Count == 0) continue;
                foreach (var folds in new[] { new HashSet<int>(), DiagramLayout.CriticalSkeleton(st, new[] { 1.0, 1, 1, 1 }) })
                {
                    var l = DiagramLayout.Layout(st, m, folds, hidden: hidden);
                    var toggles = l.Arrows.Where(a => a.Toggle != null).Select(a => a.Toggle.Value).ToList();
                    foreach (var a in l.Arrows.Where(x => x.Hidden != null))
                    {
                        var at = "statement " + st.Index + ", arrow of " + a.Child.Operator.NodeId;
                        if (a.Hidden.Count > 1) several++;
                        if (a.HiddenStep.Y == 0)
                        {
                            var fork = !a.Lower && l.Arrows.Count(x => x.Parent == a.Parent) > 1;
                            var from = a.Lower ? a.BendEnd : fork ? a.ShaftStart + DiagramLayout.ArrowStub + DiagramLayout.HiddenJunction - DiagramLayout.LineAir : a.ShaftStart;
                            Assert.AreEqual(from + DiagramLayout.LineAir, a.HiddenAt.Value.X, 0.01, at + ": by the head");
                            var labels = new[] { a.RowsText, a.ReadText, a.DataSizeText }.Max(t => string.IsNullOrEmpty(t) ? 0 : m.Width(t, DiagramFont.Small));
                            Assert.IsTrue(a.HiddenGlyph(a.Hidden.Count - 1).X + size <= a.LabelRight - labels, at + ": clear of the labels");
                        }
                        for (var k = 0; k < a.Hidden.Count; k++)
                        {
                            var g = a.HiddenGlyph(k);
                            Assert.IsFalse(l.Nodes.Any(n => n != a.Parent && n.Covers(g.X, g.Y, g.X + size, g.Y + size)), at + ": on a node");
                            Assert.IsFalse(toggles.Any(t => Math.Abs(t.X - g.X) < size && Math.Abs(t.Y - g.Y) < size), at + ": on a collapse glyph");
                        }
                    }
                }
            }
            Assert.IsTrue(several > 0, "an arrow past several");
        }

        [TestMethod]
        public void ResidualIo_ArrowShowsTheRowsRead()
        {
            var m = new FixedMeasurer();
            bool Residual(ExecutionPlan.Core.Diagram.DiagramArrow a) => a.Child.Operator.Warnings.Any(w => w.Type == "ResidualIO");
            // Estimated plan, and the estimated rows of an actual one: the row count alone, as without the warning
            foreach (var st in new[] { Samples.Plan(Samples.Estimated).Statements.First(s => s.AllWarnings.Any(w => w.Type == "ResidualIO")), Samples.Plan(Samples.Example05).Statements[0] })
                Assert.IsTrue(DiagramLayout.Layout(st, m).Arrows.All(a => a.ReadText == null && a.RowsLabelBaseline == a.ReadLabelBaseline), "an estimated plan");
            var actual = Samples.Plan(Samples.Example02).Statements.Where(s => s.Root != null).ToList();
            Assert.IsTrue(actual.SelectMany(s => DiagramLayout.Layout(s, m, null, DiagramArrowMode.EstimatedRows).Arrows).All(a => a.ReadText == null), "the estimated rows of an actual plan");

            var flagged = 0;
            foreach (var layout in actual.Select(s => DiagramLayout.Layout(s, m)))
                foreach (var a in layout.Arrows)
                {
                    var op = a.Child.Operator;
                    if (!Residual(a) || !op.ActualRowsRead.HasValue)
                    {
                        Assert.IsTrue(a.ReadText == null && a.RowsLabelBaseline == a.ReadLabelBaseline, "no warning, no line: node " + op.NodeId);
                        continue;
                    }
                    flagged++;
                    Assert.AreEqual(DiagramText.Rows(op.ActualRows.Value), a.RowsText, "node " + op.NodeId);
                    Assert.AreEqual(DiagramText.Rows(op.ActualRowsRead.Value), a.ReadText, "node " + op.NodeId);
                    Assert.AreEqual(a.ReadLabelBaseline - DiagramLayout.LabelLine, a.RowsLabelBaseline, "the rows out over the rows read");
                    Assert.IsTrue(a.LabelRight - m.Width(a.ReadText, DiagramFont.Small) > Math.Max(a.ShaftStart, a.BendEnd), "node " + op.NodeId + ": the label clears the head and the bend");
                }
            Assert.IsTrue(flagged > 0, "Example_02 has residual I/O");
        }

        [TestMethod]
        public void CostModes()
        {
            Assert.AreEqual("I/O (logical reads)", DiagramCostMode.Label(DiagramCostMode.Io));
            Assert.AreEqual(DiagramCostMode.Cost, DiagramCostMode.Normalize("bogus"), "an unknown mode falls back to cost");
            Assert.AreEqual(4, DiagramCostMode.All.Length);
        }

        #endregion

        #region Texts, icons and layout

        [TestMethod]
        public void StatementLine_CollapsesWhitespaceAndCuts()
        {
            Assert.IsNull(DiagramData.StatementLine("  \r\n ", 200));
            Assert.AreEqual("SELECT a , b FROM t", DiagramData.StatementLine("SELECT a\r\n    , b\n  FROM t", 200));
            var cut = DiagramData.StatementLine(new string('x', 500), 200);
            Assert.AreEqual(201, cut.Length);
            Assert.IsTrue(cut.EndsWith("…"));
            // Single-pass line equals the regex definition (collapse \s+, trim, cut) on every sample statement and on the edges
            string Reference(string text, int max)
            {
                if (string.IsNullOrWhiteSpace(text)) return null;
                var t = Regex.Replace(text, @"\s+", " ").Trim();
                return t.Length > max ? t.Substring(0, max) + "…" : t;
            }
            foreach (var text in Samples.PlanFiles.Select(Samples.Plan).SelectMany(p => p.Statements).Select(s => s.StatementText)
                     .Concat(new[] { "a  b", " a b ", "ab cd", "ab  cd  ", "abc", "  x", "a\tb\r\nc", " a b " }))
                foreach (var max in new[] { 0, 1, 2, 3, 4, 5, 200 })
                    Assert.AreEqual(Reference(text, max), DiagramData.StatementLine(text, max), "max " + max + ": " + text);
        }

        [TestMethod]
        public void Icons_EveryOperatorOfTheSamplesHasItsPicture()
        {
            var icons = Samples.PlanFiles.SelectMany(n => Samples.Plan(n).AllOperators).Select(OperatorCatalog.IconKey).Distinct().ToList();
            Assert.IsTrue(icons.Count > 10, "the samples exercise many operators");
            foreach (var icon in icons.Concat(new[] { "KeyLookup", "RIDLookup", "Statement", "Catchall" }))
                Assert.IsNotNull(DiagramIcons.PictureOf(icon), "a picture for " + icon);
            Assert.AreEqual("BookmarkLookup", DiagramIcons.PictureOf("KeyLookup"), "a key lookup has the lookup's picture");
            Assert.AreEqual("RidLookup", DiagramIcons.PictureOf("RIDLookup"), true, "a RID lookup too (RidLookup.png, the case aside)");
            // Operators whose picture has another name
            Assert.AreEqual("Predict", DiagramIcons.PictureOf("TFP"));
            Assert.AreEqual("Database", DiagramIcons.PictureOf("Statement"), "a statement's node: the cylinder without the SQL");
            Assert.AreEqual("ConstTableGet", DiagramIcons.PictureOf("ConstantTableGet"), "Constant Table Get");
            Assert.AreEqual("SingleSourceRoundRobin", DiagramIcons.PictureOf("SingleSourceRoundRobinMove"), "Single Source Round Robin Move");
            Assert.AreEqual("Apply", DiagramIcons.PictureOf("GbApply"));
            Assert.AreEqual("GroupByAggregate", DiagramIcons.PictureOf("GbAgg"));
            Assert.AreEqual("Intrinsic", DiagramIcons.PictureOf("LocalCube"));
            Assert.IsNull(DiagramIcons.PictureOf("NoSuchOperator"), "an unknown key has no picture of its own");
            CollectionAssert.AreEqual(DiagramIcons.IconImage("IteratorCatchAll"), DiagramIcons.IconImage("NoSuchOperator"), "and is drawn as the generic iterator");
            foreach (DiagramIcons.Overlay overlay in System.Enum.GetValues(typeof(DiagramIcons.Overlay)))
                Assert.IsTrue(DiagramIcons.OverlayImage(overlay).Length > 100, overlay + " badge");
        }

        // Malformed plan that repeats a NodeId still lays out: every operator has its arrow, a lookup by id finds the first
        [TestMethod]
        public void Layout_RepeatedNodeId_KeepsEveryArrow()
        {
            const string scan = "<RelOp NodeId=\"1\" PhysicalOp=\"Constant Scan\" LogicalOp=\"Constant Scan\" EstimateRows=\"1\" EstimatedTotalSubtreeCost=\"0.01\"><ConstantScan/></RelOp>";
            var xml = "<ShowPlanXML xmlns=\"http://schemas.microsoft.com/sqlserver/2004/07/showplan\" Version=\"1.5\" Build=\"16.0.1000.6\"><BatchSequence><Batch><Statements>"
                + "<StmtSimple StatementText=\"x\" StatementId=\"1\" StatementType=\"SELECT\"><QueryPlan>"
                + "<RelOp NodeId=\"0\" PhysicalOp=\"Nested Loops\" LogicalOp=\"Inner Join\" EstimateRows=\"1\" EstimatedTotalSubtreeCost=\"0.1\"><NestedLoops>" + scan + scan + "</NestedLoops></RelOp>"
                + "</QueryPlan></StmtSimple></Statements></Batch></BatchSequence></ShowPlanXML>";
            var layout = DiagramLayout.Layout(PlanParser.Parse(xml).Statements[0], new FixedMeasurer());
            Assert.AreEqual(3, layout.Arrows.Count, "the join to the statement, both scans to the join");
            Assert.AreSame(layout.Nodes.First(n => n.Operator?.NodeId == 1 && !n.IsStub), layout.NodeOf(1));
        }

        #endregion
    }
}
