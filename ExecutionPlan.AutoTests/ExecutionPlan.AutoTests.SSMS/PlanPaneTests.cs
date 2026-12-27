using ExecutionPlan.Core;
using ExecutionPlan.Render;
using ExecutionPlan.SSMS;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using static ExecutionPlan.Tests.FormProbe;

// SSMS's control that draws a plan, as PlanHook looks for it: by its name and these members
namespace Microsoft.SqlServer.Management.UI.VSIntegration.Editors.ShowPlan
{
    internal sealed class ShowPlanControl : UserControl
    {
        private readonly List<Control> _graphs = new List<Control>();
        private string _xml;

        public int GraphPanelCount => _graphs.Count;
        public Control GetGraphPanel(int index) => _graphs[index];
        public string GetShowPlanXml() => _xml;

        // Another plan of so many statements; none: cleared
        public void Draw(string xml, int statements)
        {
            foreach (var graph in _graphs) graph.Dispose();
            _graphs.Clear();
            _xml = xml;
            for (var i = 0; i < statements; i++) _graphs.Add(new Panel { Parent = this });
        }
    }
}

namespace ExecutionPlan.Tests
{
    // The extension's pane (PlanPane, PlanView, StatementGrid) in a window of its own, and PlanHook over a control named as SSMS's
    [TestClass]
    public class PlanPaneTests
    {
        // What SSMS gets for USE master, estimated: a plan without operators
        private const string Use = "<ShowPlanXML xmlns=\"http://schemas.microsoft.com/sqlserver/2004/07/showplan\" Version=\"1.564\" Build=\"16.0.1000.6\"><BatchSequence><Batch><Statements>"
            + "<StmtUseDb StatementCompId=\"1\" StatementId=\"1\" StatementText=\"USE master\" StatementType=\"USE DATABASE\" Database=\"[master]\"/></Statements></Batch></BatchSequence></ShowPlanXML>";

        // Plans are read once they stop coming for so long, in ms; here less than in SSMS
        private const int Settled = 25;

        #region Whose plan is shown

        // Batches of a script come one by one, a slow one late: a plan without operators is left to SSMS, the first with some
        // brings ours back, whenever it comes
        [TestMethod]
        public void Batches_ComeOneByOne_OursIsShownOnceThereIsAPlan()
        {
            InWindow(new Size(900, 500), window =>
            {
                var query = Samples.Text(Samples.Example05);
                foreach (var pause in new[] { 0, 10, 60 }) // At once, before a plan is read, after
                    foreach (var script in new[] { new[] { Use, query }, new[] { Use, Use, query, query }, new[] { query, Use }, new[] { Use } })
                    {
                        var what = string.Join(", ", script.Select(p => p == Use ? "USE" : "query")) + ", " + pause + " ms apart: ";
                        var drawn = 0;
                        using (var pane = new PlanPane())
                        {
                            Field<System.Windows.Forms.Timer>(pane, "_settled").Interval = Settled;
                            foreach (var plan in script)
                            {
                                pane.AddPlan(plan, () => drawn++);
                                if (pane.Parent == null) window.Controls.Add(pane);
                                if (pause > 0) Pump(pause);
                            }
                            var queries = script.Count(p => p == query);
                            if (queries > 0) Assert.IsTrue(WaitFor(() => Shown(pane) && PlanOf(pane).Statements.Count == queries, 8), what + "ours, with every query");
                            else Assert.IsTrue(WaitFor(() => ShowsSsms(pane) && drawn == 1, 8), what + "SSMS's, drawn once");
                            Pump(Settled * 2);
                            Assert.AreEqual(queries == 0, ShowsSsms(pane), what + "and so it stays");
                            Assert.IsFalse(pane.ChoseSsms, what + "nobody chose SSMS's");
                        }
                    }
            });
        }

        // SSMS's plan chosen with the link: it stays whatever comes, the next panes come up in it; the link back shows the plans that came since
        [TestMethod]
        public void TheLink_ChoosesWhosePlanIsShown()
        {
            InWindow(new Size(900, 500), window =>
            {
                var query = Samples.Text(Samples.Example05);
                var drawn = 0;
                var pane = new PlanPane();
                pane.AddPlan(query, () => drawn++);
                window.Controls.Add(pane);
                Assert.IsTrue(WaitFor(() => Shown(pane)));
                Assert.AreEqual(0, drawn, "SSMS's is not drawn before it is asked for");

                Link(pane);
                Assert.IsTrue(ShowsSsms(pane) && pane.ChoseSsms && drawn == 1, "SSMS's, drawn now");
                Assert.AreEqual(DockStyle.Bottom, pane.Dock, "ours is a bar under it");
                pane.AddPlan(query, null);
                Pump(400);
                Assert.IsTrue(ShowsSsms(pane), "another plan of the query: SSMS's still");
                using (var next = new PlanPane()) Assert.IsTrue(next.ChoseSsms && ShowsSsms(next), "the next pane comes up in it");

                Link(pane);
                Assert.IsTrue(WaitFor(() => Shown(pane) && PlanOf(pane).Statements.Count == 2), "back to ours, both plans");
                Assert.AreEqual(DockStyle.Fill, pane.Dock);
                Link(pane);
                Assert.AreEqual(1, drawn, "SSMS's again: drawn already");
            });
        }

        // A file that is no plan, or a broken one: left to SSMS; the link, keys and menu over the empty view do nothing wrong
        [TestMethod]
        public void UnreadablePlan_IsLeftToSsms()
        {
            InWindow(new Size(900, 500), window =>
            {
                var whole = Samples.Text(Samples.Example01);
                foreach (var text in new[] { "", "no plan", "<root/>", "<ShowPlanXML", Use, whole.Substring(0, whole.Length / 2) })
                {
                    var what = text.Length > 40 ? text.Substring(0, 40) : text;
                    PreferOurs();
                    var drawn = 0;
                    using (var pane = new PlanPane())
                    {
                        window.Controls.Add(pane);
                        pane.ShowFile(Encoding.UTF8.GetBytes(text), @"C:\plan.sqlplan", () => drawn++);
                        Assert.IsTrue(WaitFor(() => ShowsSsms(pane)), what + ": SSMS's plan");
                        Assert.AreEqual(1, drawn, what);
                        Link(pane);
                        Pump(30);
                        PressKeys(pane);
                        var menu = Field<ContextMenuStrip>(ViewOf(pane), "_diagramMenu");
                        menu.Show(window, 10, 10);
                        Pump(30);
                        menu.Close();
                    }
                }
            });
        }

        // Over a plan SSMS drew itself (Query Store): one pane follows its plans, an unreadable one between them too, and goes with them
        [TestMethod]
        public void PlanHook_FollowsThePlansOfSsmsControl()
        {
            InWindow(new Size(1000, 600), window =>
            {
                using (new PlanHook())
                {
                    var host = new Panel { Dock = DockStyle.Fill, Parent = window };
                    var control = new Microsoft.SqlServer.Management.UI.VSIntegration.Editors.ShowPlan.ShowPlanControl { Dock = DockStyle.Fill };
                    PlanPane Pane() => host.Controls.OfType<PlanPane>().SingleOrDefault();
                    bool Ours(int statements) => Pane() is PlanPane pane && pane.Visible && Shown(pane) && PlanOf(pane).Statements.Count == statements;

                    var many = Samples.Plan(Samples.Actual).Statements.Count;
                    control.Draw(Samples.Text(Samples.Actual), many);
                    host.Controls.Add(control);
                    Assert.IsTrue(WaitFor(() => Ours(many)), "over SSMS's");
                    var first = Pane();
                    control.Draw(Samples.Text(Samples.Example05), 1);
                    Assert.IsTrue(WaitFor(() => Ours(1)), "another plan");
                    control.Draw("no plan", 1);
                    Assert.IsTrue(WaitFor(() => ShowsSsms(first)), "one that cannot be read: SSMS's");
                    control.Draw(Samples.Text(Samples.Actual), many);
                    Assert.IsTrue(WaitFor(() => Ours(many)), "a good one after it: ours again");
                    control.Draw(null, 0);
                    Assert.IsTrue(WaitFor(() => !first.Visible), "cleared");
                    control.Draw(Samples.Text(Samples.Example05), 1);
                    Assert.IsTrue(WaitFor(() => Ours(1)), "and a plan again");
                    Assert.AreSame(first, Pane(), "the same pane throughout");
                }
            });
        }

        #endregion

        #region Sizes

        // The results of a query made lower or higher: the statements take a third at most, so does the user's splitter its part
        [TestMethod]
        public void LowView_LeavesTheDiagramItsRoom()
        {
            InWindow(new Size(1200, 800), window =>
            {
                var pane = Open(window, Samples.Actual);
                var split = Field<SplitContainer>(ViewOf(pane), "_split");
                void Height(int height) { window.ClientSize = new Size(1180, height); Pump(10); }

                Height(760);
                var rows = split.SplitterDistance;
                foreach (var height in new[] { 600, 400, 300, 200, 130, 60, 0, 130, 300 })
                {
                    Height(height);
                    if (split.Panel1Collapsed) Assert.IsTrue(split.Height < 60, height + ": the diagram alone only where there is no room for both");
                    else Assert.IsTrue(split.Panel2.Height >= split.Height / 2, height + ": the diagram has " + split.Panel2.Height + " of " + split.Height);
                }
                Height(760);
                Assert.AreEqual(rows, split.SplitterDistance, "high again: every row");

                split.SplitterDistance = split.Height / 2;
                var own = split.SplitterDistance;
                Height(400);
                Assert.AreEqual(split.Height / 2, split.SplitterDistance, 2, "the user's half stays a half");
                Height(40);
                Height(760);
                Assert.AreEqual(own, split.SplitterDistance, 1, "and is back, from a view too low for the statements too");

                Call(ViewOf(pane), "OnStatementsGridClick", null, null);
                Height(500);
                Assert.IsTrue(split.Panel1Collapsed, "the statements hidden in the menu stay hidden");
                Call(ViewOf(pane), "OnStatementsGridClick", null, null);
                Assert.IsFalse(split.Panel1Collapsed);
            });
        }

        // In a narrow window the last items go, SQL Server's version and the zoom first: nothing is drawn over another, the link that switches stays
        [TestMethod]
        public void NarrowWindow_StatusBarShowsWhatFits()
        {
            InWindow(new Size(1700, 400), window =>
            {
                var pane = Open(window, Samples.Actual);
                var status = Field<StatusStrip>(pane, "_status");
                var link = Field<ToolStripItem>(pane, "_switch");
                List<ToolStripItem> ShownAt(int width)
                {
                    window.ClientSize = new Size(width, 300);
                    Pump(20);
                    var items = status.Items.Cast<ToolStripItem>().Where(i => i.Available && i.Width > 0 && (i is ZoomSlider || !string.IsNullOrEmpty(i.Text))).OrderBy(i => i.Bounds.X).ToList();
                    for (var i = 1; i < items.Count; i++) Assert.IsTrue(items[i].Bounds.X >= items[i - 1].Bounds.Right, width + ": " + items[i - 1].Name + " and " + items[i].Name + " apart");
                    CollectionAssert.Contains(items, link, width + ": the link");
                    return items;
                }
                var all = ShownAt(1700);
                Assert.IsTrue(Field<Array>(pane, "_figures").Cast<ToolStripItem>().Where(f => f.Text.Length > 0).All(all.Contains), "a wide window: every figure");
                foreach (var name in new[] { "_version", "_zoomOut", "_zoomSlider", "_zoomIn", "_zoom" }) CollectionAssert.Contains(all, Field<ToolStripItem>(pane, name), name);
                var before = all.Count;
                foreach (var width in new[] { 1300, 1100, 850, 700, 500, 250 })
                {
                    var now = ShownAt(width);
                    Assert.IsTrue(now.Count < before && now.All(all.Contains), width + ": fewer");
                    before = now.Count;
                }
                CollectionAssert.AreEqual(all, ShownAt(1700), "wide again: all of them");
                Link(pane);
                Assert.IsTrue(status.Items.Cast<ToolStripItem>().Where(i => i.Available && (i is ZoomSlider || !string.IsNullOrEmpty(i.Text))).SequenceEqual(new[] { link }), "under SSMS's plan the link alone");
            });
        }

        #endregion

        #region The view

        // Sorted by any column, both ways, the statement chosen stays; one chosen is the diagram's; keys before a plan do nothing
        [TestMethod]
        public void Statements_SortAndSelect()
        {
            InWindow(new Size(1200, 700), window =>
            {
                using (var empty = new PlanPane { Parent = window }) PressKeys(empty);

                var pane = Open(window, Samples.Actual);
                var view = ViewOf(pane);
                var grid = Field<StatementGrid>(view, "_stmtGrid");
                PlanStatement Selected() => Field<PlanStatement>(view, "_selected");
                var statements = PlanOf(pane).Statements;
                Assert.AreEqual(statements.Count, grid.RowCount);
                Assert.IsTrue(grid.SelectStatement(statements[4]));
                Call(view, "SelectStatement", statements[4]);
                var click = new MouseEventArgs(MouseButtons.Left, 1, 1, 1, 0);
                foreach (DataGridViewColumn column in grid.Columns)
                    for (var way = 0; way < 2; way++)
                    {
                        Call(grid, "OnColumnHeaderMouseClick", new DataGridViewCellMouseEventArgs(column.Index, -1, 1, 1, click));
                        Assert.AreSame(statements[4], Field<PlanStatement>(grid, "CurrentStatement"), column.Name + ": the row");
                        Assert.AreSame(statements[4], Selected(), column.Name + ": the statement shown");
                    }

                foreach (var key in new[] { "ProcessUpKey", "ProcessUpKey", "ProcessDownKey" })
                {
                    var before = Selected();
                    Call(grid, key, Keys.None);
                    Assert.AreNotSame(before, Selected(), key + ": another row");
                    Assert.AreSame(Field<PlanStatement>(grid, "CurrentStatement"), Selected(), key + ": its statement");
                }
                PressKeys(pane);
            });
        }

        // The slider, its buttons, the presets and Ctrl + wheel over the diagram: one zoom, in steps of 10 %, shown by all of them
        [TestMethod]
        public void Zoom_SliderButtonsAndDiagramAgree()
        {
            InWindow(new Size(1700, 500), window =>
            {
                var pane = Open(window, Samples.Actual);
                var view = ViewOf(pane);
                var diagram = Field<DiagramView>(view, "_diagram");
                var slider = Field<ZoomSlider>(pane, "_zoomSlider");
                var bar = (TrackBar)slider.Control;
                void Shows(int percent, string what)
                {
                    Assert.AreEqual(percent / 100.0, diagram.ZoomFactor, 1e-9, what);
                    Assert.AreEqual(percent + "%", Field<ToolStripItem>(pane, "_zoom").Text, what);
                    Assert.AreEqual(percent / 100.0, slider.Zoom, 1e-9, what);
                    Assert.AreEqual(Math.Sign(percent - 100), Math.Sign(bar.Value), what + ": the thumb's half");
                }
                Shows(100, "at first");
                for (var percent = 10; percent <= 500; percent += 10)
                {
                    view.SetZoom(percent / 100.0);
                    Shows(percent, "set");
                    Call(bar, "OnScroll", EventArgs.Empty);
                    Shows(percent, "the thumb's place is this zoom");
                }
                Call(pane, "OnZoomInClick", null, null);
                Shows(500, "no more");
                bar.Value = bar.Minimum;
                Call(bar, "OnScroll", EventArgs.Empty);
                Shows(10, "the thumb at the left end");
                Call(pane, "OnZoomOutClick", null, null);
                Shows(10, "no less");
                Call(pane, "OnZoomInClick", null, null);
                Shows(20, "a step");
                Call(bar, "OnMouseWheel", new HandledMouseEventArgs(MouseButtons.None, 0, 1, 1, 120));
                Shows(30, "the wheel over the slider");

                var presets = Field<ToolStripMenuItem>(view, "_zoomMenu").DropDown;
                var menu = Field<ContextMenuStrip>(view, "_diagramMenu");
                var status = Field<StatusStrip>(pane, "_status");
                var percents = Field<ToolStripItem>(pane, "_zoom");
                void Offered(string what)
                {
                    Call(pane, "OnZoomClick", null, null);
                    var item = status.RectangleToScreen(percents.Bounds);
                    Assert.IsTrue(presets.Visible && presets.Bounds.Bottom <= item.Top && item.Top - presets.Bounds.Bottom < 5 && Math.Abs(presets.Bounds.Right - item.Right) < 5,
                        what + ": the presets " + presets.Bounds + " over " + item);
                }
                Offered("at first");
                presets.Close();
                menu.Show(window, 100, 50);
                Field<ToolStripMenuItem>(view, "_zoomMenu").ShowDropDown();
                Assert.IsTrue(presets.Visible && presets.Bounds.Left >= menu.Bounds.Right - 10 && presets.Bounds.Left < menu.Bounds.Right + 10, "in the diagram's menu beside it");
                menu.Close();
                Offered("after the diagram's menu");
                presets.Items.Cast<ToolStripMenuItem>().Single(i => (int)i.Tag == 150).PerformClick();
                presets.Close();
                Shows(150, "a preset");
                bar.Focus();
                Call(pane, "OnZoomSliderMouseUp", null, null);
                Assert.IsTrue(diagram.Focused, "the keys are the diagram's after the slider");
            });
        }

        // What is chosen in a diagram's menu is the next pane's: each run of a query makes one
        [TestMethod]
        public void MenuChoices_AreTheNextPanes()
        {
            InWindow(new Size(1000, 600), window =>
            {
                var view = ViewOf(Open(window, Samples.Actual));
                bool showAll = view.ShowAll, showGrid = view.ShowGrid, cumulative = view.CumulativeCosts;
                void Toggle() { foreach (var item in new[] { "OnAllStatementsClick", "OnStatementsGridClick", "OnCumulativeCostsClick" }) Call(view, item, null, null); }
                Toggle();
                try
                {
                    using (var next = new PlanPane())
                    {
                        var other = ViewOf(next);
                        Assert.IsTrue(other.ShowAll != showAll && other.ShowGrid != showGrid && other.CumulativeCosts != cumulative);
                    }
                }
                finally { Toggle(); }
            });
        }

        // A pane closed is let go with its plan: a query run again and again makes one each time
        [TestMethod]
        public void ClosedPane_IsLetGo()
        {
            InWindow(new Size(300, 200), other =>
            {
                var panes = Enumerable.Range(0, 5).Select(i => OpenAndClose()).ToList();
                Assert.IsTrue(WaitFor(() => { GC.Collect(); GC.WaitForPendingFinalizers(); return panes.All(p => !p.IsAlive); }, 10), panes.Count(p => p.IsAlive) + " kept");
            });
        }

        // In a method of its own: nothing of the pane stays on the caller's stack
        private static WeakReference OpenAndClose()
        {
            using (var window = new Form { Size = new Size(1000, 600) })
            {
                window.Show();
                var pane = Open(window, Samples.Actual);
                var figure = Field<Array>(pane, "_figures").GetValue(3);
                Call(pane, "OnFigureEnter", figure, EventArgs.Empty);
                Call(pane, "OnFigureHover", figure, EventArgs.Empty); // Its tooltip window
                Pump(20);
                return new WeakReference(pane);
            }
        }

        #endregion

        #region The window and the pane

        // A window of this size on an STA thread; an exception raised by its messages fails the test
        private static void InWindow(Size size, Action<Form> test) => Samples.OnStaThread(() =>
        {
            var failures = new List<Exception>();
            ThreadExceptionEventHandler failed = (s, e) => failures.Add(e.Exception);
            Application.ThreadException += failed;
            PreferOurs();
            try
            {
                using (var window = new Form { Size = size })
                {
                    window.Show();
                    test(window);
                }
            }
            finally
            {
                Application.ThreadException -= failed;
                PreferOurs();
            }
            Assert.AreEqual(0, failures.Count, "nothing failed in the window: " + string.Join("\n", failures));
        });

        // The choice of the link is kept for the next panes
        private static void PreferOurs() => typeof(PlanPane).GetField("_prefersSsms", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, false);

        // A pane with the sample's plan as a file, shown
        private static PlanPane Open(Form window, string sample)
        {
            var pane = new PlanPane();
            window.Controls.Add(pane);
            pane.ShowFile(File.ReadAllBytes(Samples.PathOf(sample)), Samples.PathOf(sample), () => { });
            Assert.IsTrue(WaitFor(() => Shown(pane) && Field<DiagramView>(ViewOf(pane), "_diagram").Content != null), sample + " shown");
            return pane;
        }

        private static PlanView ViewOf(PlanPane pane) => Field<PlanView>(pane, "_view");
        private static PlanDocument PlanOf(PlanPane pane) => ViewOf(pane).Plan;
        private static bool ShowsSsms(PlanPane pane) => Field<bool>(pane, "_showsSsms");
        private static bool Shown(PlanPane pane) => !ShowsSsms(pane) && PlanOf(pane) != null && !Field<bool>(pane, "_loading");
        private static void Link(PlanPane pane) => Call(pane, "OnSwitchClick", null, null);

        // Every key of the diagram's menu; Ctrl+A twice, as it was
        private static void PressKeys(PlanPane pane)
        {
            foreach (var key in new[] { Keys.Control | Keys.A, Keys.Alt | Keys.D1, Keys.Alt | Keys.D2, Keys.Alt | Keys.D3, Keys.Alt | Keys.D4,
                         Keys.Control | Keys.D1, Keys.Control | Keys.D2, Keys.Control | Keys.D3, Keys.Control | Keys.A })
            {
                Call(ViewOf(pane), "ProcessCmdKey", new Message(), key);
                Pump(5);
            }
        }

        #endregion
    }
}
