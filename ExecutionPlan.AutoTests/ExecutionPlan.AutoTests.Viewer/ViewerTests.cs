using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using System.Xml.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ExecutionPlan.Core;
using ExecutionPlan.Core.Diagram;
using ExecutionPlan.Core.Text;
using ExecutionPlan.Viewer;
using static ExecutionPlan.Tests.FormProbe;

namespace ExecutionPlan.Tests
{
    // WinForms side without the main window: the status bar's figures, the DevExpress grids, the XML tree, the Overview page, the settings store, the error dialog
    [TestClass]
    public class ViewerTests
    {
        #region Status bar, XML panel and merging

        [TestMethod]
        public void StatusBar_Figures_OneLabelEach_TheMissingOnesNull()
        {
            // Actual plan: the cost, the kind, the times summed over the statements, the reads, then the counts, in that order
            var example = Samples.Plan(Samples.Example02);
            var f = DiagramData.StatusFigures(example);
            Assert.AreEqual(11, f.Length, "cost, kind, compile, duration, CPU, UDF, waits, reads, statements, missing indexes, warnings");
            Assert.AreEqual(Figures.Cost(example.Totals.Cost), f[0]);
            Assert.AreEqual("ACTUAL", f[1]);
            Assert.AreEqual(Figures.Duration(example.Statements.Sum(s => s.DurationMs ?? 0)), f[3], "a time as everywhere: seconds with milliseconds");
            Assert.AreEqual(Figures.Duration(example.Statements.Sum(s => s.CpuMs ?? 0)), f[4]);
            Assert.IsNull(f[5], "no scalar UDF ran: no UDF label");
            Assert.IsTrue(System.Text.RegularExpressions.Regex.IsMatch(f[2], @"(\.\d{3}|^\d{1,3})$") && System.Text.RegularExpressions.Regex.IsMatch(f[6], @"(\.\d{3}|^\d{1,3})$") && f[7] != null, string.Join(" | ", f));
            Assert.AreEqual(example.Statements.Count.ToString(), f[8]);
            Assert.IsNull(f[9], "no missing index: no label");
            Assert.AreEqual(example.Totals.WarningCount.ToString(), f[10]);
            // UdfElapsedTime of QueryTimeStats (SQL Server 2017+), summed over the statements
            var timed = Samples.Plan(Samples.Actual);
            var udf = DiagramData.StatusFigures(timed);
            Assert.AreEqual(Figures.Duration(timed.Totals.UdfElapsedMs), udf[5]);
            Assert.IsTrue(timed.Totals.UdfElapsedMs > 0, "a scalar UDF ran");
            // What the cost, the duration, the CPU, the waits and the reads are made of: the tooltips over them
            CollectionAssert.AreEqual(new[] { "Cost by operator", null, null, "Duration by operator", "CPU by operator", null, "Wait Stats", "Reads by table", null, null, null },
                Enumerable.Range(0, udf.Length).Select(i => DiagramData.StatusFigureTip(timed, i)?.Sections[0].Title).ToList());
            // Estimated plan: no runtime figure
            var estimated = DiagramData.StatusFigures(Samples.Plan(Samples.Estimated));
            Assert.AreEqual("ESTIMATED", estimated[1]);
            Assert.IsTrue(estimated[3] == null && estimated[4] == null && estimated[6] == null && estimated[7] == null, string.Join(" | ", estimated));
        }

        // Statement with a Dispatcher and no QueryPlan ("MULTIPLE PLAN") is one of the plan's: it and those after it
        // are found, also with a function's plan inside it, which comes before it
        [TestMethod]
        public void XmlPanel_FindsEveryStatement_WithOneWithoutAPlan()
        {
            string Plan(int id) => "<QueryPlan><RelOp NodeId=\"0\" PhysicalOp=\"Constant Scan\" LogicalOp=\"Constant Scan\" EstimateRows=\"" + id + "\"/></QueryPlan>";
            string Statement(int id, string inside) => "<StmtSimple StatementText=\"SELECT " + id + "\" StatementId=\"" + id + "\">" + inside + "</StmtSimple>";
            const string dispatcher = "<Dispatcher><ParameterSensitivePredicate LowBoundary=\"100\" HighBoundary=\"1000\"/></Dispatcher>";
            var xml = "<ShowPlanXML xmlns=\"http://schemas.microsoft.com/sqlserver/2004/07/showplan\"><BatchSequence><Batch><Statements>"
                + Statement(1, Plan(1)) + Statement(2, dispatcher) + Statement(3, dispatcher + Plan(3))
                + Statement(4, dispatcher + "<UDF ProcName=\"f\"><Statements>" + Statement(5, Plan(5)) + "</Statements></UDF>") + Statement(6, Plan(6))
                + "</Statements></Batch></BatchSequence></ShowPlanXML>";
            var statements = PlanParser.Parse(xml).Statements;
            Assert.AreEqual(6, statements.Count);
            Samples.OnStaThread(() =>
            {
                using (var panel = new XmlTreePanel())
                {
                    panel.LoadXml(XmlTree.Load(new StringReader(xml)));
                    foreach (var st in statements)
                    {
                        Assert.IsTrue(panel.SelectPlanNode(st.Index, null), st.StatementText);
                        Assert.AreEqual(st.StatementText, panel.SelectedElement.Value.Attribute("StatementText"));
                        if (st.Root == null) continue;
                        Assert.IsTrue(panel.SelectPlanNode(st.Index, 0), st.StatementText);
                        Assert.AreEqual(st.StatementId.ToString(), panel.SelectedElement.Value.Attribute("EstimateRows"));
                    }
                }
            });
        }

        // Plans of a script in one document, no longer than they were: indented, a deep one was 28 times as long
        [TestMethod]
        public void Merge_DeepPlan_KeepsEveryPlan_NoLongerThanTheyWere()
        {
            var names = new[] { Samples.ExampleDeep, Samples.Example01 };
            var docs = names.Select(Samples.Text).ToList();
            var merged = ShowplanXml.Merge(docs);
            Assert.IsTrue(merged.Length <= docs.Sum(d => d.Length), merged.Length + " chars");
            var statements = PlanParser.Parse(merged).Statements;
            var expected = names.SelectMany(n => Samples.Plan(n).Statements).ToList();
            CollectionAssert.AreEqual(expected.Select(s => s.StatementText).ToList(), statements.Select(s => s.StatementText).ToList());
            CollectionAssert.AreEqual(expected.Select(s => s.Operators.Count).ToList(), statements.Select(s => s.Operators.Count).ToList());
            CollectionAssert.AreEqual(Enumerable.Range(1, expected.Count).ToList(), statements.Select(s => s.StatementId).ToList(), "renumbered");
        }

        #endregion

        #region Statement and operator grids

        // Every sample plan on one STA thread: the grids are made without a window
        private static void ForEachSample(System.Action<string, PlanDocument> body) =>
            Samples.OnStaThread(() => { foreach (var name in Samples.PlanFiles) body(name, Samples.Plan(name)); });

        [TestMethod]
        public void OperatorGrid_ServesEveryCell_AndSelects()
        {
            ForEachSample((name, plan) =>
            {
                using (var ops = new OperatorGrid())
                {
                    var biggest = plan.Statements.OrderByDescending(s => s.Operators.Count).First();
                    ops.LoadStatement(biggest);
                    Assert.AreEqual(biggest.Operators.Count, ops.RowCount, name + ": one row per operator");
                    for (var r = 0; r < ops.RowCount; r++)
                        for (var c = 0; c < ops.ColumnCount; c++) { var v = ops.CellText(r, c); }
                    Assert.IsTrue(ops.SelectOperator(biggest, biggest.Root.NodeId), name + ": the root is selectable");
                    Assert.AreSame(biggest.Root, ops.CurrentItem);
                }
            });
        }

        // List of one row (an execution stats tab with one cached procedure): DevExpress makes the row current by itself
        // and nothing is told; a click on it chooses it (its plan is read), once, and again after the list is read again
        [TestMethod]
        public void AClickOnTheRowTheGridMadeCurrent_ChoosesIt()
        {
            Samples.OnStaThread(() =>
            {
                using (var grid = new ExecutionStatsGrid())
                {
                    var chosen = new List<ExecutionStats>();
                    grid.ItemSelected += chosen.Add;
                    var only = new ExecutionStats { Name = "dbo.usp_Only", Database = "db" };
                    var raiseRowClick = typeof(DevExpress.XtraGrid.Views.Grid.GridView).GetMethod("RaiseRowClick", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    void Click() => raiseRowClick.Invoke(grid.View, new object[] { new DevExpress.XtraGrid.Views.Grid.RowClickEventArgs(new DevExpress.Utils.DXMouseEventArgs(MouseButtons.Left, 1, 5, 5, 0), 0) });
                    grid.LoadStats(StatsKind.Procedures, new[] { only });
                    Assert.AreEqual(0, grid.View.FocusedRowHandle, "the grid made the row current by itself");
                    Assert.AreEqual(0, chosen.Count, "and nothing was chosen");
                    Click();
                    CollectionAssert.AreEqual(new[] { only }, chosen, "a click chooses it");
                    Click();
                    Assert.AreEqual(1, chosen.Count, "chosen already: told once");
                    grid.LoadStats(StatsKind.Procedures, new[] { only });
                    Click();
                    Assert.AreEqual(2, chosen.Count, "the list read again: a click chooses it again");
                }
            });
        }

        // Detail grids filter (a list of the values for a text, Excel's filter for a number) and sort, hide no column
        // and group nothing; the filter shows in the panel's header. A row chosen elsewhere (the diagram) leaves a
        // filter that shows it and clears one that hides it
        [TestMethod]
        public void DetailGrids_FilterAndSort_AndOnlyAHiddenSelectionClearsTheFilter()
        {
            Samples.OnStaThread(() =>
            {
                foreach (var grid in new RowGridControl[] { new OperatorGrid(), new TableIoGrid(), new MemoryGrantsGrid(), new WarningsGrid(), new IndexesGrid(), new StatsGrid(), new WaitsGrid(), new ParametersGrid(), new OverviewGrid() })
                    using (grid)
                    {
                        var v = grid.View;
                        var name = grid.GetType().Name;
                        Assert.IsTrue(v.OptionsCustomization.AllowFilter && v.OptionsCustomization.AllowSort && v.OptionsMenu.EnableColumnMenu, name + ": filters, sorting, the column menu");
                        Assert.IsFalse(v.OptionsCustomization.AllowQuickHideColumns || v.OptionsCustomization.AllowGroup, name + ": no column hidden, no grouping");
                        // Overview has no panel: its filter shows under the rows
                        Assert.AreEqual(grid is OverviewGrid ? DevExpress.XtraGrid.Views.Base.ShowFilterPanelMode.Default : DevExpress.XtraGrid.Views.Base.ShowFilterPanelMode.Never,
                            v.OptionsView.ShowFilterPanelMode, name + ": the filter in the panel's header, the Overview's under its rows");
                        foreach (DevExpress.XtraGrid.Columns.GridColumn c in v.Columns)
                            if (c.UnboundDataType == typeof(string))
                                Assert.AreNotEqual(DevExpress.XtraGrid.Columns.FilterPopupMode.Default, c.OptionsFilter.FilterPopupMode, name + "." + c.Name + ": a list, or Excel's for a long text");
                    }

                var plan = Samples.Plan(Samples.Example02);
                var st = plan.Statements.OrderByDescending(s => s.Operators.Count).First();
                PlanOperator a = st.Operators[0], b = st.Operators[1];
                using (var ops = new OperatorGrid())
                {
                    ops.LoadStatement(st);
                    ops.View.ActiveFilterString = "[Node] <> " + a.NodeId;
                    Assert.AreEqual(st.Operators.Count - 1, ops.RowCount, "filtered");
                    Assert.IsTrue(ops.SelectOperator(st, b.NodeId));
                    Assert.IsFalse(ops.View.ActiveFilter.IsEmpty, "a row the filter shows: the filter stays");
                    ops.LoadStatement(plan.Statements.First(s => s != st && s.Operators.Count > 0));
                    ops.LoadStatement(st);
                    Assert.IsFalse(ops.View.ActiveFilter.IsEmpty, "another statement: the filter stays");
                    Assert.IsTrue(ops.SelectOperator(st, a.NodeId));
                    Assert.IsTrue(ops.View.ActiveFilter.IsEmpty, "a row it hides: the filter goes");
                    Assert.AreSame(a, ops.CurrentItem);
                    ops.View.FindFilterText = "no such text";
                    Assert.AreEqual(0, ops.RowCount, "searched");
                    Assert.IsTrue(ops.SelectOperator(st, b.NodeId));
                    Assert.IsTrue(string.IsNullOrEmpty(ops.View.FindFilterText) && ops.RowCount == st.Operators.Count, "a row the search hides: the search goes");
                }

                // Warnings grid: the topmost of an operator's warnings as sorted; an operator without any leaves the selection
                var warned = plan.Statements.SelectMany(s => s.Operators).First(o => o.Warnings.Select(w => w.Type).Distinct().Count() > 1);
                var quiet = warned.Statement.Operators.First(o => o.Warnings.Count == 0);
                var chosen = new List<PlanWarning>();
                foreach (var order in new[] { DevExpress.Data.ColumnSortOrder.Ascending, DevExpress.Data.ColumnSortOrder.Descending })
                    using (var warnings = new WarningsGrid())
                    {
                        warnings.LoadStatement(warned.Statement);
                        warnings.View.ClearSorting();
                        warnings.View.Columns["Warning"].SortOrder = order;
                        warnings.SelectOperator(warned.Statement, warned.NodeId);
                        var topmost = Enumerable.Range(0, warnings.RowCount).First(r => Equals(warnings.CellValue(r, "Node"), warned.NodeId));
                        Assert.AreEqual(topmost, warnings.View.GetVisibleIndex(warnings.View.FocusedRowHandle), order + ": the topmost of its warnings");
                        chosen.Add(warnings.CurrentItem);
                        warnings.SelectOperator(warned.Statement, quiet.NodeId);
                        Assert.AreSame(chosen.Last(), warnings.CurrentItem, "no warning: the selection stays");
                    }
                Assert.AreNotSame(chosen[0], chosen[1], "sorted the other way, another one is the topmost");

                // Reads grid: the operator's table; an operator without one leaves the selection
                var reader = st.Operators.First(o => st.TableAccesses(TableGrouping.Operator).Any(t => t.Operators.Contains(o)));
                var join = st.Operators.First(o => !st.TableAccesses(TableGrouping.Operator).Any(t => t.Operators.Contains(o)));
                using (var reads = new TableIoGrid())
                {
                    reads.LoadStatement(st);
                    Assert.IsTrue(reads.SelectOperator(st, reader.NodeId));
                    var row = reads.View.FocusedRowHandle;
                    Assert.IsFalse(reads.SelectOperator(st, join.NodeId));
                    Assert.AreEqual(row, reads.View.FocusedRowHandle, "no table: the selection stays");
                }

            });
        }

        [TestMethod]
        public void StatementGrid_OneRowPerStatement()
        {
            ForEachSample((name, plan) =>
            {
                using (var sg = new StatementGrid())
                {
                    sg.LoadPlan(plan);
                    Assert.AreEqual(plan.Statements.Count, sg.RowCount, name + ": one row per statement");
                    for (var r = 0; r < sg.RowCount; r++)
                        for (var c = 0; c < sg.ColumnCount; c++) { var v = sg.CellText(r, c); }
                    Assert.IsTrue(sg.SelectStatement(plan.Statements[plan.Statements.Count - 1]), name + ": the last statement is selectable");
                }
            });
        }

        [TestMethod]
        public void StatementTooltip_Markup_ColouredEscapedAndCut()
        {
            // Colours of the panel's palette, the code font, the markup's own characters escaped, a tab to spaces
            var m = SyntaxHighlighter.ToTooltipMarkup("SELECT a\tFROM t WHERE x < 3 AND y > 1 & z <b>");
            var keyword = SyntaxHighlighter.ColorOf(TokenKind.Keyword);
            StringAssert.StartsWith(m, "<font='");
            StringAssert.EndsWith(m, "</font>");
            StringAssert.Contains(m, "<color=" + keyword.R + "," + keyword.G + "," + keyword.B + ">SELECT");
            Assert.AreEqual(m.Split(new[] { "<color=" }, System.StringSplitOptions.None).Length - 1, m.Split(new[] { "</color>" }, System.StringSplitOptions.None).Length - 1, "every colour closed");
            // Text without the tags: "SELECT a" is 8 wide, so the tab is 4 spaces
            var text = System.Text.RegularExpressions.Regex.Replace(m, "</?(color|font)[^>]*>", "");
            Assert.AreEqual("SELECT a    FROM t WHERE x &lt; 3 AND y &gt; 1 && z &lt;b&gt;", text);

            // Long script: the first 75 lines, then "…"
            var script = string.Join("\r\n", Enumerable.Range(1, 100).Select(i => "SELECT " + i));
            var cut = SyntaxHighlighter.ToTooltipMarkup(script);
            StringAssert.Contains(cut, "SELECT</color>");
            StringAssert.Contains(cut, " 75<");
            Assert.IsFalse(cut.Contains(" 76"), "line 76 is cut");
            StringAssert.EndsWith(cut, "\n…</font>");
            Assert.IsFalse(cut.Contains("\r"));

            // Line wider than the tooltip's text: cut with an ellipsis, the next line whole
            var wide = SyntaxHighlighter.ToTooltipMarkup("SELECT " + new string('x', 500) + "END\r\nFROM t");
            var shown = System.Text.RegularExpressions.Regex.Replace(wide, "</?(color|font)[^>]*>", "");
            StringAssert.Contains(shown, "x…\nFROM t");
            Assert.IsFalse(shown.Contains("END"), "the end of the wide line is cut");
        }

        #endregion

        #region Detail grids

        [TestMethod]
        public void TableIoGrid_RowsPerOperatorIndexOrTable()
        {
            ForEachSample((name, plan) =>
            {
                using (var io = new TableIoGrid())
                {
                    var st = plan.Statements.OrderByDescending(s => s.TableAccesses().Count).First();
                    io.LoadStatement(st);
                    Assert.AreEqual(st.TableAccesses().Count, io.RowCount, name + ": one row per operator on a table / index");
                    for (var r = 0; r < io.RowCount; r++)
                        for (var c = 0; c < io.ColumnCount; c++) { var v = io.CellText(r, c); }
                    // No physical reads show empty, not 0
                    var physical = io.View.Columns.ColumnByName("colPhysicalReads");
                    for (var r = 0; r < io.RowCount; r++)
                        if (Equals(io.CellValue(r, "colPhysicalReads"), 0L)) Assert.AreEqual("", io.View.GetRowCellDisplayText(io.View.GetVisibleRowHandle(r), physical), name);
                    // Residual I/O fills the rows and rows read soft red; the operators' warnings are told in the Operator cell
                    for (var r = 0; r < io.RowCount; r++)
                    {
                        var row = (GridRow<TableAccess>)io.View.GetRow(io.View.GetVisibleRowHandle(r));
                        var residual = row.Item.Operators.Any(o => o.Warnings.Any(w => w.Type == "ResidualIO"));
                        Assert.AreEqual(residual, row.Fills != null && row.Fills.TryGetValue(6, out var red) && red == ShareKind.Duration, name + ": rows read red");
                        Assert.AreEqual(row.Item.Operators.Any(o => o.Warnings.Any(w => ExecutionPlan.Core.Diagram.DiagramData.WarningText(w) != null)) ? 4 : -1, row.WarningCell, name + ": warnings in the operator");
                    }
                    // Estimated plan shows the estimates (rows ordered as the library orders them: no reads to sort by)
                    if (!st.IsActual && io.RowCount > 0)
                    {
                        Assert.AreEqual(st.TableAccesses()[0].EstimateExecutions, (double)io.CellValue(0, "Executions"), 1e-9, name + ": the estimated executions");
                        Assert.AreEqual(st.TableAccesses()[0].EstimateRows, (double)io.CellValue(0, "colActualRows"), 1e-9, name + ": the estimated rows");
                        Assert.AreEqual("Est. rows", io.View.Columns.ColumnByName("colActualRows").Caption, name);
                    }
                    // Per index, per table: the statement shown again
                    foreach (var by in new[] { TableGrouping.Index, TableGrouping.Table, TableGrouping.Operator })
                    {
                        io.Grouping = by;
                        Assert.AreEqual(st.TableAccesses(by).Count, io.RowCount, name + ": a row per " + by);
                    }
                }
            });
        }

        [TestMethod]
        public void WaitsGrid_LongestWaitFirst_SharesAddUp()
        {
            ForEachSample((name, plan) =>
            {
                using (var waits = new WaitsGrid())
                {
                    var st = plan.Statements.OrderByDescending(s => s.Waits.Count).First();
                    waits.LoadStatement(st);
                    Assert.AreEqual(st.Waits.Count, waits.RowCount, name + ": one row per wait type");
                    for (var r = 0; r < waits.RowCount; r++)
                        for (var c = 0; c < waits.ColumnCount; c++) { var v = waits.CellText(r, c); }
                    if (st.Waits.Count > 0)
                    {
                        Assert.AreEqual(st.Waits.Max(w => w.WaitTimeMs), (long)waits.CellValue(0, "Wait"), name + ": longest wait first");
                        var shares = 0.0;
                        for (var r = 0; r < waits.RowCount; r++) shares += (double)waits.CellValue(r, "Share %");
                        Assert.IsTrue(shares > 99 && shares < 101, name + ": the shares add up to 100 (" + shares + ")");
                    }
                }
            });
        }

        // Operators the server reported a memory grant for, each once, the most used first, sizes as the Properties
        // panel writes them; none in an estimated plan
        [TestMethod]
        public void MemoryGrantsGrid_OperatorsWithAGrant_MostUsedFirst()
        {
            ForEachSample((name, plan) =>
            {
                using (var grants = new MemoryGrantsGrid())
                {
                    long? Used(PlanOperator op) => op.Counter(ThreadCounter.UsedMemoryGrant);
                    var st = plan.Statements.OrderByDescending(s => s.Operators.Count(o => Used(o).HasValue)).First();
                    var expected = st.Operators.Where(o => o.Counter(ThreadCounter.InputMemoryGrant).HasValue || o.Counter(ThreadCounter.OutputMemoryGrant).HasValue || Used(o).HasValue).ToList();
                    grants.LoadStatement(st);
                    Assert.AreEqual(expected.Count, grants.RowCount, name + ": one row per operator with a grant");
                    if (expected.Count == 0) return;
                    Assert.AreEqual(expected.Max(Used), (long)grants.CellValue(0, "Used"), name + ": the most used first");
                    var top = expected.First(o => Used(o) == expected.Max(Used));
                    Assert.AreEqual(Figures.Size(Used(top)), grants.CellText(0, 4), name + ": written as the Properties panel writes it");
                    CollectionAssert.AreEquivalent(expected.Select(o => o.NodeId).ToList(), Enumerable.Range(0, grants.RowCount).Select(r => (int)grants.CellValue(r, "Node")).ToList(), name);
                }
            });
        }

        [TestMethod]
        public void ParametersGrid_FollowsThePlanOrder_AndFlagsDifferences()
        {
            ForEachSample((name, plan) =>
            {
                using (var parameters = new ParametersGrid())
                {
                    var st = plan.Statements.OrderByDescending(s => s.Parameters.Count).First();
                    parameters.LoadStatement(st);
                    Assert.AreEqual(st.Parameters.Count, parameters.RowCount, name + ": one row per parameter");
                    for (var r = 0; r < parameters.RowCount; r++)
                        for (var c = 0; c < parameters.ColumnCount; c++) { var v = parameters.CellText(r, c); }
                    if (st.Parameters.Count > 0)
                    {
                        // Model and text header agree; a value sniffed differently from the runtime one is flagged
                        Assert.AreEqual(st.Parameters.Count, st.ParameterList.Split('\n').Length, name);
                        Assert.IsTrue(st.ParameterList.StartsWith(st.Parameters[0].Name + " compiled="), st.ParameterList);
                        for (var r = 0; r < parameters.RowCount; r++)
                        {
                            var p = st.Parameters[r];
                            Assert.AreEqual(p.Name, (string)parameters.CellValue(r, "Parameter"), name + ": plan order");
                            Assert.AreEqual(p.DataType?.ToUpperInvariant(), parameters.CellValue(r, "DataType"), name + ": " + p.Name);
                            Assert.AreEqual(p.Differs, parameters.CellValue(r, "Differs"), name + ": " + p.Name);
                        }
                    }
                    parameters.LoadStatement(null);
                    Assert.AreEqual(0, parameters.RowCount);
                }
            });
        }

        [TestMethod]
        public void WarningsGrid_StatementWarningsThenOperators()
        {
            var seen = 0;
            ForEachSample((name, plan) =>
            {
                using (var grid = new WarningsGrid())
                {
                    var st = plan.Statements.OrderByDescending(s => s.WarningCount).First();
                    var expected = st.Warnings.Concat(st.Operators.SelectMany(o => o.Warnings)).ToList();
                    grid.LoadStatement(st);
                    Assert.AreEqual(expected.Count, grid.RowCount, name + ": one row per warning of the statement and its operators");
                    for (var r = 0; r < grid.RowCount; r++)
                        for (var c = 0; c < grid.ColumnCount; c++) { var v = grid.CellText(r, c); }
                    if (expected.Count == 0) return;
                    seen++;
                    // Plan order, the statement's own first
                    var first = expected[0];
                    Assert.AreEqual(first.Operator ?? "(plan)", grid.CellValue(0, "Operator"), name);
                    Assert.AreEqual(first.Type, grid.CellValue(0, "Warning"), name);
                    Assert.AreEqual((string.IsNullOrEmpty(first.Message) ? first.Details : first.Message).Replace(System.Environment.NewLine, " "), grid.CellValue(0, "Details"), name + ": one line in a cell");
                    var op = expected.FirstOrDefault(w => w.NodeId.HasValue);
                    if (op != null) Assert.IsNull(expected.Where(w => !w.NodeId.HasValue).Select(w => (object)w.NodeId).FirstOrDefault(), name + ": a plan-level warning has no node");
                    grid.LoadStatement(null);
                    Assert.AreEqual(0, grid.RowCount, name + ": cleared");
                }
            });
            Assert.IsTrue(seen > 0, "some sample has warnings");
        }

        #endregion

        #region Indexes and statistics

        // Objects the Indexes panel asks the server about: a database's own; not a function's result (no database), a
        // temporary table or the server's own (schema sys: the Query Store's plan_persist_* tables)
        [TestMethod]
        public void IndexSource_AsksForTheDatabasesOwnObjectsOnly()
        {
            PlanObject Object(string database, string schema, string table) => new PlanObject { Database = database, Schema = schema, Table = table };
            Assert.AreEqual("[Sales].[dbo].[Orders]", IndexSource.NameOf(Object("[Sales]", "[dbo]", "[Orders]")));
            Assert.AreEqual("[tempdb].[dbo].[Work]", IndexSource.NameOf(Object("[tempdb]", "[dbo]", "[Work]")), "a table of tempdb's own");
            Assert.IsNull(IndexSource.NameOf(Object(null, null, "[Expr1001]")), "a function's result");
            Assert.IsNull(IndexSource.NameOf(Object("[tempdb]", "[dbo]", "[#t]")), "a temporary table");
            Assert.IsNull(IndexSource.NameOf(Object("[Sales]", "[sys]", "[plan_persist_plan]")), "the Query Store's");
            Assert.IsNull(IndexSource.NameOf(Object("[Sales]", "[SYS]", "[sysrowsets]")), "the server's own, in any case");
        }

        // Objects of the statement's operators (an update's every index) the server is asked about: each database,
        // schema, object and index once however many operators touch it, sorted by them
        [TestMethod]
        public void IndexesGrid_EachIndexOnce_Sorted()
        {
            var repeated = 0;
            ForEachSample((name, plan) =>
            {
                using (var grid = new IndexesGrid())
                {
                    var st = plan.Statements.OrderByDescending(s => s.Operators.Count).First();
                    var objects = st.Operators.SelectMany(op => op.Objects)
                        .Where(o => IndexSource.NameOf(o) != null).ToList();
                    var keys = objects.Select(o => (o.Database + "." + o.Schema + "." + o.Table + "." + o.Index).ToUpperInvariant()).ToList();
                    if (keys.Count > keys.Distinct().Count()) repeated++;
                    grid.LoadStatement(st);
                    Assert.AreEqual(keys.Distinct().Count(), grid.RowCount, name + ": one row per index");
                    var columns = new[] { "Database", "Schema", "Object", "Index" };
                    var rows = Enumerable.Range(0, grid.RowCount).Select(r => columns.Select(c => (string)grid.CellValue(r, c)).ToArray()).ToList();
                    Assert.AreEqual(rows.Count, rows.Select(v => string.Join(".", v)).Distinct(System.StringComparer.OrdinalIgnoreCase).Count(), name + ": no index twice");
                    // Column by column, as the grids sort (an empty value, a heap's index, last)
                    int Compare(string[] a, string[] b) => a.Zip(b, (x, y) => x == null ? (y == null ? 0 : 1) : y == null ? -1 : string.Compare(x, y, System.StringComparison.CurrentCulture)).FirstOrDefault(c => c != 0);
                    for (var r = 1; r < rows.Count; r++)
                        Assert.IsTrue(Compare(rows[r - 1], rows[r]) <= 0, name + ": sorted by database, schema, object, index, row " + r);
                    grid.LoadStatement(null);
                    Assert.AreEqual(0, grid.RowCount, name + ": cleared");
                }
            });
            Assert.IsTrue(repeated > 0, "some sample touches an index more than once");
        }

        // After the panel's Refresh (IndexesGrid.Read) an object found shows the server's indexes, names bracketed,
        // sizes in KB; the others keep the plan's rows, their figures and flags empty. Only indexes with the same filter are
        // duplicated or overlapping
        [TestMethod]
        public void IndexesGrid_ShowsTheServersIndexesOfTheObjectsFound()
        {
            var (name, st) = Samples.PlanFiles.SelectMany(n => Samples.Plan(n).Statements.Select(s => (Name: n, Statement: s)))
                .FirstOrDefault(x => x.Statement.Operators.Select(op => op.Object).Where(o => o != null && IndexSource.NameOf(o) != null).Select(o => o.Table).Distinct().Count() > 1);
            Assert.IsNotNull(st, "some sample has two objects with a database");
            Samples.OnStaThread(() =>
            {
                using (var grid = new IndexesGrid())
                {
                    grid.LoadStatement(st);
                    var before = Enumerable.Range(0, grid.RowCount).Select(r => (string)grid.CellValue(r, "Object")).ToList();
                    var found = st.Operators.Select(op => op.Object).First(o => o != null && IndexSource.NameOf(o) != null);
                    var read = new IndexesRead();
                    read.Indexes[IndexSource.NameOf(found)] = new List<ServerIndex>
                    {
                        new ServerIndex { Name = "ix]a", Type = "NONCLUSTERED", Columns = "[a]", SizeMb = 1.5m, Rows = 10, IsUnique = true },
                        new ServerIndex { Name = null, Type = "HEAP", SizeMb = 2m },
                        new ServerIndex { Name = "same", Type = "NONCLUSTERED", Columns = "[a]" },
                        new ServerIndex { Name = "filtered", Type = "NONCLUSTERED", Columns = "[a]", Filter = "([s]=(1))" },
                        new ServerIndex { Name = "longer", Type = "NONCLUSTERED", Columns = "[a], [b]", Filter = "([s]=(1))" },
                    };
                    grid.Read = read;
                    grid.LoadStatement(st);
                    var others = before.Count(o => o != found.Table);
                    Assert.AreEqual(others + 5, grid.RowCount, name + ": the object's indexes in place of its plan rows");
                    var rows = Enumerable.Range(0, grid.RowCount).Where(r => (string)grid.CellValue(r, "Object") == found.Table).ToList();
                    var ix = rows.Single(r => (string)grid.CellValue(r, "Index") == "[ix]]a]");
                    Assert.AreEqual(1536L, grid.CellValue(ix, "SizeKb"));
                    Assert.AreEqual(10L, grid.CellValue(ix, "Rows"));
                    Assert.AreEqual(true, grid.CellValue(ix, "Unique"));
                    Assert.AreEqual("[a]", grid.CellValue(ix, "Columns"));
                    string Flags(string index)
                    {
                        var r = rows.Single(x => (string)grid.CellValue(x, "Index") == index);
                        return grid.CellValue(r, "Duplicated") + ", " + grid.CellValue(r, "Overlapping");
                    }
                    Assert.AreEqual("True, False", Flags("[ix]]a]"), "duplicated by [same] alone");
                    Assert.AreEqual("False, True", Flags("[filtered]"), "the same key, but other rows; [longer] has its filter");
                    Assert.AreEqual("False, True", Flags("[longer]"));
                    Assert.AreEqual("HEAP", grid.CellValue(rows.Single(r => grid.CellValue(r, "Index") == null), "Type"));
                    var other = Enumerable.Range(0, grid.RowCount).First(r => (string)grid.CellValue(r, "Object") != found.Table);
                    Assert.IsNull(grid.CellValue(other, "Type"), name + ": an object not read keeps the plan's row alone");
                    Assert.IsNull(grid.CellValue(other, "Unique"));
                }
            });
        }

        [TestMethod]
        public void StatsGrid_SortedByObjectThenStatistics()
        {
            ForEachSample((name, plan) =>
            {
                using (var stats = new StatsGrid())
                {
                    var st = plan.Statements.OrderByDescending(s => s.StatisticsUsed.Count).First();
                    stats.LoadStatement(st);
                    Assert.AreEqual(st.StatisticsUsed.Count, stats.RowCount, name + ": one row per statistics object");
                    for (var r = 0; r < stats.RowCount; r++)
                        for (var c = 0; c < stats.ColumnCount; c++) { var v = stats.CellText(r, c); }
                    // Object, then the statistics' name within it (the grid compares text as string.CompareTo does)
                    for (var r = 1; r < stats.RowCount; r++)
                    {
                        var object1 = (string)stats.CellValue(r - 1, "Object");
                        var object2 = (string)stats.CellValue(r, "Object");
                        var order = string.Compare(object1, object2, System.StringComparison.CurrentCulture);
                        Assert.IsTrue(order < 0 || (order == 0 && string.Compare((string)stats.CellValue(r - 1, "Statistics"), (string)stats.CellValue(r, "Statistics"), System.StringComparison.CurrentCulture) <= 0),
                            name + ": sorted by object, then statistics, row " + r);
                    }
                }
            });
        }

        #endregion

        #region Settings and recent files

        // Flag is kept as "1" / "0"; a missing key or any other value reads as the default
        [TestMethod]
        public void Settings_Flags_RoundTrip_AndFallBackToTheDefault()
        {
            var settings = new UserSettings(); // In memory
            Assert.IsTrue(settings.GetBool("flag", true), "missing: the default");
            Assert.IsFalse(settings.GetBool("flag", false));
            settings.Set("flag", true);
            Assert.AreEqual("1", settings.Get("flag"));
            Assert.IsTrue(settings.GetBool("flag", false));
            settings.Set("flag", false);
            Assert.AreEqual("0", settings.Get("flag"));
            Assert.IsFalse(settings.GetBool("flag", true));
            settings.Set("flag", "yes");
            Assert.IsTrue(settings.GetBool("flag", true), "not a flag: the default");
            Assert.IsFalse(settings.GetBool("flag", false));
        }

        // Kept in the settings ("recent.files"): newest first, a file opened again moves to the top (once, whatever its
        // case), at most RecentFiles.Max; every change is announced
        [TestMethod]
        public void RecentFiles_NewestFirst_OnceEach_Capped()
        {
            var settings = new UserSettings(); // In memory
            var recent = new RecentFiles(settings);
            var changes = 0;
            recent.Changed += () => changes++;
            recent.Add(@"C:\plans\a.sqlplan");
            recent.Add(@"C:\plans\b.sqlplan");
            recent.Add(@"C:\PLANS\A.sqlplan"); // The same file again
            CollectionAssert.AreEqual(new[] { @"C:\PLANS\A.sqlplan", @"C:\plans\b.sqlplan" }, recent.Files.ToList(), "newest first, a file once");
            for (var i = 0; i < RecentFiles.Max + 5; i++) recent.Add(@"C:\plans\p" + i + ".sqlplan");
            Assert.AreEqual(RecentFiles.Max, recent.Files.Count, "capped");
            Assert.AreEqual(@"C:\plans\p" + (RecentFiles.Max + 4) + ".sqlplan", recent.Files[0]);
            recent.Remove(recent.Files[0]);
            Assert.AreEqual(RecentFiles.Max - 1, recent.Files.Count);
            recent.Clear();
            Assert.AreEqual(0, recent.Files.Count);
            Assert.AreEqual(3 + RecentFiles.Max + 5 + 2, changes, "every change is announced");
            recent.Add("   ");
            Assert.AreEqual(0, recent.Files.Count, "no blank entries");

            // Time each file was opened is kept with it; a file listed before the times were kept has none
            var opened = new System.DateTime(2026, 12, 9, 17, 42, 0, System.DateTimeKind.Utc);
            recent.Add(@"C:\plans\a.sqlplan", opened);
            settings.Set(RecentFiles.Key, settings.Get(RecentFiles.Key) + "\n" + @"C:\plans\old.sqlplan");
            var entries = new RecentFiles(settings).Entries;
            CollectionAssert.AreEqual(new[] { @"C:\plans\a.sqlplan", @"C:\plans\old.sqlplan" }, entries.Select(e => e.Path).ToList());
            Assert.AreEqual(opened, entries[0].OpenedUtc);
            Assert.IsNull(entries[1].OpenedUtc, "no time");
        }

        // As the list says it under the file's name
        [TestMethod]
        public void RecentFile_When_SaysHowLongAgo()
        {
            var now = new System.DateTime(2026, 12, 10, 14, 30, 0);
            Assert.AreEqual("Just now", RecentFile.When(now.AddSeconds(-20), now));
            Assert.AreEqual("5 min ago", RecentFile.When(now.AddMinutes(-5), now));
            Assert.AreEqual("2 h ago", RecentFile.When(now.AddHours(-2).AddMinutes(-10), now), "the same day");
            Assert.AreEqual("Yesterday, 17:42", RecentFile.When(new System.DateTime(2026, 12, 9, 17, 42, 0), now));
            Assert.AreEqual("3 days ago", RecentFile.When(now.AddDays(-3), now));
            Assert.AreEqual("9 Nov", RecentFile.When(new System.DateTime(2026, 11, 9, 8, 0, 0), now), "this year");
            Assert.AreEqual("9 Nov 2025", RecentFile.When(new System.DateTime(2025, 11, 9, 8, 0, 0), now));
        }

        #endregion

        #region Overview page

        // Recent files block: a row per file; "Clear" and the list only with files, else a line saying what will be
        // listed; a click or Enter opens, Delete removes; the list is as high as its rows
        [TestMethod]
        public void OverviewPage_RecentFiles_OpenRemoveClear()
        {
            Samples.OnStaThread(() =>
            {
                using (var form = new Form { Size = new System.Drawing.Size(900, 800) })
                using (var page = new OverviewPage(new UserSettings()) { Dock = DockStyle.Fill })
                {
                    form.Controls.Add(page);
                    form.Show();
                    Pump(30);
                    var list = Field<DevExpress.XtraEditors.ListBoxControl>(page, "_recentList");
                    var empty = Field<DevExpress.XtraEditors.LabelControl>(page, "_recentEmpty");
                    var clear = Field<DevExpress.XtraEditors.LabelControl>(page, "_recentClear");
                    page.ShowRecentFiles(new RecentFile[0]);
                    Assert.IsTrue(empty.Visible && !list.Visible && !clear.Visible, "no files: the line saying what will be listed");

                    var files = new[] { Samples.PathOf(Samples.Example02), @"C:\no\such\plan.sqlplan" };
                    page.ShowRecentFiles(new[] { new RecentFile(files[0], System.DateTime.UtcNow), new RecentFile(files[1], null) });
                    Pump(50);
                    Assert.IsTrue(list.Visible && clear.Visible && !empty.Visible);
                    CollectionAssert.AreEqual(files, page.RecentFiles.ToList());
                    Assert.AreEqual(2 * list.ItemHeight + 2, list.Height, "as high as its rows");
                    Assert.IsTrue(list.Top > Field<Control>(page, "_recentHeader").Top, "under its header (laid out small, it once moved above the panel)");

                    var opened = new List<string>(); var removed = new List<string>(); var cleared = 0;
                    page.RecentRequested += f => opened.Add(f);
                    page.RecentRemoveRequested += f => removed.Add(f);
                    page.RecentClearRequested += () => cleared++;
                    Call(page, "OnRecentMouseClick", list, new MouseEventArgs(MouseButtons.Left, 1, 20, list.ItemHeight + 5, 0));
                    CollectionAssert.AreEqual(new[] { files[1] }, opened, "a click opens the row under the pointer");
                    list.SelectedIndex = 0;
                    Call(page, "OnRecentKeyDown", list, new KeyEventArgs(Keys.Enter));
                    Call(page, "OnRecentKeyDown", list, new KeyEventArgs(Keys.Delete));
                    CollectionAssert.AreEqual(new[] { files[1], files[0] }, opened, "Enter opens the current row");
                    CollectionAssert.AreEqual(new[] { files[0] }, removed, "Delete removes it");
                    Call(page, "OnRecentClearClick", clear, System.EventArgs.Empty);
                    Assert.AreEqual(1, cleared);

                    // Menu of a file: Open, Compare with each of the other files (the right-clicked one first), Remove from list
                    var compared = new List<string>();
                    page.RecentCompareRequested += (a, b) => { compared.Add(a); compared.Add(b); };
                    var menu = page.RecentMenu(files[0]);
                    CollectionAssert.AreEqual(new[] { "Open", "Compare with", "Remove from list" },
                        menu.Items.Cast<DevExpress.Utils.Menu.DXMenuItem>().Select(i => i.Caption).ToArray());
                    var compare = (DevExpress.Utils.Menu.DXSubMenuItem)menu.Items[1];
                    CollectionAssert.AreEqual(new[] { "plan.sqlplan" }, compare.Items.Cast<DevExpress.Utils.Menu.DXMenuItem>().Select(i => i.Caption).ToArray(), "the other files");
                    compare.Items[0].GenerateClickEvent();
                    CollectionAssert.AreEqual(new[] { files[0], files[1] }, compared);
                    menu.Items[0].GenerateClickEvent();
                    menu.Items[2].GenerateClickEvent();
                    Assert.AreEqual(files[0], opened.Last(), "Open");
                    Assert.AreEqual(files[0], removed.Last(), "Remove from list");
                    page.ShowRecentFiles(new[] { new RecentFile(files[0], null) });
                    Assert.AreEqual(2, page.RecentMenu(files[0]).Items.Count, "no Compare with for a file alone");
                    var deadlock = RecentFile.Parse(new RecentFile(@"C:\Traces\system_health.xml", null, true).ToString());
                    Assert.IsTrue(deadlock.IsDeadlock, "the mark is kept");
                    page.ShowRecentFiles(new[] { new RecentFile(files[0], null), deadlock });
                    Assert.AreEqual(2, page.RecentMenu(files[0]).Items.Count, "nor with a deadlock, whatever its name");
                    Assert.AreEqual(2, page.RecentMenu(deadlock.Path).Items.Count, "a deadlock is compared with nothing");

                    // File open in a tab is marked: the files of the plan tabs' rows
                    page.ShowPlans(new[] { new OverviewEntry { Title = Samples.Example02, FilePath = files[0] }, new OverviewEntry { Title = "clipboard" } });
                    CollectionAssert.AreEquivalent(new[] { files[0] }, Field<HashSet<string>>(page, "_openFiles").ToList());

                    // Shortcut of each button on its right
                    CollectionAssert.AreEqual(new[] { "Ctrl+O", "Ctrl+V", "Ctrl+E", "Ctrl+R" },
                        new[] { "_openButton", "_pasteButton", "_serverButton", "_statsButton" }.Select(b => Field<Control>(page, b).Tag).ToArray());
                    form.Close();
                }
            });
        }

        // Overview's start panel: the logo (Resources\Logo.svg), the four ways to a plan as buttons that ask the host,
        // the author (no year) and the version
        [TestMethod]
        public void OverviewPage_StartPanel_OffersTheWaysToOpenAPlan()
        {
            Samples.OnStaThread(() =>
            {
                using (var page = new OverviewPage(new UserSettings()))
                {
                    Assert.IsNotNull(Field<DevExpress.XtraEditors.PictureEdit>(page, "_logo").SvgImage, "the logo is the embedded SVG");
                    Assert.AreEqual("Version " + typeof(OverviewPage).Assembly.GetName().Version.ToString(3), Field<DevExpress.XtraEditors.LabelControl>(page, "_version").Text);
                    Assert.AreEqual("\u00a9 Sergii Syrovatchenko", Field<DevExpress.XtraEditors.LabelControl>(page, "_copyright").Text, "the author, no year");
                    var panel = Field<DevExpress.XtraEditors.PanelControl>(page, "_startPanel");
                    Assert.AreEqual(DockStyle.Left, panel.Dock, "a fixed panel on the left of the grid");

                    var asked = new List<string>();
                    page.OpenRequested += () => asked.Add("open");
                    page.PasteRequested += () => asked.Add("paste");
                    page.ServerRequested += () => asked.Add("server");
                    page.StatsRequested += () => asked.Add("stats");
                    // Click itself: PerformClick does nothing on a button that takes no focus (AllowFocus = false)
                    foreach (var button in new[] { "_openButton", "_pasteButton", "_serverButton", "_statsButton" })
                        Call(Field<DevExpress.XtraEditors.SimpleButton>(page, button), "OnClick", System.EventArgs.Empty);
                    CollectionAssert.AreEqual(new[] { "open", "paste", "server", "stats" }, asked, "each button asks the host for its command");
                }
            });
        }

        [TestMethod]
        public void OverviewPage_OneRowPerPlanTab_ShowsAndCloses()
        {
            Samples.OnStaThread(() =>
            {
                // One row per plan tab with the whole plan's totals; a loading tab is a row without figures
                var actual = Samples.Plan(Samples.Example02);
                var estimated = Samples.Plan(Samples.Estimated);
                using (var page = new OverviewPage(new UserSettings()))
                {
                    var shown = new List<OverviewEntry>();
                    var closed = new List<OverviewEntry>();
                    page.ShowRequested += e => shown.Add(e);
                    page.CloseRequested += e => closed.Add(e);
                    var entries = new[]
                    {
                        new OverviewEntry { Title = Samples.Example02, FilePath = @"C:\plans\Example_02.sqlplan", Plan = actual, Tag = "a" },
                        new OverviewEntry { Title = "SQL_2022_Estimated.sqlplan", Plan = estimated, Tag = "b" },
                        new OverviewEntry { Title = "clipboard", IsLoading = true, Tag = "c" }
                    };
                    page.ShowPlans(entries);
                    var grid = page.Grid;
                    Assert.AreEqual(3, grid.RowCount, "one row per plan tab");
                    for (var r = 0; r < grid.RowCount; r++)
                        for (var c = 0; c < grid.ColumnCount; c++) { var v = grid.CellText(r, c); }
                    // Plan's kind as its icon before the title, read from the editor the view draws the cell with
                    // (GridView.GetRowCellRepositoryItem, not public)
                    var cellEdit = typeof(DevExpress.XtraGrid.Views.Grid.GridView).GetMethod("GetRowCellRepositoryItem", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public,
                        null, new[] { typeof(int), typeof(DevExpress.XtraGrid.Columns.GridColumn) }, null);
                    DevExpress.Utils.Svg.SvgImage KindIcon(int row) => (cellEdit.Invoke(grid.View, new object[] { grid.View.GetVisibleRowHandle(row), grid.View.Columns.ColumnByName("colPlan") })
                        as DevExpress.XtraEditors.Repository.RepositoryItemTextEdit)?.ContextImageOptions.SvgImage;
                    Assert.IsNotNull(KindIcon(0), "an actual plan's icon");
                    Assert.IsNotNull(KindIcon(1), "an estimated plan's icon");
                    Assert.AreNotSame(KindIcon(0), KindIcon(1), "one icon per kind");
                    Assert.IsNull(KindIcon(2), "a loading tab has no kind yet");
                    Assert.AreEqual(actual.Totals.DurationMs, (long)grid.CellValue(0, "Duration"), "the status bar's duration total");
                    Assert.AreEqual(actual.Totals.OperatorCount, (int)grid.CellValue(0, "Operators"));
                    Assert.AreEqual(actual.SqlServerVersion, grid.CellValue(0, "Version"));
                    // Top wait over all the plan's statements, with its share
                    Assert.AreEqual(StatementColumns.TopWait(actual.Totals.Waits), grid.CellValue(0, "Top wait"));
                    Assert.IsNotNull(grid.CellValue(0, "Top wait"), "Example_02 waits");
                    Assert.IsNull(grid.CellValue(1, "Top wait"), "an estimated plan has no waits");
                    // Status bar's other figures: reads, plan size, memory granted (null where the plan has none)
                    Assert.AreEqual(actual.Totals.LogicalReads, (long?)grid.CellValue(0, "Reads"));
                    Assert.AreEqual(actual.Totals.PlanSizeKb, (long?)grid.CellValue(0, "colPlanKb"));
                    Assert.AreEqual(actual.Totals.GrantedMemoryKb, (long?)grid.CellValue(0, "Granted"));
                    // Sizes, a cost and a time written as everywhere, numbers underneath (to sort by)
                    int Column(string caption) => grid.View.Columns.Cast<DevExpress.XtraGrid.Columns.GridColumn>().ToList().FindIndex(x => x.Caption == caption);
                    Assert.AreEqual(Figures.Size(actual.Totals.PlanSizeKb), grid.CellText(0, grid.View.Columns.IndexOf(grid.View.Columns.ColumnByName("colPlanKb"))));
                    Assert.AreEqual(Figures.Size(actual.Totals.GrantedMemoryKb), grid.CellText(0, Column("Granted")));
                    Assert.AreEqual(Figures.Cost(actual.Totals.Cost), grid.CellText(0, Column("Cost")));
                    Assert.AreEqual(Figures.Duration(actual.Totals.DurationMs), grid.CellText(0, Column("Duration")), "a time as everywhere");
                    Assert.AreEqual(actual.Statements.Sum(s => s.CachedPlanSizeKb ?? 0), actual.Totals.PlanSizeKb, "the statements' sizes summed");
                    Assert.IsNull(grid.CellValue(1, "Duration"), "an estimated plan has no duration");
                    Assert.IsNull(grid.CellValue(2, "Statements"), "a loading tab has no figures yet");
                    Assert.AreEqual("clipboard (loading...)", grid.CellValue(2, "Plan"));
                    Assert.IsTrue(grid.SelectItem(e => e.Tag as string == "b"));
                    Assert.AreEqual(entries[1], grid.CurrentItem);
                    // The rows come anew with every change of a tab: the current one stays the same tab's
                    page.ShowPlans(entries.Select(e => new OverviewEntry { Title = e.Title, Plan = e.Plan, IsLoading = e.IsLoading, Tag = e.Tag }));
                    Assert.AreEqual("b", grid.CurrentItem.Tag, "the current row kept");
                    page.ShowPlans(entries);
                    // Double-click shows the tab, Delete closes it (a single click only selects the row)
                    Call(Field<object>(grid, "_rows"), "RaiseActivated", grid.View.GetVisibleRowHandle(1));
                    Assert.AreEqual(1, shown.Count);
                    Assert.AreEqual(entries[1], shown[0], "the double-clicked row's tab");
                    Call(grid, "OnKeyDown", new KeyEventArgs(Keys.Delete));
                    Assert.AreEqual(1, closed.Count);
                    Assert.AreEqual(entries[1], closed[0], "Delete closes the current row's tab");
                    // Cross in the first column (not pinned: it scrolls with the rest) closes its row's tab, not the current one
                    var close = grid.View.Columns.ColumnByName("colClose");
                    Assert.AreEqual(0, close.VisibleIndex);
                    Assert.AreEqual(DevExpress.XtraGrid.Columns.FixedStyle.None, close.Fixed);
                    var handle = grid.View.GetVisibleRowHandle(0);
                    Call(grid, "OnRowCellClick", grid.View, new DevExpress.XtraGrid.Views.Grid.RowCellClickEventArgs(new DevExpress.Utils.DXMouseEventArgs(MouseButtons.Left, 1, 5, 5, 0), handle, close));
                    Assert.AreEqual(2, closed.Count);
                    Assert.AreEqual(entries[0], closed[1], "the cross of the first row");
                    Call(grid, "OnRowCellClick", grid.View, new DevExpress.XtraGrid.Views.Grid.RowCellClickEventArgs(new DevExpress.Utils.DXMouseEventArgs(MouseButtons.Left, 1, 5, 5, 0), handle, grid.View.Columns.ColumnByName("colPlan")));
                    Assert.AreEqual(2, closed.Count, "a click elsewhere in the row closes nothing");
                }
            });
        }

        #endregion

        #region XML tree and preload

        // Hundreds of statements stay closed. A selection opens its own and folds back the last one's, in the same tree as if
        // it were the first; nodes opened by hand are folded too
        [TestMethod]
        public void XmlTree_ManyStatements_OnlyTheSelectedOneIsOpen()
        {
            Samples.OnStaThread(() =>
            {
                var xml = Samples.Text(Samples.Example05);
                int from = xml.IndexOf("<StmtSimple"), to = xml.IndexOf("</StmtSimple>") + "</StmtSimple>".Length;
                var many = xml.Substring(0, from) + string.Concat(Enumerable.Repeat(xml.Substring(from, to - from), 300)) + xml.Substring(to);
                var root = XmlTree.Load(new StringReader(many));
                using (var panel = new XmlTreePanel())
                {
                    var tree = Field<TreeView>(panel, "_tree");
                    List<string> Open()
                    {
                        var open = new List<string>();
                        void Walk(TreeNode n) { if (!n.IsExpanded) return; open.Add(n.FullPath.Length + ":" + n.Level + ":" + n.Index); foreach (TreeNode c in n.Nodes) Walk(c); }
                        Walk(tree.Nodes[0]);
                        return open;
                    }
                    panel.LoadXml(root);
                    var statements = tree.Nodes[0].Nodes[0].Nodes[0].Nodes[0].Nodes;
                    Assert.AreEqual(300, statements.Count);
                    Assert.IsFalse(statements.Cast<TreeNode>().Any(n => n.IsExpanded), "all closed at first");

                    Assert.IsTrue(panel.SelectPlanNode(7, 3));
                    var first = Open();
                    Assert.IsTrue(statements[7].IsExpanded, "the selected operator's statement is open");
                    Assert.IsTrue(panel.SelectPlanNode(299, null) && panel.SelectPlanNode(150, 1));
                    CollectionAssert.AreEqual(new[] { 150 }, statements.Cast<TreeNode>().Where(n => n.IsExpanded).Select(n => n.Index).ToArray(), "that one alone");
                    statements[20].Expand();
                    Assert.IsTrue(panel.SelectPlanNode(7, 3));
                    CollectionAssert.AreEqual(first, Open(), "the tree as after the first selection");
                }
            });
        }

        [TestMethod]
        public void XmlTree_OpensSixLevels_FollowsTheSelection_AndElidesNothing()
        {
            Samples.OnStaThread(() =>
            {
                var xml = Samples.Text(Samples.Actual);
                var plan = PlanParser.Parse(xml);
                using (var panel = new XmlTreePanel())
                {
                    var tree = Field<TreeView>(panel, "_tree");
                    panel.LoadXml(XmlTree.Load(new StringReader(xml)));
                    Assert.IsTrue(panel.HasDocument);

                    // Default depth: levels 1..5 open (root = level 1), level 6 shown but closed
                    var byDepth = new Dictionary<int, List<TreeNode>>();
                    void Walk(TreeNode n, int d) { if (!byDepth.ContainsKey(d)) byDepth[d] = new List<TreeNode>(); byDepth[d].Add(n); foreach (TreeNode c in n.Nodes) if (c.Tag != null) Walk(c, d + 1); }
                    foreach (TreeNode n in tree.Nodes) Walk(n, 0);
                    Assert.IsTrue(byDepth.Where(kv => kv.Key <= 4).All(kv => kv.Value.Where(n => n.Nodes.Count > 0).All(n => n.IsExpanded)), "levels 1..5 open by default");
                    Assert.IsTrue(byDepth.ContainsKey(5) && byDepth[5].All(n => !n.IsExpanded), "level 6 (QueryPlan) shown but closed by default");

                    // Join selected from the plan: its RelOp is selected and open, all inside it unfolded, the nested RelOps (its inputs) closed
                    var join = plan.AllOperators.First(o => o.Children.Count >= 2);
                    Assert.IsTrue(panel.SelectPlanNode(join.Statement.Index, join.NodeId));
                    var sel = tree.SelectedNode;
                    var selEl = (XmlTree.Element)sel.Tag;
                    Assert.IsTrue(selEl.LocalName == "RelOp" && selEl.Attribute("NodeId") == join.NodeId.ToString(), "the selected node is RelOp " + join.NodeId);
                    Assert.AreEqual(selEl, panel.SelectedElement);
                    Assert.IsTrue(sel.IsExpanded, "the selected RelOp is open");
                    var ownOpen = true; var nestedClosed = true; var nested = 0;
                    void Inspect(TreeNode n)
                    {
                        foreach (TreeNode c in n.Nodes)
                        {
                            if (!(c.Tag is XmlTree.Element el)) continue;
                            if (el.LocalName == "RelOp") { nested++; if (c.IsExpanded) nestedClosed = false; continue; }
                            if (c.Nodes.Count > 0 && !c.IsExpanded) ownOpen = false;
                            Inspect(c);
                        }
                    }
                    Inspect(sel);
                    Assert.IsTrue(ownOpen, "everything inside the RelOp is unfolded");
                    Assert.IsTrue(nested >= 2 && nestedClosed, "its " + nested + " nested RelOp elements stay closed");

                    // Another operator selected: what the join opened is folded again
                    var leaf = plan.AllOperators.First(o => o.Children.Count == 0 && !ReferenceEquals(o, join));
                    Assert.IsTrue(panel.SelectPlanNode(leaf.Statement.Index, leaf.NodeId));
                    var joinNode = Find(tree.Nodes[0], selEl);
                    var joinOwnStillOpen = joinNode != null && joinNode.Nodes.Cast<TreeNode>().Any(c => c.Tag is XmlTree.Element e && e.LocalName != "RelOp" && c.Nodes.Count > 0 && c.IsExpanded);
                    var leafUnderJoin = false;
                    for (XmlTree.Element? e = (XmlTree.Element)tree.SelectedNode.Tag; e != null; e = e.Value.Parent) if (e.Value == selEl) leafUnderJoin = true;
                    Assert.IsTrue(!joinOwnStillOpen || leafUnderJoin, "what the join selection opened is closed again");
                    Assert.AreEqual(leaf.NodeId.ToString(), ((XmlTree.Element)tree.SelectedNode.Tag).Attribute("NodeId"));
                    Assert.IsTrue(panel.SelectPlanNode(plan.Statements[0].Index, null) && panel.SelectedElement.Value.LocalName.StartsWith("Stmt"), "a statement selection lands on its Stmt element");

                    // Nothing is elided: the longest attribute value is in full on its node's line
                    var root = (XmlTree.Element)tree.Nodes[0].Tag;
                    var all = Enumerable.Range(0, root.Tree.Count).Select(i => new XmlTree.Element(root.Tree, i)).ToList();
                    var longest = all.SelectMany(e => Enumerable.Range(0, e.AttributeCount).Where(i => !e.IsNamespaceDeclaration(i)).Select(i => (Owner: e, Name: e.AttributeLocalName(i), Value: e.AttributeValue(i))))
                        .OrderByDescending(a => a.Value.Length).First();
                    Assert.IsTrue(panel.SelectElement(longest.Owner));
                    var expected = longest.Value.Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ');
                    Assert.IsTrue(tree.SelectedNode.Text.Contains(longest.Name + "=\"" + expected + "\""), "the longest attribute (" + longest.Value.Length + " chars) is on its line in full");
                    Assert.IsFalse(all.Any(e => Find(tree.Nodes[0], e) is TreeNode tn && tn.Text.EndsWith(" ...>")), "no line ends with an elision");

                    // Ctrl+C copies the element as XElement writes it (its namespace declared on it)
                    var doc = XDocument.Parse(xml.TrimStart('﻿', ' ', '\t', '\r', '\n'));
                    Assert.AreEqual(doc.Root.ToString(), root.ToXml(), "the whole document");
                    Assert.AreEqual(doc.Descendants(doc.Root.Name.Namespace + "RelOp").First().ToString(), root.Descendants("RelOp").First().ToXml(), "an operator");
                }
            });
        }

        private static TreeNode Find(TreeNode n, XmlTree.Element el)
        {
            if (n.Tag is XmlTree.Element t && t == el) return n;
            foreach (TreeNode c in n.Nodes) { var f = Find(c, el); if (f != null) return f; }
            return null;
        }

        // Plan of the command line is parsed while the window is built (PlanPreload): the tab that opens the file takes
        // that parse once, a later open parses it again; a file that is not a plan gives its error to the tab
        [TestMethod]
        public void PlanPreload_ParsesAheadOnce_AndTheTabTakesIt()
        {
            var type = typeof(PlanView).Assembly.GetType("ExecutionPlan.Viewer.PlanPreload", true);
            var start = type.GetMethod("Start", BindingFlags.Public | BindingFlags.Static);
            var take = type.GetMethod("Take", BindingFlags.Public | BindingFlags.Static);
            System.Tuple<PlanDocument, byte[]> Take(string file)
            {
                var args = new object[] { file, null, null };
                if (!(bool)take.Invoke(null, args)) return null;
                return System.Tuple.Create(((System.Threading.Tasks.Task<PlanDocument>)args[1]).Result, ((System.Threading.Tasks.Task<byte[]>)args[2]).Result);
            }

            var path = Samples.PathOf(Samples.Example02);
            start.Invoke(null, new object[] { path });
            var taken = Take(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(path), ".", "EXAMPLE_02.sqlplan")); // The same file, however it is written
            Assert.IsNotNull(taken, "the started parse is there for the file");
            Assert.AreEqual(Samples.Plan(Samples.Example02).AllOperators.Count(), taken.Item1.AllOperators.Count(), "the whole plan");
            Assert.IsTrue(taken.Item2.Length > 1000, "and its source, compressed for the XML tab");
            Assert.IsNull(Take(path), "taken once: a later open parses the file again");
            start.Invoke(null, new object[] { System.IO.Path.Combine(Samples.Dir, "no such file.sqlplan") });
            Assert.IsNull(Take(System.IO.Path.Combine(Samples.Dir, "no such file.sqlplan")), "nothing is started for a missing file");

            // File that is not a plan: the parse fails on its worker, the tab gets the exception when it takes it
            var bad = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "not-a-plan-" + System.Guid.NewGuid().ToString("N") + ".sqlplan");
            System.IO.File.WriteAllText(bad, "<html>not a plan</html>");
            try
            {
                start.Invoke(null, new object[] { bad });
                try { Take(bad); Assert.Fail("the parse error reaches the tab"); }
                catch (System.AggregateException e) { Assert.IsInstanceOfType(e.InnerException, typeof(System.FormatException), e.ToString()); }
            }
            finally { System.IO.File.Delete(bad); }

            // LoadFileAsync of a preloaded file shows the plan
            Samples.OnStaThread(() =>
            {
                start.Invoke(null, new object[] { path });
                using (var view = new PlanView(new UserSettings()))
                {
                    var load = view.LoadFileAsync(path);
                    var until = System.DateTime.UtcNow.AddSeconds(20);
                    while (!load.IsCompleted && System.DateTime.UtcNow < until) { DoEvents(); System.Threading.Thread.Sleep(5); }
                    Assert.IsTrue(load.IsCompleted && load.Result, "loaded");
                    Assert.AreEqual(8, view.Plan.Statements.Count, "the preloaded plan is the tab's");
                    Assert.IsNull(Take(path), "the tab took the preloaded parse");
                }
            });
        }

        // All statements switched on and off before the whole plan is laid out: the diagram stays the selected
        // statement's, the late layout is dropped
        [TestMethod]
        public void AllStatements_SwitchedBackAtOnce_KeepsTheStatement()
        {
            Samples.OnStaThread(() =>
            {
                using (var form = new Form())
                {
                    var view = new PlanView(new UserSettings());
                    form.Controls.Add(view);
                    _ = form.Handle; // Never shown
                    var load = view.LoadFileAsync(Samples.PathOf(Samples.Example02));
                    Assert.IsTrue(WaitFor(() => load.IsCompleted) && load.Result, "loaded");
                    _ = view.EnsureDiagramAsync();
                    var diagram = view.Controls.OfType<ExecutionPlan.Render.DiagramView>().Single();
                    Assert.IsTrue(WaitFor(() => diagram.Content != null), "drawn");

                    view.ShowAll = true;
                    view.ShowAll = false;
                    Pump(1000);
                    Assert.AreSame(view.Selected, diagram.Content.Blocks.Single().Statement, "the selected statement alone");
                }
            });
        }

        #endregion

        #region Connections, errors and file association

        // Connection dialog's recent connections: one entry per server and sign-in (newest first, at most MaxRecent),
        // the password only when it is to be remembered, then encrypted for the Windows user
        [TestMethod]
        public void ConnectionHistory_KeepsOneEntryPerServerAndSignIn()
        {
            var settings = new UserSettings();
            var history = new ConnectionHistory(settings);
            history.Add(new SavedConnection { Server = "srv1", Auth = ServerAuth.Windows, Database = "db" });
            history.Add(new SavedConnection { Server = "srv2", Auth = ServerAuth.SqlServer, Login = "app", RememberPassword = true, Password = "s3cret!" });
            history.Add(new SavedConnection { Server = "SRV1", Auth = ServerAuth.Windows, Database = "DB" }); // The same, another spelling
            var all = history.All;
            Assert.AreEqual(2, all.Count, "one entry per server and sign-in");
            Assert.AreEqual("SRV1", all[0].Server, "the newest first");
            Assert.AreEqual("s3cret!", all[1].Password, "a remembered password comes back");
            Assert.IsFalse(settings.Get(ConnectionHistory.Key).Contains("s3cret!"), "but is not in the settings as text");
            Assert.AreEqual(60, all[1].CommandTimeout, "the dialog's defaults");
            history.Add(new SavedConnection { Server = "srv3", MultiSubnet = true, ReadOnlyIntent = true, CommandTimeout = 300, ConnectTimeout = 25 });
            var options = history.All[0];
            Assert.IsTrue(options.MultiSubnet && options.ReadOnlyIntent, "its options come back");
            Assert.AreEqual("300, 25", options.CommandTimeout + ", " + options.ConnectTimeout);
            history.Remove(options);
            var before = new UserSettings();
            before.Set(ConnectionHistory.Key, "srv\t0\t\tdb\t1\t0\t0\t"); // Saved before the options were kept
            var old = new ConnectionHistory(before).All[0];
            Assert.AreEqual("db, 60, 10", old.Database + ", " + old.CommandTimeout + ", " + old.ConnectTimeout);
            history.Remove(all[1]);
            Assert.AreEqual(1, history.All.Count);
            for (var i = 0; i < ConnectionHistory.MaxRecent + 5; i++) history.Add(new SavedConnection { Server = "s" + i });
            Assert.AreEqual(ConnectionHistory.MaxRecent, history.All.Count, "the newest MaxRecent");
            history.Clear();
            Assert.AreEqual(0, history.All.Count, "cleared");
        }

        // Error dialog (an error the viewer did not expect): the message, and the details for a bug report: version,
        // Windows and .NET, where it happened, the exception with its inner one and the stack trace
        [TestMethod]
        public void ErrorForm_ShowsTheDetailsForABugReport()
        {
            Samples.OnStaThread(() =>
            {
                System.Exception error;
                try { throw new System.InvalidOperationException("outer", new System.FormatException("inner")); }
                catch (System.Exception ex) { error = ex; }
                var details = (string)typeof(ErrorForm).GetMethod("Details", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { error, "UI thread" });
                var lines = details.Split('\n').Select(l => l.TrimEnd('\r')).ToList();
                StringAssert.StartsWith(lines[0], "Execution Plan Viewer " + typeof(ErrorForm).Assembly.GetName().Version.ToString(3));
                StringAssert.Contains(lines[1], "Windows", "the system");
                StringAssert.Contains(lines[1], ".NET", "and the runtime");
                StringAssert.EndsWith(lines[3], "UTC, UI thread", "when and where");
                StringAssert.Contains(details, "System.InvalidOperationException: outer ---> System.FormatException: inner", "the exception as .NET writes it");
                StringAssert.Contains(details, nameof(ErrorForm_ShowsTheDetailsForABugReport), "with its stack trace");
                using (var form = (ErrorForm)System.Activator.CreateInstance(typeof(ErrorForm), BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { "It broke.", details }, null))
                {
                    Assert.AreEqual("It broke.", Field<string>(form, "_message"), "the message, kept for the issue's title");
                    Assert.IsFalse(form.Controls.OfType<DevExpress.XtraEditors.LabelControl>().Any(), "no message and no icon over the details");
                    Assert.AreEqual(details, Field<DevExpress.XtraEditors.MemoEdit>(form, "_details").Text);
                    Assert.IsTrue(Field<DevExpress.XtraEditors.MemoEdit>(form, "_details").Properties.ReadOnly);
                    Assert.AreSame(Field<DevExpress.XtraEditors.SimpleButton>(form, "_close"), form.CancelButton, "Esc closes it");
                    Assert.IsTrue(form.FormBorderStyle == FormBorderStyle.FixedSingle && !form.MaximizeBox && !form.MinimizeBox, "a fixed size: not resized, not maximized");
                    foreach (var button in new[] { "_copy", "_report", "_close" })
                    {
                        var b = Field<DevExpress.XtraEditors.SimpleButton>(form, button);
                        Assert.IsNotNull(b.ImageOptions.SvgImage, button + ": an icon");
                        Assert.AreEqual(DevExpress.Utils.DefaultBoolean.False, b.ShowFocusRectangle, button + ": no dotted focus frame");
                    }
                    Assert.AreEqual("&Report issue", Field<DevExpress.XtraEditors.SimpleButton>(form, "_report").Text);

                    // Report issue: the project's new issue form, the message's first line as its title, the details in its body
                    var url = (string)typeof(ErrorForm).GetMethod("IssueUrl", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { "It broke.\n\nMore words.", details });
                    StringAssert.StartsWith(url, OverviewPage.GitHubUrl + "/issues/new?title=It%20broke.&body=");
                    StringAssert.Contains(System.Uri.UnescapeDataString(url), lines[0], "the details in the body");
                    var longUrl = (string)typeof(ErrorForm).GetMethod("IssueUrl", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { "It broke.", new string('x', 20000) });
                    Assert.IsTrue(longUrl.Length < 8000, "cut: GitHub refuses a longer address");
                }
            });
        }

        // .sqlplan from Explorer: the ProgID with the exe's icon and open command, Open with's list, the extension's default
        // only while nobody else holds it; a second start writes nothing. Under a scratch key, not the user's classes
        [TestMethod]
        public void FileAssociation_RegistersTheProgIdAndTakesTheExtensionOnlyWhenFree()
        {
            const string scratch = @"Software\ExecutionPlanViewer.Tests\Classes";
            const string exe = @"C:\Tools\ExecutionPlan.Viewer.exe";
            try
            {
                using (var classes = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(scratch))
                {
                    Assert.IsTrue(FileAssociation.Register(classes, exe, null), "written the first time");
                    using (var command = classes.OpenSubKey(FileAssociation.ProgId + @"\shell\open\command"))
                        Assert.AreEqual("\"" + exe + "\" \"%1\"", command.GetValue(""));
                    using (var icon = classes.OpenSubKey(FileAssociation.ProgId + @"\DefaultIcon"))
                        Assert.AreEqual("\"" + exe + "\",0", icon.GetValue(""));
                    using (var ext = classes.OpenSubKey(FileAssociation.Extension))
                        Assert.AreEqual(FileAssociation.ProgId, ext.GetValue(""), "nobody held .sqlplan: a double click opens it here");
                    using (var with = classes.OpenSubKey(FileAssociation.Extension + @"\OpenWithProgids"))
                        CollectionAssert.Contains(with.GetValueNames(), FileAssociation.ProgId, "one of Open with");
                    Assert.IsFalse(FileAssociation.Register(classes, exe, FileAssociation.ProgId), "nothing to write the next time");
                    Assert.IsTrue(FileAssociation.Register(classes, @"D:\Moved\ExecutionPlan.Viewer.exe", FileAssociation.ProgId), "a moved exe takes its files along");

                    classes.DeleteSubKeyTree(FileAssociation.Extension);
                    FileAssociation.Register(classes, exe, "ssms.sqlplan.20");
                    using (var ext = classes.OpenSubKey(FileAssociation.Extension))
                    {
                        Assert.IsNull(ext.GetValue(""), "Management Studio keeps the double click");
                        using (var with = ext.OpenSubKey("OpenWithProgids")) CollectionAssert.Contains(with.GetValueNames(), FileAssociation.ProgId, "and this is one of Open with");
                    }
                }
            }
            finally { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(@"Software\ExecutionPlanViewer.Tests", false); }
        }

        #endregion
    }
}
