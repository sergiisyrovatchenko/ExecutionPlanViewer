using System.Collections.Generic;
using System.Data.SqlClient;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ExecutionPlan.Core;
using ExecutionPlan.Core.Diagram;
using ExecutionPlan.Viewer;
using static ExecutionPlan.Tests.FormProbe;

namespace ExecutionPlan.Tests
{
    // Application's windows: the main window with its tabs, panels, menus and zoom, the dialogs, two windows trading
    // tabs and what a closed one leaves in memory. Category Live shows a window for a moment; Tools\CheckCoreRender.cmd
    // leaves it out
    [TestClass]
    public class MainFormTests
    {
        #region Panel headers

        // Grid's filter shows in its panel's header (the designer's Filter and ClearFilter buttons; no filter panel
        // under the rows): its text with an icon and a cross that clears it, an empty spacer without one. Six of the
        // grids have a search box in the header too
        [TestMethod, TestCategory("Live")]
        public void PanelHeaders_ShowTheirGridsFilter()
        {
            WithWindow(form =>
            {
                foreach (var name in new[] { "_statementsPanel", "_readsPanel", "_memoryGrantsPanel", "_operatorsPanel", "_warningsPanel", "_indexesPanel", "_statsPanel", "_waitsPanel", "_parametersPanel" })
                {
                    var tags = Field<DevExpress.XtraBars.Docking.DockPanel>(form, name).CustomHeaderButtons.OfType<DevExpress.XtraBars.Docking.CustomHeaderButton>().Select(b => b.Tag as string).ToList();
                    Assert.IsTrue(tags.Contains("Filter") && tags.Contains("ClearFilter"), name + ": its filter buttons, after the layout is loaded too");
                }
                Assert.AreEqual(DevExpress.XtraGrid.Views.Base.ShowFilterPanelMode.Never, Field<StatementGrid>(form, "_stmtGrid").View.OptionsView.ShowFilterPanelMode, "no filter panel under the rows");
                var searched = Field<System.Collections.Generic.Dictionary<DevExpress.XtraBars.Docking.CustomHeaderButton, Control>>(Field<PanelHeaders>(form, "_headers"), "_boxes").Values.OfType<DevExpress.XtraEditors.SearchControl>().Select(b => b.Client).ToList();
                CollectionAssert.AreEquivalent(new[] { "_stmtGrid", "_grid", "_tableIo", "_stats", "_warnings", "_executionStats" }.Select(g => (object)Field<RowGridControl>(form, g).View.GridControl).ToList(), searched, "the grids searched");
                var panel = Field<DevExpress.XtraBars.Docking.DockPanel>(form, "_readsPanel");
                DevExpress.XtraBars.Docking.CustomHeaderButton Button(string tag) => panel.CustomHeaderButtons.OfType<DevExpress.XtraBars.Docking.CustomHeaderButton>().Single(b => b.Tag as string == tag);
                Assert.IsTrue(Button("Filter").Caption.Length == 0 && !Button("Filter").Enabled && !Button("ClearFilter").Visible, "no filter: the empty spacer");
                var view = Field<TableIoGrid>(form, "_tableIo").View;
                view.ActiveFilterString = "[Operator] = 'Index Seek'";
                Pump(30);
                StringAssert.Contains(Button("Filter").Caption, "Index Seek");
                Assert.IsTrue(Button("Filter").Enabled && Button("ClearFilter").Visible, "the filter and its cross");
                Assert.AreSame(Icon("Filter"), Button("Filter").ImageOptions.SvgImage);
                Call(Field<PanelHeaders>(form, "_headers"), "OnFilterClick", panel, new DevExpress.XtraBars.Docking2010.ButtonEventArgs(Button("ClearFilter")));
                Assert.IsTrue(view.ActiveFilter.IsEmpty && !Button("ClearFilter").Visible && !Button("Filter").Enabled && Button("Filter").Caption.Length == 0, "the cross clears it");
            });
        }

        // Search box goes with its panel: into a floating window and back (DevExpress disposes that window), over a panel
        // sliding out of auto hide (DevExpress allows nothing but panels in its control there), away when it slides back
        [TestMethod, TestCategory("Live")]
        public void SearchBox_FollowsItsPanel()
        {
            WithWindow(form =>
            {
                Call(form, "ResetPanelLayout");
                OpenPlans(form, Samples.Example02);
                Pump(150);
                DevExpress.XtraBars.Docking.DockPanel statements = Field<DevExpress.XtraBars.Docking.DockPanel>(form, "_statementsPanel"), operators = Field<DevExpress.XtraBars.Docking.DockPanel>(form, "_operatorsPanel");
                Control BoxOf(DevExpress.XtraBars.Docking.DockPanel panel) =>
                    Field<System.Collections.Generic.Dictionary<Control, DevExpress.XtraBars.Docking.DockPanel>>(Field<PanelHeaders>(form, "_headers"), "_boxOwners").Single(b => b.Value == panel && b.Key is DevExpress.XtraEditors.SearchControl).Key;
                var box = BoxOf(statements);
                for (var i = 0; i < 2; i++)
                {
                    statements.MakeFloat(new System.Drawing.Point(300, 300));
                    statements.FloatSize = new System.Drawing.Size(900, 400);
                    Pump(150);
                    Assert.IsTrue(box.Visible && box.FindForm() == statements.FloatForm, "in the floating window");
                    statements.DockTo(DevExpress.XtraBars.Docking.DockingStyle.Top);
                    Pump(150);
                    Assert.IsTrue(!box.IsDisposed && box.Visible && box.FindForm() == form, "docked back");
                }

                PlanPanels.Activate(operators);
                Pump(150);
                box = BoxOf(operators);
                var group = operators.RootPanel;
                group.Visibility = DevExpress.XtraBars.Docking.DockVisibility.AutoHide;
                operators.ShowSliding();
                Pump(700);
                Assert.IsTrue(box.Visible && box.FindForm() == form && !(box.Parent is DevExpress.XtraBars.Docking.AutoHideControl), "slid out");
                operators.HideImmediately(); // No messages run: the panel under the mouse would slide out again
                Assert.IsTrue(!(group.Parent is DevExpress.XtraBars.Docking.AutoHideControl) && box.Parent == null, "slid back");
                group.Visibility = DevExpress.XtraBars.Docking.DockVisibility.Visible;
                Pump(150);
                Assert.IsTrue(box.Visible && box.FindForm() == form, "shown for good");
            }, "dock.layout");
        }

        #endregion

        #region Tabs and panels

        // Middle click closes the tab under the mouse alone, not the one that takes its place; the Overview stays
        [TestMethod, TestCategory("Live")]
        public void MiddleClick_ClosesOneTab()
        {
            WithWindow(form =>
            {
                OpenPlans(form, Samples.Example02, Samples.Actual, Samples.Example04, Samples.Example01);
                Pump(150);
                var tabs = Field<DevExpress.XtraBars.TabFormControl>(form, "_planTabs");
                List<DevExpress.XtraBars.TabFormPage> Pages() => tabs.Pages.Cast<DevExpress.XtraBars.TabFormPage>().ToList();
                void MiddleClick(DevExpress.XtraBars.TabFormPage page)
                {
                    var y = tabs.Height / 2;
                    var x = Enumerable.Range(0, tabs.Width).First(i => tabs.ViewInfo.CalcHitInfo(new System.Drawing.Point(i, y)).Page == page) + 30;
                    var at = (System.IntPtr)(y << 16 | x);
                    SendMessage(tabs.Handle, 0x207 /* WM_MBUTTONDOWN */, (System.IntPtr)0x10, at);
                    SendMessage(tabs.Handle, 0x208 /* WM_MBUTTONUP */, System.IntPtr.Zero, at);
                    Pump(90);
                }
                foreach (var selected in new[] { true, false })
                {
                    var before = Pages();
                    tabs.SelectedPage = before[selected ? 2 : 1];
                    Pump(90);
                    MiddleClick(before[2]); // Between two others
                    CollectionAssert.AreEqual(before.Where(p => p != before[2]).ToList(), Pages(), selected ? "the selected tab closed alone" : "another tab closed alone");
                }
                var left = Pages();
                MiddleClick(left[0]);
                CollectionAssert.AreEqual(left, Pages(), "the Overview is not closed");
            });
        }

        // One set of tool panels for the window: they show the active tab's plan, wherever they are; empty on the Overview
        [TestMethod, TestCategory("Live")]
        public void Panels_ShowTheActivePlan()
        {
            WithWindow(form =>
            {
                OpenPlans(form, Samples.Example02, Samples.Actual); // 8 statements and 12
                Pump(150);
                var grid = Field<StatementGrid>(form, "_stmtGrid");
                var tabs = Field<DevExpress.XtraBars.TabFormControl>(form, "_planTabs");
                var views = tabs.Pages.Cast<DevExpress.XtraBars.TabFormPage>().Select(p => p.Tag).OfType<PlanView>().ToList();
                Assert.AreEqual(2, views.Count);
                int Rows() => grid.View.DataRowCount;
                // Selected row of every grid is grey (Theme.GridSelection), focused or not
                var grey = ExecutionPlan.Render.ThemeDrawing.ToColor(Theme.GridSelection);
                foreach (var view in AllControls(form).OfType<DevExpress.XtraGrid.GridControl>().SelectMany(g => g.Views.OfType<DevExpress.XtraGrid.Views.Grid.GridView>()))
                    Assert.IsTrue(view.Appearance.FocusedRow.BackColor == grey && view.Appearance.HideSelectionRow.BackColor == grey, view.GridControl.Parent?.Name + ": the selection grey");

                tabs.SelectedPage = tabs.Pages.Cast<DevExpress.XtraBars.TabFormPage>().First(p => p.Tag == views[0]);
                Pump(90);
                Assert.AreEqual(views[0].Plan.Statements.Count, Rows(), "the Statements panel lists the active plan");
                tabs.SelectedPage = tabs.Pages.Cast<DevExpress.XtraBars.TabFormPage>().First(p => p.Tag == views[1]);
                Pump(90);
                Assert.AreEqual(views[1].Plan.Statements.Count, Rows(), "and the other plan's when its tab is shown");
                Assert.AreNotEqual(views[0].Plan.Statements.Count, views[1].Plan.Statements.Count, "two plans of different sizes");
                var dock = Field<DevExpress.XtraBars.Docking.DockManager>(form, "_dock");
                var shown = dock.Panels.Cast<DevExpress.XtraBars.Docking.DockPanel>().Where(p => p.Count == 0 && p.Visibility != DevExpress.XtraBars.Docking.DockVisibility.Hidden).Select(p => p.Text).Where(t => t != "XML").OrderBy(t => t).ToList();
                // XML panel is as the remembered layout has it: closed by default, opened from the View menu
                Assert.AreEqual(14, shown.Count, "a plan tab has its panels, the Diagram among them: " + string.Join(", ", shown));
                Assert.IsTrue(shown.Contains("Diagram"), "the diagram is a panel too");
                var diagramHost = Field<Control>(form, "_diagramPanelContainer");
                Assert.AreSame(views[1], diagramHost.Controls.OfType<PlanView>().Single(v => v.Visible), "the Diagram panel shows the active tab's plan");
                // Plan tab: Connect in the Statements' header, Refresh in the Indexes' off until the tab has a connection
                DevExpress.XtraBars.Docking.CustomHeaderButton Button(string panel, string tag) => Field<DevExpress.XtraBars.Docking.DockPanel>(form, panel)
                    .CustomHeaderButtons.OfType<DevExpress.XtraBars.Docking.CustomHeaderButton>().Single(b => b.Tag as string == tag);
                Assert.IsTrue(Button("_statementsPanel", "Connect").Visible && Button("_indexesPanel", "Refresh").Visible && !Button("_indexesPanel", "Refresh").Enabled,
                    "a plan tab without a connection: Connect, Refresh off");
                views[1].UseConnection("Data Source=.", "server", "db", 30);
                Field<PlanPanels>(form, "_panels").ShowPlanButtons();
                Assert.IsTrue(Button("_indexesPanel", "Refresh").Enabled, "Refresh on once the tab has a connection");
                StringAssert.Contains(Button("_statementsPanel", "Connect").ToolTip, "server / db", "Connect tells the server chosen");

                tabs.SelectedPage = tabs.Pages[0]; // The Overview: the window's own page, no panels around it
                Pump(90);
                Assert.AreEqual(0, Rows(), "nothing on the Overview");
                // Panels stay where they are (nothing is laid out again), the Overview's page lies over all of them
                var overview = Field<Control>(form, "_overviewContainer");
                Assert.IsTrue(overview.Visible && form.Controls.GetChildIndex(overview) == 0, "the Overview's page is on top");
                var strip = Field<Control>(form, "_planTabs");
                var status = Field<Control>(form, "_statusDockBottom");
                Assert.AreEqual(new System.Drawing.Rectangle(0, strip.Bottom, form.ClientSize.Width, status.Top - strip.Bottom), overview.Bounds, "the Overview takes the window between the tab strip and the status bar");

                tabs.SelectedPage = tabs.Pages.Cast<DevExpress.XtraBars.TabFormPage>().First(p => p.Tag == views[0]); // Back to a plan
                Pump(90);
                var back = dock.Panels.Cast<DevExpress.XtraBars.Docking.DockPanel>().Where(p => p.Count == 0 && p.Visibility != DevExpress.XtraBars.Docking.DockVisibility.Hidden).Select(p => p.Text).Where(t => t != "XML").OrderBy(t => t).ToList();
                CollectionAssert.AreEqual(shown.Select(s => s.Split(' ')[0]).ToList(), back.Select(s => s.Split(' ')[0]).ToList(), "the plan tab gets its panels back");
                Assert.AreEqual(views[0].Plan.Statements.Count, Rows(), "showing its plan");
                // Switch happens behind a curtain (no flicker), lifted once the tab is complete
                Pump(150);
                Assert.IsFalse(Field<bool>(form, "_frozen"), "the curtain is lifted after the switch");
                tabs.SelectedPage = tabs.SelectedPage; // No switch at all
                Pump(150);
                Assert.IsFalse(Field<bool>(form, "_frozen"), "and never left up");

                // Heavy Operators shows what the diagram shows: the statement, or all of them after "All statements"
                var heavy = Field<HeavyOperators>(form, "_heavyOperators");
                int Tiles() => Field<System.Collections.IList>(heavy, "_maps").Cast<object>().Sum(m => ((System.Collections.IList)m.GetType().GetField("Items").GetValue(m)).Count);
                PlanPanels.Activate(Field<DevExpress.XtraBars.Docking.DockPanel>(form, "_heavyOperatorsPanel"));
                Pump(90);
                var one = Tiles();
                Call(form, "SetShowAll", true);
                Pump(150);
                var all = Tiles();
                Assert.IsTrue(all > one, "all statements: the operators of the whole plan (" + one + " -> " + all + " tiles)");
                Call(form, "SetShowAll", false);
                Pump(150);
                Assert.AreEqual(one, Tiles(), "and the statement's again");

                // Its header has a button per figure, with the icon of View > "Percentages by ...": a click hides the
                // figure's tree map or shows it again; the last one shown stays
                var heavyPanel = Field<DevExpress.XtraBars.Docking.DockPanel>(form, "_heavyOperatorsPanel");
                var buttons = heavyPanel.CustomHeaderButtons.OfType<DevExpress.XtraBars.Docking.CustomHeaderButton>().Where(b => b.Tag is string).ToList();
                CollectionAssert.AreEquivalent(new[] { DiagramCostMode.Duration, DiagramCostMode.Cpu, DiagramCostMode.Io, DiagramCostMode.Cost }, buttons.Select(b => (string)b.Tag).ToList());
                Assert.IsTrue(buttons.All(b => b.Visible && b.Enabled && b.Checked), "an actual plan: all four, pressed");
                Assert.AreSame(Field<DevExpress.XtraBars.BarCheckItem>(form, "_percentCpuMenu").ImageOptions.SvgImage,
                    buttons.Single(b => (string)b.Tag == DiagramCostMode.Cpu).ImageOptions.SvgImage, "the menu's icon");
                string Groups() => string.Join(",", Field<System.Collections.IList>(heavy, "_maps").Cast<object>().Select(m => ((TreeMapGroup)m.GetType().GetField("Group").GetValue(m)).Mode));
                var four = Groups();
                void Press(string mode, bool on)
                {
                    var b = buttons.Single(x => (string)x.Tag == mode);
                    b.Checked = on;
                    Call(Field<PanelHeaders>(form, "_headers"), "OnHeavyOperatorsChecked", heavyPanel, new DevExpress.XtraBars.Docking2010.ButtonEventArgs(b));
                    Pump(30);
                }
                Press(DiagramCostMode.Duration, false);
                Assert.AreEqual(four.Replace(DiagramCostMode.Duration + ",", ""), Groups(), "the duration hidden");
                Press(DiagramCostMode.Cpu, false);
                Press(DiagramCostMode.Io, false);
                Press(DiagramCostMode.Cost, false);
                Assert.AreEqual(DiagramCostMode.Cost, Groups(), "the last one stays");
                Assert.IsTrue(buttons.Single(b => (string)b.Tag == DiagramCostMode.Cost).Checked, "pressed");
                foreach (var mode in new[] { DiagramCostMode.Duration, DiagramCostMode.Cpu, DiagramCostMode.Io }) Press(mode, true);
                Assert.AreEqual(four, Groups(), "all four again");
                // Estimated plan has its cost alone: no buttons, the cost's an empty, disabled one keeping the header's height
                Call(Field<PanelHeaders>(form, "_headers"), "UpdateHeavyOperators", false);
                Assert.IsTrue(buttons.All(b => (string)b.Tag == DiagramCostMode.Cost ? b.Visible && !b.Enabled && !b.Checked && b.ImageOptions.SvgImage == null : !b.Visible), "no buttons for an estimated plan");
                Call(Field<PanelHeaders>(form, "_headers"), "UpdateHeavyOperators", true);
                Assert.IsTrue(buttons.All(b => b.Visible && b.Enabled && b.Checked), "and back");

                // Diagram is a panel like the others: in the centre, grouped with the detail panels or floating it
                // shows the active tab's plan
                var diagram = Field<DevExpress.XtraBars.Docking.DockPanel>(form, "_diagramPanel");
                var operators = Field<DevExpress.XtraBars.Docking.DockPanel>(form, "_operatorsPanel");
                var host = Field<Control>(form, "_diagramPanelContainer");
                var pages = tabs.Pages.Cast<DevExpress.XtraBars.TabFormPage>().Where(p => p.Tag is PlanView).ToList();
                PlanView Shown() => host.Controls.OfType<PlanView>().Single(v => v.Visible);
                void CheckBothTabs(string where)
                {
                    foreach (var page in pages)
                    {
                        tabs.SelectedPage = page;
                        Pump(120);
                        Assert.AreSame(page.Tag, Shown(), where + ": the diagram of the tab shown");
                        Assert.IsTrue(AllControls(Shown()).Any(c => c.GetType().Name == "DiagramView" && c.Visible && c.Width > 50 && c.Height > 50), where + ": its diagram is on screen");
                    }
                }

                CheckBothTabs("in the centre");
                // Diagram, Statements and Statement text panels cannot be closed: no button, and a close is refused
                foreach (var name in new[] { "_diagramPanel", "_statementsPanel", "_textPanel" })
                {
                    var panel = Field<DevExpress.XtraBars.Docking.DockPanel>(form, name);
                    Assert.IsFalse(panel.Options.ShowCloseButton, name + ": no close button");
                    panel.Close();
                    Pump(30);
                    Assert.AreNotEqual(DevExpress.XtraBars.Docking.DockVisibility.Hidden, panel.Visibility, name + ": not closed");
                }
                // Nor by the menu of their group: its Close is for the active panel, and missing when that one cannot
                // be closed (it used to close the whole group, Statement text with Properties)
                var text = Field<DevExpress.XtraBars.Docking.DockPanel>(form, "_textPanel");
                var properties = Field<DevExpress.XtraBars.Docking.DockPanel>(form, "_propertiesPanel");
                var group = text.ParentPanel;
                Assert.IsTrue(group != null && group.Tabbed && properties.ParentPanel == group, "Statement text and Properties: tabs of one group");
                foreach (var active in new[] { text, properties })
                {
                    group.ActiveChild = active;
                    var menu = new DevExpress.XtraBars.Docking.DockControllerMenu(group.DockManager.DockController);
                    menu.Init(group);
                    Call(group.DockManager, "RaisePopupMenuShowing", menu, System.Drawing.Point.Empty);
                    var close = DevExpress.XtraBars.Docking.Controller.DockControllerCommand.Close;
                    Assert.IsNull(menu.Find(close, group), active.Text + " active: the group's menu does not close the group");
                    Assert.AreEqual(active == properties, menu.Find(close, active) != null, active.Text + " active: Close for it in the group's menu");
                }
                diagram.DockAsTab(operators); // Dropped on the detail panels' group
                Pump(90);
                PlanPanels.Activate(diagram);
                Pump(60);
                Assert.IsTrue(diagram.ParentPanel != null && diagram.ParentPanel.Tabbed, "grouped with the detail panels");
                CheckBothTabs("in the details group");
                diagram.DockTo(DevExpress.XtraBars.Docking.DockingStyle.Float);
                Pump(90);
                Assert.IsNotNull(diagram.FloatForm, "floating");
                CheckBothTabs("floating");
                form.Close();
            }, "dock.layout");
        }

        // The operator selected in the Heavy Operators is the shown tab's: another tab's while that is shown, its own again on the
        // way back. A closed tab's plan is collected: the panel, never opened here, kept it through the statement selected last
        [TestMethod]
        public void HeavyOperators_SelectTheTabsOperator_AndLetAClosedPlanGo()
        {
            WithWindow(form =>
            {
                var tabs = Field<DevExpress.XtraBars.TabFormControl>(form, "_planTabs");
                var heavy = Field<HeavyOperators>(form, "_heavyOperators");
                var first = ClickInTwoTabs();
                Call(form, "CloseTab", tabs.Pages.Cast<DevExpress.XtraBars.TabFormPage>().First(p => (p.Tag as PlanView)?.Title == Samples.Example01));
                Assert.IsTrue(WaitFor(() => { System.GC.Collect(); System.GC.WaitForPendingFinalizers(); return !first.IsAlive; }, 10), "the closed tab's plan is let go");

                // In a method of its own: nothing of the plan stays on this stack
                System.WeakReference ClickInTwoTabs()
                {
                    var views = OpenPlans(form, Samples.Example01, Samples.Example05);
                    PlanView Of(string sample) => views.Single(v => v.Title == sample);
                    void Show(PlanView view) { tabs.SelectedPage = tabs.Pages.Cast<DevExpress.XtraBars.TabFormPage>().First(p => p.Tag == view); Pump(60); }
                    PlanOperator Click(PlanView view, int at)
                    {
                        Show(view);
                        var op = view.Plan.Statements[0].Operators.ElementAt(at);
                        Call(view, "SelectAsClicked", op.Statement, op.NodeId);
                        return op;
                    }
                    void Selected(PlanOperator op, string what)
                    {
                        Assert.AreSame(op.Statement, Field<PlanStatement>(heavy, "_selectedStatement"), what);
                        Assert.AreEqual(op.NodeId, Field<int?>(heavy, "_selectedNode"), what);
                    }
                    var a = Click(Of(Samples.Example01), 3);
                    var b = Click(Of(Samples.Example05), 1);
                    Selected(b, "the second tab's operator");
                    Show(Of(Samples.Example01));
                    Assert.IsTrue(a.Statement.Plan.IsActual && !b.Statement.Plan.IsActual, "the Operators grid changed its default sort on the way");
                    Assert.AreEqual(a.NodeId, Of(Samples.Example01).XmlTargetNode, "which hands the tab no operator of the other plan");
                    Selected(a, "back on the first tab: its own again");
                    return new System.WeakReference(a.Statement.Plan);
                }
            });
        }

        // A row of the Warnings grid goes to its operator, a "(plan)" one to the statement's node, in the diagram and the XML
        [TestMethod]
        public void Warnings_GoToTheirOperatorOrStatement()
        {
            WithWindow(form =>
            {
                var view = OpenPlans(form, Samples.Example01).Single();
                PlanPanels.Activate(Field<DevExpress.XtraBars.Docking.DockPanel>(form, "_warningsPanel"));
                Pump(60);
                var warnings = Field<WarningsGrid>(form, "_warnings");
                var diagram = AllControls(view).OfType<ExecutionPlan.Render.DiagramView>().Single();
                var handles = Enumerable.Range(0, warnings.View.DataRowCount).ToList();
                PlanWarning Select(System.Func<PlanWarning, bool> match)
                {
                    warnings.View.FocusedRowHandle = handles.First(h => match(((GridRow<PlanWarning>)warnings.View.GetRow(h)).Item));
                    return warnings.CurrentItem;
                }
                foreach (var ofStatement in new[] { false, true, false })
                {
                    var w = Select(x => x.NodeId == null == ofStatement);
                    Assert.AreEqual(w.NodeId ?? ExecutionPlan.Render.DiagramView.StatementNode, Field<int>(diagram, "_selectedNode"), w.Type + ": selected in the diagram");
                    Assert.AreEqual(w.NodeId, view.XmlTargetNode, w.Type + ": and in the XML");
                    Assert.AreSame(w, warnings.CurrentItem, "the row stays");
                }
            });
        }

        // Two windows, one settings: a file opened in either is in the recent files of both and in the saved ones, and the last
        // choice is the one kept, also when a window goes back to what it had before
        [TestMethod]
        public void Windows_ShareTheSettings()
        {
            WithWindow(a =>
            {
                using (var b = new MainForm(new string[0]))
                {
                    b.Show();
                    Pump(60);
                    string[] Recent(MainForm f) => Field<OverviewPage>(f, "_overview").RecentFiles.Take(3).Select(System.IO.Path.GetFileName).ToArray();
                    foreach (var (window, sample) in new[] { (a, Samples.Example01), (b, Samples.Example02), (a, Samples.Example05) }) OpenPlans(window, sample);
                    var newest = new[] { Samples.Example05, Samples.Example02, Samples.Example01 };
                    Assert.IsTrue(WaitFor(() => Recent(a).SequenceEqual(newest)), "the first window's: " + string.Join(", ", Recent(a)));
                    CollectionAssert.AreEqual(newest, Recent(b), "the second window's");

                    Call(a, "SetCostMode", ExecutionPlan.Core.Diagram.DiagramCostMode.Cost);
                    Call(b, "SetCostMode", ExecutionPlan.Core.Diagram.DiagramCostMode.Cpu);
                    Call(a, "SetCostMode", ExecutionPlan.Core.Diagram.DiagramCostMode.Cost);
                    var saved = System.IO.File.ReadAllLines(Field<string>(Field<UserSettings>(a, "_settings"), "_filePath"))
                        .Select(l => l.Split(new[] { '=' }, 2)).ToDictionary(l => l[0], l => System.Text.Encoding.UTF8.GetString(System.Convert.FromBase64String(l[1])));
                    Assert.AreEqual(ExecutionPlan.Core.Diagram.DiagramCostMode.Cost, saved["costMode"], "the last choice is on disk");
                    foreach (var sample in newest) StringAssert.Contains(saved[RecentFiles.Key], sample, "the recent files on disk");
                    b.Close();
                }
            }, "costMode", RecentFiles.Key);
        }

        // Tabs between windows, as dragged: a plan from a file and one from the clipboard go to a window opened the way
        // a dragged tab opens one (OuterFormCreating), and back. The window a plan leaves lets go of it, the other
        // shows it; the Overview stays first in both; the window closed afterwards is collected, held by nothing
        [TestMethod, TestCategory("Live")]
        public void Tabs_MoveBetweenWindows_AndAClosedWindowIsReleased()
        {
            WithWindow(a =>
            {
                DevExpress.XtraBars.TabFormControl Tabs(MainForm f) => Field<DevExpress.XtraBars.TabFormControl>(f, "_planTabs");
                PlanPanels Panels(MainForm f) => Field<PlanPanels>(f, "_panels");
                Control DiagramHost(MainForm f) => Field<Control>(f, "_diagramPanelContainer");
                List<PlanView> Plans(MainForm f) => Tabs(f).Pages.Cast<DevExpress.XtraBars.TabFormPage>().Select(p => p.Tag).OfType<PlanView>().ToList();
                bool OverviewFirst(MainForm f) => Tabs(f).Pages[0].Tag is MainForm owner && ReferenceEquals(owner, f);
                void Move(MainForm from, MainForm to)
                {
                    foreach (var page in Tabs(from).Pages.Cast<DevExpress.XtraBars.TabFormPage>().Where(p => p.Tag is PlanView).ToList())
                    {
                        Tabs(from).Pages.Remove(page); // What the tab strip does with a dragged tab
                        Tabs(to).Pages.Add(page);
                        Tabs(to).SelectedPage = page;
                        Pump(60);
                    }
                }

                Call(a, "OpenFiles", new object[] { new[] { Samples.PathOf(Samples.Example02) } });
                Clipboard.SetText(Samples.Text(Samples.Actual)); // A plan with no file
                Call(a, "PasteFromClipboard");
                WaitFor(() => Plans(a).Count(v => v.Plan != null && !v.IsLoading && v.Selected != null) == 2);
                var plans = Plans(a);
                Assert.AreEqual(2, plans.Count);
                Assert.IsTrue(plans.Any(v => v.FilePath == null), "one of them from the clipboard");

                var weak = MoveOutAndBack(a);
                for (var i = 0; i < 4; i++) { System.GC.Collect(); System.GC.WaitForPendingFinalizers(); Pump(50); }
                Assert.IsFalse(weak.IsAlive, "the window closed after its tabs went back is collected: nothing holds it");
                CollectionAssert.AreEquivalent(plans, Plans(a), "both plans are back in the first window");
                Assert.IsTrue(plans.All(v => ReferenceEquals(v.Parent, DiagramHost(a))), "in its Diagram panel");
                Assert.IsTrue(OverviewFirst(a), "the Overview first");
                a.Close();

                // Second window's part in a method of its own: nothing of it stays on this stack
                System.WeakReference MoveOutAndBack(MainForm first)
                {
                    var e = new DevExpress.XtraBars.OuterFormCreatingEventArgs();
                    Call(first, "OnOuterFormCreating", Tabs(first), e);
                    var b = (MainForm)e.Form;
                    b.Show();
                    Pump(90);
                    var moved = Plans(first);
                    Move(first, b);
                    Assert.AreEqual(0, Plans(first).Count, "the first window has no plan left");
                    CollectionAssert.AreEquivalent(moved, Plans(b), "the second one has both");
                    Assert.IsTrue(moved.All(v => ReferenceEquals(v.Parent, DiagramHost(b))), "in its Diagram panel");
                    Assert.IsNull(Panels(first).View, "the first window's panels let go of them");
                    Assert.AreSame(Tabs(b).SelectedPage.Tag, Panels(b).View, "the second window's panels show its tab");
                    Assert.IsTrue(OverviewFirst(first) && OverviewFirst(b), "each window keeps its Overview, first");
                    Move(b, first);
                    var gone = new System.WeakReference(b);
                    b.Close();
                    Pump(120);
                    return gone;
                }
            });
        }

        #endregion

        #region Panel layout

        // Wide diagram has both scroll bars (the navigator's button is where they meet) wherever its panel is: a panel
        // docked beside it as a tab and back makes it taller than the diagram, and the vertical bar stays. Panel
        // captions have their icons after a layout is loaded
        [TestMethod, TestCategory("Live")]
        public void DiagramCorner_StaysWhenAPanelIsDockedBack()
        {
            WithWindow(form =>
            {
                form.WindowState = FormWindowState.Normal;
                form.Bounds = new System.Drawing.Rectangle(0, 0, 2000, 1100); // The diagram fits in height
                Pump(90);
                Call(form, "ResetPanelLayout");
                DevExpress.XtraBars.Docking.DockPanel Panel(string name) => Field<DevExpress.XtraBars.Docking.DockPanel>(form, name);
                var diagram = Panel("_diagramPanel");
                var xml = Panel("_xmlPanel");
                Assert.IsTrue(diagram.DockManager.DockingOptions.ShowCaptionImage, "the icons in the panels' captions");
                OpenPlans(form, Samples.Example02);
                Pump(150);
                void CheckBars(string where)
                {
                    var view = (ScrollableControl)AllControls(form).First(c => c.GetType().Name == "DiagramView" && c.Visible);
                    Assert.IsTrue(view.HorizontalScroll.Visible && view.VerticalScroll.Visible, where + ": both scroll bars (the navigator's button), " + view.Size + " for " + view.AutoScrollMinSize);
                }
                CheckBars("in the centre");
                PlanPanels.Activate(xml); // Closed in the default layout: opened where it was, in the details group
                Pump(60);
                var group = xml.ParentPanel;
                Assert.IsNotNull(group, "the XML panel opens in the details group");
                xml.DockAsTab(diagram); // Dropped on the diagram: the diagram gets shorter
                Pump(120);
                PlanPanels.Activate(diagram);
                Pump(90);
                CheckBars("beside a tab");
                xml.DockAsTab(group); // And back: the diagram taller again
                Pump(120);
                CheckBars("the panel back");
                form.Close();
            }, "dock.layout");
        }

        // Panels' layout and Format SQL (the Statement text's header button) come back in the next window: a panel
        // moved into another group, the button pressed, the text formatted. Reset window layout puts the panel back
        // where the designer has it and leaves Format SQL pressed; let go, the text is as the plan has it
        [TestMethod, TestCategory("Live")]
        public void PanelLayout_AndFormatSql_AreRememberedAndReset()
        {
            Samples.OnStaThread(() =>
            {
                DevExpress.XtraBars.Docking.DockPanel Panel(MainForm f, string name) => Field<DevExpress.XtraBars.Docking.DockPanel>(f, name);
                DevExpress.XtraBars.Docking.CustomHeaderButton FormatSql(MainForm f) =>
                    Panel(f, "_textPanel").CustomHeaderButtons.OfType<DevExpress.XtraBars.Docking.CustomHeaderButton>().Single(b => b.Tag as string == "FormatSql");
                void Press(MainForm f, bool on)
                {
                    FormatSql(f).Checked = on;
                    Call(f, "OnFormatSqlChecked", Panel(f, "_textPanel"), new DevExpress.XtraBars.Docking2010.ButtonEventArgs(FormatSql(f)));
                    Pump(10);
                }
                string Text(MainForm f) // The text is filled while its panel is on screen
                {
                    PlanPanels.Activate(Panel(f, "_textPanel"));
                    Pump(20);
                    return Field<CodeTextBox>(f, "_statements").Text;
                }
                void OpenPlan(MainForm f) // The panels are around plan tabs (the Overview has none)
                {
                    OpenPlans(f, Samples.Estimated); // A text the formatter changes
                    Pump(90);
                }
                string original, formatted;
                using (KeepSettings("dock.layout", "formatSql")) // Put back as they were
                {
                    using (var form = new MainForm(new string[0]))
                    {
                        form.Show();
                        Pump(90);
                        OpenPlan(form);
                        var text = Panel(form, "_textPanel");
                        Assert.IsTrue(text.ParentPanel != null && text.ParentPanel.Tabbed && ReferenceEquals(text.ParentPanel, Panel(form, "_propertiesPanel").ParentPanel),
                            "by default the statement text is a tab beside the Properties");
                        Assert.AreEqual(DevExpress.XtraBars.Docking.DockingStyle.Left, text.ParentPanel.Dock, "their group left of the diagram");
                        Assert.AreEqual(DevExpress.XtraBars.Docking2010.ButtonStyle.CheckButton, FormatSql(form).Style);
                        original = (AllControls(form).OfType<PlanView>().First().Selected.StatementText ?? "").Replace("\r\n", "\n");
                        formatted = ExecutionPlan.Core.Text.SqlFormatter.Format(original.Replace("\n", "\r\n")).Replace("\r\n", "\n");
                        Assert.AreNotEqual(original, formatted, "the sample's text changes when formatted");
                        Press(form, true);
                        Assert.AreEqual(formatted, Text(form), "pressed: formatted");
                        text.DockAsTab(Panel(form, "_operatorsPanel")); // Grouped with the detail panels
                        Pump(60);
                        Assert.IsTrue(text.ParentPanel != null && text.ParentPanel.Tabbed, "grouped");
                        form.Close(); // Saves the layout
                    }
                    using (var form = new MainForm(new string[0]))
                    {
                        form.Show();
                        Pump(90);
                        OpenPlan(form);
                        var text = Panel(form, "_textPanel");
                        Assert.IsTrue(text.ParentPanel != null && text.ParentPanel.Tabbed && ReferenceEquals(text.ParentPanel, Panel(form, "_operatorsPanel").ParentPanel),
                            "the next window has the statement text in the group of the detail panels");
                        Assert.IsTrue(FormatSql(form).Checked && Text(form) == formatted, "and Format SQL pressed");
                        Call(form, "ResetPanelLayout");
                        Pump(60);
                        text = Panel(form, "_textPanel");
                        Assert.IsTrue(text.ParentPanel != null && ReferenceEquals(text.ParentPanel, Panel(form, "_propertiesPanel").ParentPanel),
                            "after Reset window layout it is beside the Properties again");
                        Assert.AreEqual(DevExpress.XtraBars.Docking.DockingStyle.Left, text.ParentPanel.Dock, "left of the diagram");
                        Assert.AreEqual(10, ((DevExpress.XtraBars.Docking.DockPanel)Panel(form, "_operatorsPanel").ParentPanel).Count, "the detail panels in one group, the XML closed");
                        Assert.IsTrue(FormatSql(form).Checked && Text(form) == formatted, "Reset window layout leaves Format SQL pressed");
                        Press(form, false);
                        Assert.AreEqual(original, Text(form), "let go: as the plan has it");
                        Assert.IsFalse(Field<UserSettings>(form, "_settings").GetBool("formatSql", true), "remembered");
                        form.Close();
                    }
                }
            });
        }

        // Every dock manager has the window's look (DockLayout), the main window's and a compare tab's: captions in the
        // UI font, the panel menu with the window's icons, each panel painting its frame only (DockPanelFrame), also
        // the panels a layout makes later
        [TestMethod, TestCategory("Live")]
        public void DockManagers_HaveTheWindowsLook_TheMainWindowsAndACompareTabs()
        {
            WithWindow(form =>
            {
                var before = Samples.PathOf(Samples.Compare02);
                var after = Samples.PathOf(Samples.Compare01);
                OpenPlans(form, Samples.Compare02, Samples.Compare01);
                Pump(90);
                var mainDock = Field<DevExpress.XtraBars.Docking.DockManager>(form, "_dock");
                AssertDockLook(mainDock, "the main window");

                // Compare tab: a dock manager of its own
                var tabs = Field<DevExpress.XtraBars.TabFormControl>(form, "_planTabs");
                var overview = Field<DevExpress.XtraBars.TabFormPage>(form, "_overviewPage");
                var grid = Field<OverviewPage>(form, "_overview").Grid;
                OverviewEntry Entry(string path) => Enumerable.Range(0, grid.RowCount)
                    .Select(i => grid.View.GetRow(grid.View.GetVisibleRowHandle(i)))
                    .Select(r => (OverviewEntry)r.GetType().GetField("Item").GetValue(r)).First(e => e.FilePath == path);
                void Compare(string a, string b)
                {
                    tabs.SelectedPage = overview;
                    Pump(60);
                    var entryA = Entry(a);
                    grid.SelectItem(e => e == entryA);
                    Pump(10);
                    grid.RowMenu(Entry(b)).Items.Cast<DevExpress.Utils.Menu.DXMenuItem>().First(i => i.Caption.StartsWith("Compare")).GenerateClickEvent();
                    Pump(150);
                }
                Compare(before, after);
                var compares = tabs.Pages.Cast<DevExpress.XtraBars.TabFormPage>().Where(p => p.Tag is CompareView).ToList();
                Assert.AreEqual(1, compares.Count, "a compare tab");
                foreach (var page in compares)
                {
                    tabs.SelectedPage = page;
                    Pump(90);
                    var view = (CompareView)page.Tag;
                    var dock = Field<DevExpress.XtraBars.Docking.DockManager>(view, "_dock");
                    Assert.AreNotSame(mainDock, dock);
                    AssertDockLook(dock, page.Text, autoHide: false);
                    view.ResetLayout(); // The designer's layout loaded again: panels and groups made anew
                    Pump(90);
                    AssertDockLook(dock, page.Text + ", its layout reset", autoHide: false);
                }

                // Main window's layout reset, on a plan tab
                tabs.SelectedPage = tabs.Pages.Cast<DevExpress.XtraBars.TabFormPage>().First(p => p.Tag is PlanView);
                Pump(90);
                Call(form, "ResetPanelLayout");
                Pump(90);
                AssertDockLook(mainDock, "the main window, its layout reset");
                form.Close();
            }, "dock.layout", "compare.layout"); // Put back as they were
        }

        // Tab's menu compares its plan with the one shown, on the Overview with the selected row's; no item for the
        // shown tab itself nor for a compare tab, which has no plan
        [TestMethod, TestCategory("Live")]
        public void TabMenu_ComparesWithThePlanShown()
        {
            WithWindow(form =>
            {
                OpenPlans(form, Samples.Compare02, Samples.Compare01);
                Pump(60);
                var tabs = Field<DevExpress.XtraBars.TabFormControl>(form, "_planTabs");
                var pages = tabs.Pages.Cast<DevExpress.XtraBars.TabFormPage>().Where(p => p.Tag is PlanView).ToList();
                DevExpress.XtraBars.TabFormPage a = pages[0], b = pages[1];
                DevExpress.Utils.Menu.DXMenuItem Compare(DevExpress.XtraBars.TabFormPage page) =>
                    ((DevExpress.Utils.Menu.DXPopupMenu)Call(form, "TabMenu", page, null)).Items.Cast<DevExpress.Utils.Menu.DXMenuItem>()
                        .SingleOrDefault(i => i.Caption.StartsWith("Compare"));

                tabs.SelectedPage = a;
                Pump(60);
                Assert.IsNull(Compare(a), "the plan shown is not compared with itself");
                Assert.AreEqual("Compare with «" + a.Text + "»", Compare(b).Caption);

                tabs.SelectedPage = Field<DevExpress.XtraBars.TabFormPage>(form, "_overviewPage");
                Pump(60);
                Field<OverviewPage>(form, "_overview").Grid.SelectItem(e => e.Tag == b.Tag);
                Pump(10);
                Assert.IsNull(Compare(b), "the selected row's own tab");
                Assert.AreEqual("Compare with «" + b.Text + "»", Compare(a).Caption);

                tabs.SelectedPage = a;
                Pump(60);
                Compare(b).GenerateClickEvent();
                Pump(150);
                var view = tabs.SelectedPage.Tag as CompareView;
                Assert.IsNotNull(view, "the compare tab is shown");
                Assert.AreSame(((PlanView)a.Tag).Plan, view.PlanA, "the plan shown comes first");
                Assert.AreSame(((PlanView)b.Tag).Plan, view.PlanB);
                Assert.IsNull(Compare(a), "a compare tab has no plan to compare with");
                form.Close();
            });
        }

        // autoHide false: a compare tab's, whose panels neither auto-hide nor maximize
        private static void AssertDockLook(DevExpress.XtraBars.Docking.DockManager dock, string who, bool autoHide = true)
        {
            var docking = dock.Controller.AppearancesDocking;
            foreach (var a in new[] { docking.PanelCaption, docking.PanelCaptionActive, docking.FloatFormCaption, docking.FloatFormCaptionActive })
            {
                Assert.AreEqual(Theme.UiFont.Name, a.Font.Name, who + ": the captions' font");
                Assert.AreEqual(Theme.UiSize.Points, a.Font.SizeInPoints, 0.01, who + ": the captions' size");
            }

            // Menu a panel's caption opens, as the dock manager raises it before showing it
            var panel = dock.Panels.Cast<DevExpress.XtraBars.Docking.DockPanel>().First(p => p.Count == 0);
            var menu = new DevExpress.XtraBars.Docking.DockControllerMenu(dock.DockController);
            menu.Init(panel);
            Call(dock, "RaisePopupMenuShowing", menu, System.Drawing.Point.Empty);
            var icons = typeof(MainForm).Assembly.GetType("ExecutionPlan.Viewer.Icons");
            var found = 0;
            foreach (var (command, name) in new[]
            {
                (DevExpress.XtraBars.Docking.Controller.DockControllerCommand.Float, "Float"), (DevExpress.XtraBars.Docking.Controller.DockControllerCommand.Dock, "Dock"),
                (DevExpress.XtraBars.Docking.Controller.DockControllerCommand.AutoHide, "AutoHide"), (DevExpress.XtraBars.Docking.Controller.DockControllerCommand.Close, "Close"),
            })
            {
                var item = menu.Find(command);
                if (item == null) continue;
                found++;
                var icon = icons.GetMethod("Get").Invoke(null, new[] { icons.GetField(name).GetValue(null) });
                Assert.AreSame(icon, item.ImageOptions.SvgImage, who + ": the panel menu's " + name + " wears the window's icon");
            }
            Assert.IsTrue(found >= (autoHide ? 3 : 2), who + ": the panel menu has Float, Dock, Auto Hide (and Close): " + found);
            Assert.AreEqual(autoHide, menu.Find(DevExpress.XtraBars.Docking.Controller.DockControllerCommand.AutoHide) != null, who + ": Auto Hide in the panel menu");
            Assert.AreEqual(autoHide, dock.DockingOptions.ShowAutoHideButton, who + ": the pin in the panels' headers");
            Assert.AreEqual(autoHide, dock.DockingOptions.ShowMaximizeButton, who + ": the maximize button in the panels' headers");

            // Every panel on screen paints its frame only, those made by a layout too
            var shown = dock.Panels.Cast<DevExpress.XtraBars.Docking.DockPanel>().Where(p => p.IsHandleCreated).ToList();
            Assert.IsTrue(shown.Count >= 3, who + ": panels on screen (" + shown.Count + ")");
            foreach (var p in shown)
                Assert.AreEqual("DockPanelFrame", NativeWindow.FromHandle(p.Handle)?.GetType().Name, who + ": the panel «" + p.Text + "» paints its frame only");
        }

        #endregion

        #region Opening a file

        // Curtain over the switch to a new tab stays until the plan's first diagram is drawn. It was lifted as the load
        // began (the load completed the task it waited on), so the empty tab was painted first, on the UI thread,
        // before the parse could start (~100 ms on the first plan, ~30 on the next: "Waiting for a slot" in the status
        // bar's tooltip). The window's second plan is watched: warm, it opens well within ThawAfterMs
        [TestMethod, TestCategory("Live")]
        public void OpenedFile_TheCurtainStaysUntilItsDiagram()
        {
            WithWindow(form =>
            {
                PlanView Loaded(string path)
                {
                    PlanView v = null;
                    WaitFor(() => (v = AllControls(form).OfType<PlanView>().FirstOrDefault(x => x.FilePath == path && x.OpenMs != null)) != null, step: 10);
                    Assert.IsNotNull(v, "opened: " + path);
                    return v;
                }
                Call(form, "OpenFiles", new object[] { new[] { Samples.PathOf(Samples.Example02) } });
                Loaded(Samples.PathOf(Samples.Example02));
                Pump(150);

                var path2 = Samples.PathOf(Samples.Actual);
                Call(form, "OpenFiles", new object[] { new[] { path2 } });
                var view = Field<DevExpress.XtraBars.TabFormControl>(form, "_planTabs").SelectedPage.Tag as PlanView;
                Assert.IsTrue(view != null && view.IsLoading, "the new tab is shown and loading");
                Assert.IsTrue(Field<bool>(form, "_frozen"), "the switch to it is behind the curtain");
                bool? atParse = null, atDiagram = null;
                view.StateChanged += v =>
                {
                    if (atParse == null && v.IsLoading) atParse = Field<bool>(form, "_frozen");
                    if (atDiagram == null && v.OpenMs != null) atDiagram = Field<bool>(form, "_frozen");
                };
                Assert.AreSame(view, Loaded(path2));
                Assert.AreEqual(true, atParse, "the curtain is up while the plan parses: the empty tab is not painted first");
                Assert.AreEqual(true, atDiagram, "and still up when the first diagram is drawn");
                Assert.IsTrue(view.Steps.SlotTaken < 20, "the parse starts at once, no painting before it: " + view.Steps.SlotTaken + " ms");
                Pump(150);
                Assert.IsFalse(Field<bool>(form, "_frozen"), "then lifted");
                form.Close();
            });
        }

        #endregion

        #region Connection dialog

        // Server lists this machine's instances and the recent servers; Recent Connections shows the one the fields
        // hold, another picked fills them; the one button is Connect, Cancel while connecting
        [TestMethod, TestCategory("Live")]
        public void ConnectForm_ListsServersAndFillsFromARecentConnection()
        {
            Samples.OnStaThread(() =>
            {
                var settings = new UserSettings();
                settings.Set("server", "localhost");
                settings.Set("auth", (int)ServerAuth.Windows);
                settings.Set("database", "");
                var history = new ConnectionHistory(settings);
                history.Add(new SavedConnection { Server = "history-srv", Auth = ServerAuth.SqlServer, Login = "app", Database = "Sales", ReadOnlyIntent = true, CommandTimeout = 300 });
                history.Add(new SavedConnection { Server = "localhost" });
                using (var form = new ConnectForm(settings))
                {
                    form.Show();
                    Pump(60);
                    var server = Field<DevExpress.XtraEditors.ComboBoxEdit>(form, "_server");
                    var listed = server.Properties.Items.Cast<object>().Select(o => o.ToString()).ToList();
                    CollectionAssert.IsSubsetOf(ServerBrowser.Local().Select(s => s.Server).ToList(), listed, "this machine's instances");
                    CollectionAssert.Contains(listed, "history-srv", "and the recent servers");
                    Assert.IsInstanceOfType(Field<object>(form, "_database"), typeof(DevExpress.XtraEditors.ComboBoxEdit), "the databases drop down");
                    Assert.IsNull(typeof(ConnectForm).GetField("_connString", BindingFlags.Instance | BindingFlags.NonPublic), "no Connection String tab");

                    var recent = Field<DevExpress.XtraEditors.ImageComboBoxEdit>(form, "_history");
                    Assert.AreEqual(2, recent.Properties.Items.Count, "the recent connections, newest first");
                    Assert.AreEqual("localhost", ((SavedConnection)recent.EditValue).Server, "the one the fields hold shown picked");
                    recent.SelectedIndex = 1;
                    Assert.AreEqual("history-srv", server.Text, "a pick fills the fields");
                    Assert.AreEqual((int)ServerAuth.SqlServer, Field<DevExpress.XtraEditors.ComboBoxEdit>(form, "_auth").SelectedIndex);
                    Assert.AreEqual("app", Field<DevExpress.XtraEditors.TextEdit>(form, "_login").Text);
                    Assert.AreEqual("Sales", Field<DevExpress.XtraEditors.ComboBoxEdit>(form, "_database").Text);
                    Assert.IsTrue(Field<DevExpress.XtraEditors.CheckEdit>(form, "_readOnlyIntent").Checked, "with its options");
                    Assert.AreEqual(300M, Field<DevExpress.XtraEditors.SpinEdit>(form, "_timeout").Value);

                    var footer = Field<TableLayoutPanel>(form, "_footer");
                    CollectionAssert.AreEqual(new[] { "_status", "_ok" },
                        Enumerable.Range(0, footer.ColumnCount).Select(c => footer.GetControlFromPosition(c, 0).Name).ToArray(), "one button: Connect");
                    var ok = Field<DevExpress.XtraEditors.SimpleButton>(form, "_ok");
                    var setBusy = typeof(ConnectForm).GetMethod("SetBusy", BindingFlags.Instance | BindingFlags.NonPublic);
                    var connectImage = ok.ImageOptions.SvgImage;
                    setBusy.Invoke(form, new object[] { true, "" });
                    Assert.AreEqual("Cancel", ok.Text, "while connecting Connect turns into Cancel");
                    Assert.AreNotSame(connectImage, ok.ImageOptions.SvgImage, "with Cancel's icon");
                    Assert.IsTrue(ok.Enabled, "and can be clicked");
                    setBusy.Invoke(form, new object[] { false, "" });
                    Assert.AreEqual("Connect", ok.Text);
                    Assert.AreSame(connectImage, ok.ImageOptions.SvgImage, "Connect's own icon back");
                    form.Close();
                }
            });
        }

        // A click on a tile of Heavy Operators hides its tooltip until the mouse moves: it would cover the operator selected in the diagram
        [TestMethod, TestCategory("Live")]
        public void HeavyOperators_HidesTheTooltip_UntilTheMouseMovesAfterAClick()
        {
            Samples.OnStaThread(() =>
            {
                using (var form = new Form { Width = 1000, Height = 400, ShowInTaskbar = false })
                using (var heavy = new HeavyOperators { Dock = DockStyle.Fill })
                {
                    form.Controls.Add(heavy);
                    form.Show();
                    heavy.LoadStatements(new[] { Samples.Plan(Samples.Actual).Statements.Single(s => s.StatementId == 9) });
                    Pump(60);
                    PlanOperator picked = null;
                    heavy.ItemSelected += (op, kind) => picked = op;
                    var map = Field<System.Collections.IList>(heavy, "_maps")[0];
                    var tile = ((System.Drawing.Rectangle[])map.GetType().GetField("Bounds").GetValue(map))[0];
                    void Mouse(string handler, int x) => Call(heavy, handler, map, new MouseEventArgs(MouseButtons.Left, 1, tile.Left + x, tile.Top + 20, 0));
                    bool Shown() => Field<ExecutionPlan.Render.DiagramTooltipWindow>(heavy, "_tip")?.Visible == true;
                    Mouse("OnTileHover", 20);
                    Assert.IsTrue(Shown(), "the mouse over a tile");
                    Mouse("OnTileClick", 20);
                    Assert.IsNotNull(picked);
                    Assert.IsFalse(Shown(), "the click hides it");
                    Mouse("OnTileHover", 20);
                    Mouse("OnTileHover", 21);
                    Assert.IsFalse(Shown(), "no move, or a tremble");
                    Mouse("OnTileHover", 40);
                    Assert.IsTrue(Shown(), "the mouse moved");
                    form.Close();
                }
            });
        }

        // Read-Only Intent reaches the connection string and is remembered
        [TestMethod]
        public void ConnectForm_AddsTheConnectionOptions_AndRemembersThem()
        {
            Samples.OnStaThread(() =>
            {
                var settings = new UserSettings();
                using (var form = new ConnectForm(settings))
                {
                    SqlConnectionStringBuilder Built() => (SqlConnectionStringBuilder)Call(form, "Builder", true);
                    Field<DevExpress.XtraEditors.ComboBoxEdit>(form, "_server").Text = "srv";
                    Assert.AreEqual(ApplicationIntent.ReadWrite, Built().ApplicationIntent, "read-write by default");
                    Field<DevExpress.XtraEditors.CheckEdit>(form, "_readOnlyIntent").Checked = true;
                    Assert.AreEqual(ApplicationIntent.ReadOnly, Built().ApplicationIntent);
                    Call(form, "SaveSettings");
                }
                Assert.IsTrue(settings.GetBool("readOnlyIntent", false));
                using (var again = new ConnectForm(settings))
                    Assert.IsTrue(Field<DevExpress.XtraEditors.CheckEdit>(again, "_readOnlyIntent").Checked);
            });
        }

        // Spaces around a pasted login reach neither the connection nor the settings; the password is as typed
        [TestMethod]
        public void ConnectForm_TrimsTheLogin_NotThePassword()
        {
            Samples.OnStaThread(() =>
            {
                var settings = new UserSettings();
                using (var form = new ConnectForm(settings))
                {
                    var auth = Field<DevExpress.XtraEditors.ComboBoxEdit>(form, "_auth");
                    foreach (var kind in new[] { ServerAuth.SqlServer, ServerAuth.EntraPassword })
                    {
                        auth.SelectedIndex = (int)kind;
                        Field<DevExpress.XtraEditors.TextEdit>(form, "_login").Text = " app ";
                        Field<DevExpress.XtraEditors.TextEdit>(form, "_password").Text = " secret ";
                        var built = (SqlConnectionStringBuilder)Call(form, "Builder", true);
                        Assert.AreEqual("app", built.UserID, kind.ToString());
                        Assert.AreEqual(" secret ", built.Password, kind.ToString());
                        Assert.AreEqual("app", ((SavedConnection)Call(form, "Current")).Login, kind.ToString());
                    }
                    Call(form, "SaveSettings");
                }
                Assert.AreEqual("app", settings.Get("login"));
            });
        }

        // Another server picked: a database its list (read, or known already) does not have goes, the login's default
        // is used; one it has stays, its name in any case
        [TestMethod]
        public void ConnectForm_AnotherServer_DropsADatabaseItDoesNotHave()
        {
            Samples.OnStaThread(() =>
            {
                using (var form = new ConnectForm(new UserSettings()))
                {
                    var server = Field<DevExpress.XtraEditors.ComboBoxEdit>(form, "_server");
                    var database = Field<DevExpress.XtraEditors.ComboBoxEdit>(form, "_database");
                    var known = Field<System.Collections.Generic.Dictionary<string, string[]>>(form, "_databases");
                    foreach (var (name, databases) in new[] { ("srv-a", new[] { "master", "Sales" }), ("srv-b", new[] { "master" }) })
                    {
                        server.Text = name;
                        known[(string)Call(form, "DatabaseKey")] = databases;
                    }
                    void Pick(string name, string db)
                    {
                        database.EditValue = db;
                        server.Text = name;
                        Call(form, "OnServerPicked", server, System.EventArgs.Empty);
                    }
                    Pick("srv-b", "Sales");
                    Assert.AreEqual("", database.Text, "srv-b has no Sales: none named");
                    Pick("srv-a", "sales");
                    Assert.AreEqual("sales", database.Text, "srv-a has it");
                    Pick("srv-b", "master");
                    Assert.AreEqual("master", database.Text);
                }
            });
        }

        #endregion

        #region Query panel and server tabs

        // Header of the execution stats list: its three boxes are in front of the panels and not moved when it paints
        // again. Each was moved to the front on every paint (a mouse over the header is enough): they traded places,
        // each move painted once more, and the header flickered
        [TestMethod]
        public void StatsHeaderBoxes_StayPutWhenTheHeaderPaints()
        {
            Samples.OnStaThread(() =>
            {
                using (KeepSettings("dock.layout", "dock.layout.stats")) // Put back as they were
                using (var form = new MainForm())
                using (var view = new ExecutionStatsView(new UserSettings(), null, "srv", null, 30))
                {
                    form.Show();
                    Pump(30);
                    Call(form, "NewTab", true, view); // As Get execution stats opens it: the window shown again with the tab
                    Pump(60);
                    var panel = Field<DevExpress.XtraBars.Docking.DockPanel>(form, "_executionStatsPanel");
                    var list = Field<ExecutionStatsPanel>(form, "_statsList");
                    var boxes = new[] { "_databaseBox", "_topBox", "_orderBox" }.Select(n => Field<Control>(list, n)).ToList();
                    Control outer = panel;
                    while (outer.Parent is DevExpress.XtraBars.Docking.DockPanel) outer = outer.Parent;
                    var host = outer.Parent;
                    int[] Order() => boxes.Select(b => host.Controls.GetChildIndex(b)).Concat(new[] { host.Controls.GetChildIndex(outer) }).ToArray();
                    Assert.IsTrue(boxes.All(b => b.Visible && b.Parent == host), "the boxes shown, beside the panel");
                    var first = Order();
                    Assert.IsTrue(first.Take(3).All(i => i < first[3]), "in front of the panel: " + string.Join(", ", first));
                    int paints = 0, moves = 0;
                    var header = panel.ParentPanel ?? panel; // A group draws its active tab's header
                    header.Paint += (s, e) => paints++;
                    host.Layout += (s, e) => { if (e.AffectedProperty == "ChildIndex") moves++; }; // SetChildIndex
                    for (var pass = 0; pass < 4; pass++)
                    {
                        header.Invalidate();
                        header.Update();
                        Pump(10);
                    }
                    Assert.IsTrue(paints >= 4, "the header painted: " + paints);
                    Assert.AreEqual(0, moves, "painted again: no box moved (" + paints + " paints)");
                    CollectionAssert.AreEqual(first, Order(), "the boxes where they were");
                    Assert.AreEqual(6, boxes[1].Left - boxes[0].Right, "6 px between the boxes");
                    Assert.AreEqual(6, boxes[2].Left - boxes[1].Right);
                    form.Close();
                }
            });
        }

        // Server plan tab in the Query panel: it starts with the last plan kind and query, a choice in the header
        // changes the tab's; Get plan has the kind's icon alone, Save is on while there is a query; the editor has the
        // query's menu and goes out of sight with its tab
        [TestMethod]
        public void QueryPanel_ShowsTheTabsQuery_AndItsChoices()
        {
            Samples.OnStaThread(() =>
            {
                var settings = new UserSettings();
                settings.Set("mode", true);
                settings.Set("query", "SELECT 1;");
                using (KeepSettings("dock.layout", "dock.layout.query")) // Put back as they were
                using (var form = new MainForm())
                using (var view = new ServerPlanView(settings, "", "srv", "Sales", 30))
                {
                    Assert.AreEqual("srv / Sales", view.Title, "the tab named after the connection");
                    var panel = Field<QueryPanel>(form, "_query");
                    // Window shown with its server layout: the editor's Visible is its parents' too, and a hidden panel
                    // of a window not shown was visible or not as the tests before left DevExpress
                    form.Show();
                    Pump(30);
                    Call(form, "ShowLayoutOf", view);
                    Assert.AreEqual("SELECT 1;", view.Editor.Text, "the last query");
                    Assert.AreSame(Field<Control>(form, "_queryPanelContainer"), view.Editor.Parent, "the editor in the Query panel");
                    Assert.IsTrue(view.Editor.Visible);
                    Assert.AreSame(Field<object>(form, "_queryMenu"), Field<DevExpress.XtraBars.BarManager>(form, "_statusBars").GetPopupContextMenu(view.Editor), "the query's menu");
                    var buttons = Field<DevExpress.XtraBars.Docking.DockPanel>(form, "_queryPanel").CustomHeaderButtons.OfType<DevExpress.XtraBars.Docking.CustomHeaderButton>().ToList();
                    DevExpress.XtraBars.Docking.CustomHeaderButton Button(string tag) => buttons.Single(b => b.Tag as string == tag);
                    Assert.AreEqual("ACTUAL PLAN", panel.PlanKind.Text, "the actual plan, as last time");
                    Assert.IsFalse(Button("GetPlan").UseCaption, "Get plan: its icon alone");
                    Assert.AreSame(Icon("Actual"), Button("GetPlan").ImageOptions.SvgImage, "the plan kind's icon");
                    Assert.IsTrue(Button("SaveQuery").Enabled, "a query to save");
                    CollectionAssert.AreEqual(new[] { "Connection", "GetPlan", "PlanKind", "OpenQuery", "SaveQuery" }, buttons.AsEnumerable().Reverse().Select(b => b.Tag).OfType<string>().ToList(), "left to right (laid out from the right; the gaps between them aside)");
                    panel.PlanKind.SelectedIndex = 0;
                    Assert.IsFalse(view.Actual, "a choice changes the tab's");
                    Assert.AreSame(Icon("Estimated"), Button("GetPlan").ImageOptions.SvgImage, "and Get plan's icon");
                    view.Editor.Text = "";
                    Assert.IsFalse(Button("SaveQuery").Enabled, "no query: nothing to save");
                    panel.Bind(null);
                    Assert.IsFalse(view.Editor.Visible, "no server plan tab shown: no query");
                    panel.Release(view);
                    Assert.IsNull(view.Editor.Parent, "a tab gone: its editor leaves the panel");
                }
            });
        }

        // Plan tab and server plan tab have a layout each, kept as the user left it: the server's with the Query panel
        // in front of the Statements (at first as high as the Diagram), the plan's without it
        [TestMethod]
        public void ServerPlanTab_HasALayoutOfItsOwn()
        {
            Samples.OnStaThread(() =>
            {
                using (var form = new MainForm())
                using (var plan = new PlanView(new UserSettings()))
                using (var server = new ServerPlanView(new UserSettings(), "", "srv", "", 30))
                {
                    var layout = Field<object>(form, "_layout");
                    string Key() => (string)layout.GetType().GetProperty("Key").GetValue(layout);
                    var query = Field<DevExpress.XtraBars.Docking.DockPanel>(form, "_queryPanel");
                    var statements = Field<DevExpress.XtraBars.Docking.DockPanel>(form, "_statementsPanel");
                    Assert.AreEqual("dock.layout", Key(), "a plan tab's layout first");
                    Assert.AreEqual(DevExpress.XtraBars.Docking.DockVisibility.Hidden, query.Visibility, "no Query panel in it");

                    Call(form, "ShowLayoutOf", server);
                    Assert.AreEqual("dock.layout.query", Key());
                    Assert.AreEqual(DevExpress.XtraBars.Docking.DockVisibility.Visible, query.Visibility, "the Query panel");
                    Assert.IsTrue(query.ParentPanel != null && query.ParentPanel.Tabbed && query.ParentPanel == statements.ParentPanel, "a tab beside the Statements");
                    Assert.AreSame(query, query.ParentPanel.ActiveChild, "in front at first");
                    var diagram = Field<DevExpress.XtraBars.Docking.DockPanel>(form, "_diagramPanel");
                    Assert.IsTrue(System.Math.Abs(query.ParentPanel.Height - diagram.Height) <= 1, "the Query's group and the Diagram half and half: " + query.ParentPanel.Height + " / " + diagram.Height);
                    Assert.AreSame(server.Editor, Field<QueryPanel>(form, "_query").Editor, "the tab's query in it");
                    query.ParentPanel.ActiveChild = statements; // The user brings the Statements forward

                    Call(form, "ShowLayoutOf", plan);
                    Assert.AreEqual("dock.layout", Key());
                    Assert.AreEqual(DevExpress.XtraBars.Docking.DockVisibility.Hidden, query.Visibility, "a plan tab: no Query panel");
                    Assert.AreEqual(DevExpress.XtraBars.Docking.DockVisibility.Visible, statements.Visibility);
                    Assert.IsNull(Field<QueryPanel>(form, "_query").View);

                    Call(form, "ShowLayoutOf", server);
                    Assert.AreEqual(DevExpress.XtraBars.Docking.DockVisibility.Visible, query.Visibility);
                    Assert.AreSame(statements, query.ParentPanel.ActiveChild, "the server's layout as it was left");
                    Field<QueryPanel>(form, "_query").Release(server);
                }
            });
        }

        // Icon of a server tab and its Overview row: the connection's until its plan comes, then the plan's kind; an
        // execution stats tab's is always its own
        [TestMethod]
        public void OverviewRows_OfServerTabs_HaveTheirTabsIcon()
        {
            Samples.OnStaThread(() =>
            {
                using (var plan = new PlanView(new UserSettings()))
                using (var server = new ServerPlanView(new UserSettings(), "", "srv", "", 30))
                using (var stats = new ExecutionStatsView(new UserSettings(), "", "srv", "", 30))
                {
                    var entryOf = typeof(MainForm).GetMethod("EntryOf", BindingFlags.NonPublic | BindingFlags.Static, null, new[] { typeof(PlanView) }, null);
                    string Icon(PlanView v) => ((OverviewEntry)entryOf.Invoke(null, new object[] { v })).Icon;
                    Assert.IsNull(Icon(plan), "a plan's kind, once it comes");
                    Assert.AreEqual("Connect", Icon(server), "a server tab before its plan comes");
                    Assert.AreEqual("ExecutionStats", Icon(stats), "an execution stats tab whatever plan it shows");
                    var kindOf = typeof(MainForm).GetMethod("KindOf", BindingFlags.NonPublic | BindingFlags.Static);
                    _ = server.LoadPlanAsync(Samples.Text(Samples.Actual), "srv", null);
                    Assert.IsTrue(WaitFor(() => server.Plan != null), "the server's plan came");
                    Assert.AreEqual("Actual", kindOf.Invoke(null, new object[] { server }), "the tab shows the plan's kind then");
                    Assert.IsNull(Icon(server), "and so does its row");
                }
            });
        }

        // Execution stats tab has a layout of its own: its list in front of the Statements (at first as high as the
        // Diagram), no Query panel; a server tab has the Query and no list, a plan tab neither. A change to it is kept
        // and leaves the other two as they were
        [TestMethod]
        public void ExecutionStatsTab_HasALayoutOfItsOwn()
        {
            Samples.OnStaThread(() =>
            {
                using (KeepSettings("dock.layout", "dock.layout.query", "dock.layout.stats")) // Put back as they were
                using (var form = new MainForm())
                using (var plan = new PlanView(new UserSettings()))
                using (var server = new ServerPlanView(new UserSettings(), "", "srv", "", 30))
                using (var stats = new ExecutionStatsView(new UserSettings(), "", "srv", "", 30))
                {
                    var layout = Field<object>(form, "_layout");
                    string Key() => (string)layout.GetType().GetProperty("Key").GetValue(layout);
                    var query = Field<DevExpress.XtraBars.Docking.DockPanel>(form, "_queryPanel");
                    var list = Field<DevExpress.XtraBars.Docking.DockPanel>(form, "_executionStatsPanel");
                    var statements = Field<DevExpress.XtraBars.Docking.DockPanel>(form, "_statementsPanel");
                    var hidden = DevExpress.XtraBars.Docking.DockVisibility.Hidden;
                    Assert.AreEqual(hidden, list.Visibility, "a plan tab's layout: no list");

                    Call(form, "ShowLayoutOf", stats);
                    Assert.AreEqual("dock.layout.stats", Key());
                    Assert.AreNotEqual(hidden, list.Visibility, "the list");
                    Assert.AreEqual(hidden, query.Visibility, "no Query panel");
                    Assert.IsTrue(list.ParentPanel != null && list.ParentPanel.Tabbed && list.ParentPanel == statements.ParentPanel, "a tab beside the Statements");
                    Assert.AreEqual(0, list.Index, "the first tab");
                    Assert.AreSame(list, list.ParentPanel.ActiveChild, "in front at first");
                    var diagram = Field<DevExpress.XtraBars.Docking.DockPanel>(form, "_diagramPanel");
                    Assert.IsTrue(System.Math.Abs(list.ParentPanel.Height - diagram.Height) <= 1, "the list's group and the Diagram half and half: " + list.ParentPanel.Height + " / " + diagram.Height);
                    Assert.AreSame(stats, Field<ExecutionStatsPanel>(form, "_statsList").View, "the tab's list in it");
                    list.ParentPanel.ActiveChild = statements; // The user brings the Statements forward

                    Call(form, "ShowLayoutOf", server);
                    Assert.AreEqual("dock.layout.query", Key());
                    Assert.AreEqual(hidden, list.Visibility, "a server tab: no list");
                    Assert.AreSame(query, query.ParentPanel.ActiveChild, "the server's layout untouched: its Query in front");
                    Assert.IsNull(Field<ExecutionStatsPanel>(form, "_statsList").View);

                    Call(form, "ShowLayoutOf", plan);
                    Assert.AreEqual("dock.layout", Key());
                    Assert.IsTrue(list.Visibility == hidden && query.Visibility == hidden, "a plan tab: neither");

                    Call(form, "ShowLayoutOf", stats);
                    Assert.AreNotEqual(hidden, list.Visibility);
                    Assert.AreSame(statements, list.ParentPanel.ActiveChild, "the stats layout as it was left");
                    Field<QueryPanel>(form, "_query").Release(server);
                    Field<ExecutionStatsPanel>(form, "_statsList").Release(stats);
                }
            });
        }

        // .sql file opened into the query: UTF-8 and UTF-16 with or without a BOM and the ANSI code page of an older tool
        // come back as written, coloured
        [TestMethod]
        public void QueryPanel_OpensAScript_InAnyOfItsEncodings()
        {
            Samples.OnStaThread(() =>
            {
                const string script = "-- Привет, café\r\nSELECT N'Ünï' AS x;\r\n";
                var dir = Path.Combine(Path.GetTempPath(), "ExecutionPlanViewerTests-" + System.Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(dir);
                try
                {
                    var files = new Dictionary<string, byte[]>
                    {
                        ["utf8"] = new System.Text.UTF8Encoding(false).GetBytes(script),
                        ["utf8 bom"] = new System.Text.UTF8Encoding(true).GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(script)).ToArray(),
                        ["utf16 bom"] = System.Text.Encoding.Unicode.GetPreamble().Concat(System.Text.Encoding.Unicode.GetBytes(script)).ToArray(),
                        ["utf16"] = System.Text.Encoding.Unicode.GetBytes(script),
                        ["utf16 big-endian"] = System.Text.Encoding.BigEndianUnicode.GetBytes(script),
                    };
                    var ansi = System.Text.Encoding.Default;
                    var ansiText = ansi.GetString(ansi.GetBytes(script)); // What the code page can hold of it
                    files["ansi"] = ansi.GetBytes(script);
                    using (var form = new MainForm())
                    using (var view = new ServerPlanView(new UserSettings(), "", "srv", "", 30))
                    {
                        var panel = Field<QueryPanel>(form, "_query");
                        panel.Bind(view);
                        var query = view.Editor;
                        foreach (var kv in files)
                        {
                            var path = Path.Combine(dir, kv.Key.Replace(' ', '-') + ".sql");
                            File.WriteAllBytes(path, kv.Value);
                            panel.LoadFile(path);
                            var expected = (kv.Key == "ansi" ? ansiText : script).Replace("\r\n", "\n");
                            Assert.AreEqual(expected, query.Text, kv.Key);
                            StringAssert.Contains(query.Rtf, "\\cf", kv.Key + ": coloured");
                        }
                        panel.Release(view);
                    }
                }
                finally { Directory.Delete(dir, true); }
            });
        }

        // Re-colouring the query as it is typed keeps its undo: Ctrl+Z takes back the typing, Ctrl+Y brings it again, the colours
        // are no step. Format SQL is a step, undone without the whole text selected; the menu's Undo is off with nothing to undo
        [TestMethod]
        public void QueryPanel_UndoesTheTyping_AfterTheHighlighting()
        {
            Samples.OnStaThread(() =>
            {
                using (var form = new MainForm())
                using (var view = new ServerPlanView(new UserSettings(), "", "srv", "", 30))
                {
                    var panel = Field<QueryPanel>(form, "_query");
                    panel.Bind(view);
                    var query = view.Editor;
                    var undo = Field<DevExpress.XtraBars.BarButtonItem>(form, "_queryUndoMenu");
                    Call(panel, "OnMenuBeforePopup", null, new System.ComponentModel.CancelEventArgs());
                    Assert.IsFalse(undo.Enabled, "no edits yet: Undo off");
                    var before = query.Text;
                    query.Select(query.TextLength, 0);
                    foreach (var ch in "\tabc") SendMessage(query.Handle, 0x102 /* WM_CHAR */, (System.IntPtr)ch, System.IntPtr.Zero);
                    SyntaxHighlighter.Rehighlight(query, ExecutionPlan.Core.Text.SyntaxLanguage.Sql); // What the live highlighting does 350 ms later
                    StringAssert.Contains(query.Rtf, "\\cf", "coloured");
                    Assert.IsTrue(query.CanUndo, "the typing is still in the undo");
                    query.Undo();
                    Assert.AreEqual(before, query.Text, "Ctrl+Z: the typing taken back");
                    query.Redo();
                    Assert.AreEqual(before + "\tabc", query.Text, "Ctrl+Y: the typing again");

                    var typed = query.Text;
                    panel.Format();
                    Assert.AreNotEqual(typed, query.Text, "formatted");
                    Call(panel, "OnMenuBeforePopup", null, new System.ComponentModel.CancelEventArgs());
                    Assert.IsTrue(undo.Enabled, "Undo on after Format SQL");
                    panel.Undo();
                    Assert.AreEqual(typed, query.Text, "Undo: the text before Format SQL");
                    Assert.AreEqual(0, query.SelectionLength, "Undo: the text put back, not selected");
                    query.Redo();
                    Assert.AreEqual(0, query.SelectionLength, "Redo: Format SQL again, nothing selected");
                    panel.Release(view);
                }
            });
        }

        // A long coloured query replaced, whole or from its start: at once (200 KB took 7 s), coloured again, one step of the undo
        [TestMethod]
        public void QueryPanel_ReplacesALongQueryAtOnce()
        {
            Samples.OnStaThread(() =>
            {
                using (var form = new MainForm())
                using (var view = new ServerPlanView(new UserSettings(), "", "srv", "", 30))
                {
                    var panel = Field<QueryPanel>(form, "_query");
                    panel.Bind(view);
                    var query = view.Editor;
                    query.Text = string.Concat(Enumerable.Repeat("select a, 'b' from t where c = 1 and d in (2, 3) -- e\n", 3700));
                    SyntaxHighlighter.Rehighlight(query, ExecutionPlan.Core.Text.SyntaxLanguage.Sql);
                    var before = query.Text;
                    foreach (var replace in new System.Action[] { panel.Format, () => { query.Select(0, query.TextLength / 2); panel.Comment(true); } })
                    {
                        var clock = System.Diagnostics.Stopwatch.StartNew();
                        replace();
                        Assert.IsTrue(clock.ElapsedMilliseconds < 3000, "at once: " + clock.ElapsedMilliseconds + " ms");
                        Assert.AreNotEqual(before, query.Text, "replaced");
                        StringAssert.Contains(query.Rtf, "\\cf2", "coloured again");
                        panel.Undo();
                        Assert.AreEqual(before, query.Text, "one step of the undo");
                        SyntaxHighlighter.Rehighlight(query, ExecutionPlan.Core.Text.SyntaxLanguage.Sql);
                    }
                    panel.Release(view);
                }
            });
        }

        // Comment Out and Uncomment (Ctrl+K, Ctrl+C and Ctrl+K, Ctrl+U): the selected lines or the caret's, "--" at
        // their least indent, blank ones left; a selection ending at a line's start leaves that line; one undo step each
        [TestMethod]
        public void QueryPanel_CommentsTheLinesOutAndBack()
        {
            Samples.OnStaThread(() =>
            {
                using (var form = new MainForm())
                using (var view = new ServerPlanView(new UserSettings(), "", "srv", "", 30))
                {
                    var panel = Field<QueryPanel>(form, "_query");
                    panel.Bind(view);
                    var query = view.Editor;
                    const string text = "select a\n    from t\n\n  where b = 1\ngo";
                    query.Text = text;
                    query.Select(text.IndexOf("rom", System.StringComparison.Ordinal), text.IndexOf("go", System.StringComparison.Ordinal) - text.IndexOf("rom", System.StringComparison.Ordinal));
                    panel.Comment(true);
                    Assert.AreEqual("select a\n  --  from t\n\n  --where b = 1\ngo", query.Text, "the selected lines out, at their least indent; go left");
                    Assert.AreEqual("  --  from t\n\n  --where b = 1", query.SelectedText, "the lines selected");
                    panel.Comment(false);
                    Assert.AreEqual(text, query.Text, "uncommented");
                    query.Undo();
                    Assert.AreEqual("select a\n  --  from t\n\n  --where b = 1\ngo", query.Text, "Uncomment one step of the undo");
                    query.Undo();
                    Assert.AreEqual(text, query.Text, "Comment Out one step of the undo");
                    query.Select(3, 0);
                    panel.Comment(true);
                    Assert.AreEqual("--" + text, query.Text, "no selection: the caret's line");
                    panel.Release(view);
                }
            });
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern System.IntPtr SendMessage(System.IntPtr hWnd, int msg, System.IntPtr wParam, System.IntPtr lParam);

        #endregion

        #region Figures, zoom and cleared tabs

        // View > Percentages by ...: four exclusive items of the menu itself (no submenu), the one in force checked; a
        // choice reaches every tab and is remembered
        [TestMethod, TestCategory("Live")]
        public void PercentagesMenu_SetsTheModeOfEveryTab()
        {
            WithWindow(form =>
            {
                const BindingFlags any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
                var settings = Field<UserSettings>(form, "_settings");
                var views = OpenPlans(form, Samples.Example02, Samples.Actual);
                DevExpress.XtraBars.BarCheckItem Item(string name) => Field<DevExpress.XtraBars.BarCheckItem>(form, name);
                var items = new[] { Item("_percentDurationMenu"), Item("_percentCpuMenu"), Item("_percentIoMenu"), Item("_percentCostMenu") };
                CollectionAssert.AreEquivalent(DiagramCostMode.All, items.Select(i => (string)i.Tag).ToArray(), "one item per mode");
                Assert.IsTrue(items.All(i => i.GroupIndex == items[0].GroupIndex && i.GroupIndex != 0), "exclusive choices");
                var viewMenu = Field<DevExpress.XtraBars.PopupMenu>(form, "_viewMenu");
                // Menu as "name name | name ...": its items by name, a bar where a group begins
                string Map(System.Collections.IEnumerable menu) => string.Join(" ", menu.Cast<DevExpress.XtraBars.BarItemLink>().Select(l => (l.BeginGroup ? "| " : "") + l.Item.Name));
                // Left of the tabs (all from the designer): Connect to server, Open, then View; Get execution stats has
                // only its shortcut and the Overview's command
                DevExpress.XtraBars.BarButtonItem Button(string name) => Field<DevExpress.XtraBars.BarButtonItem>(form, name);
                var tabs = Field<DevExpress.XtraBars.TabFormControl>(form, "_planTabs");
                Assert.AreEqual("_connectMenu _openMenu _viewButton", Map(tabs.TabLeftItemLinks));
                Assert.IsNull(Button("_openMenu").DropDownControl, "Open opens alone");
                Assert.AreSame(viewMenu, Button("_viewButton").DropDownControl);
                var arrows = new[] { Item("_arrowActualRowsMenu"), Item("_arrowEstimatedRowsMenu") };
                CollectionAssert.AreEqual(DiagramArrowMode.All, arrows.Select(i => (string)i.Tag).ToArray(), "one item per arrow mode, in their order");
                Assert.IsTrue(arrows.All(i => i.GroupIndex == arrows[0].GroupIndex && i.GroupIndex != 0 && i.GroupIndex != items[0].GroupIndex), "exclusive choices of their own");
                // View menu: the Overview tab; the panels, Properties first, then in the order of their tabs; Reset window
                // layout. What a diagram shows is chosen in its own menu
                Assert.AreEqual("_overviewMenu | _propertiesMenu _heavyOperatorsMenu _operatorsMenu _readsMenu _memoryGrantsMenu _waitsMenu _statsMenu _parametersMenu _missingIndexesMenu _warningsMenu _indexesMenu _xmlMenu"
                    + " | _resetLayoutMenu", Map(viewMenu.ItemLinks));
                Assert.IsTrue(viewMenu.ItemLinks.Cast<DevExpress.XtraBars.BarItemLink>().Skip(1).Take(12).All(l => l.Item.ItemShortcut == DevExpress.XtraBars.BarShortcut.Empty), "the panels have no shortcut");
                // Diagram's right-click menu: one for the window (none in each tab): All statements, the percentages
                // (Duration first), the arrow modes, Show Cumulative Costs, the zoom, the steps to the heaviest operators, the folding and
                // Open in Browser
                var diagramMenu = Field<DevExpress.XtraBars.PopupMenu>(form, "_diagramMenu");
                var links = diagramMenu.ItemLinks.Cast<DevExpress.XtraBars.BarItemLink>().ToList();
                Assert.AreEqual("_allStatementsMenu | _percentDurationMenu _percentCpuMenu _percentIoMenu _percentCostMenu | _arrowActualRowsMenu _arrowEstimatedRowsMenu"
                    + " | _cumulativeCostsMenu | _zoomSubMenu _zoomActualSizeMenu | _heaviestDurationMenu _heaviestCpuMenu _heaviestReadsMenu _heaviestCostMenu"
                    + " | _compactPlanMenu _expandAllMenu _collapseAllMenu | _openInBrowserMenu", Map(diagramMenu.ItemLinks));
                CollectionAssert.AreEqual(new[] { "&Zoom", "&Actual size (100%)",
                    "Heaviest by &Duration", "Heaviest by CP&U", "Heaviest by &I/O", "Heaviest by Es&timated Cost",
                    "Compact &plan", "&Expand all", "&Collapse all", "Open in &Browser" }, links.Skip(8).Select(l => l.Item.Caption).ToArray());
                Assert.AreEqual("Show Cumulative Costs", links[7].Item.Caption, "as Plan Explorer names it");
                Assert.AreEqual(100, links[9].Item.Tag, "the 100 % preset");
                var zoom = ((DevExpress.XtraBars.BarSubItem)links[8].Item).ItemLinks.Cast<DevExpress.XtraBars.BarItemLink>().Select(l => l.Item).ToArray();
                CollectionAssert.AreEqual(Field<DevExpress.XtraBars.PopupMenu>(form, "_zoomMenu").ItemLinks.Cast<DevExpress.XtraBars.BarItemLink>().Select(l => l.Item).ToArray(), zoom, "the status bar's presets themselves");
                Assert.IsNull(typeof(PlanView).GetField("_zoomMenu", any), "no menu of its own in a tab");
                Call(form, "OnViewDiagramMenuRequested", views[0], Cursor.Position); // A right click on the diagram
                Pump(30);
                Assert.IsTrue(links.Take(8).All(l => l.Visible && l.Item.Enabled), "an actual plan: every mode to choose from");
                Assert.IsTrue(links.Last().Visible, "Open in Browser on a plan tab");
                Assert.AreEqual("100%", zoom.Cast<DevExpress.XtraBars.BarCheckItem>().Single(i => i.Checked).Caption, "the current zoom checked");
                diagramMenu.HidePopup();
                // Browser page's menu (WebDiagram.ContextMenu) is this one, its captions, groups and shortcuts; without
                // the zoom, All statements (the page shows every statement) and Open in Browser, and without the folds' Ctrl+1 .. Ctrl+3
                // (the browser keeps them for its tabs)
                var web = ExecutionPlan.Render.WebDiagram.ContextMenu;
                var native = links.Where(l => !(l.Item is DevExpress.XtraBars.BarSubItem) && l.Item.Tag as int? != 100 && l.Item.Name != "_allStatementsMenu" && l.Item.Name != "_openInBrowserMenu").ToList();
                CollectionAssert.AreEqual(native.Select(l => l.Item.Caption).ToArray(), web.Select(i => i.Caption).ToArray());
                CollectionAssert.AreEqual(native.Select(l => (l.Item as DevExpress.XtraBars.BarButtonItem)?.ShortcutKeyDisplayString ?? "")
                    .Select(s => s.StartsWith("Ctrl+") ? "" : s).ToArray(), web.Select(i => i.Shortcut ?? "").ToArray());
                CollectionAssert.AreEqual(new[] { 4, 6, 7, 11 }, web.Select((i, k) => i.BeginGroup ? k : -1).Where(k => k >= 0).ToArray(), "the lines of the menu, the zoom's aside");

                // Heaviest by ...: the first step goes to the heaviest operator, the next ones on (the item keeps its
                // name); another operator selected starts again from the heaviest
                var kinds = new[] { ShareKind.Duration, ShareKind.Cpu, ShareKind.Reads, ShareKind.Cost };
                var heavy = kinds.First(k => views[0].Heaviest.Of(k).Count >= 2);
                views[0].Heaviest.Next(heavy);
                Assert.AreEqual(0, views[0].Heaviest.Position(heavy), "the heaviest first");
                views[0].Heaviest.Next(heavy);
                Assert.AreEqual(1, views[0].Heaviest.Position(heavy), "then the next one");
                for (var i = 2; i < views[0].Heaviest.Of(heavy).Count; i++) views[0].Heaviest.Next(heavy);
                Assert.AreEqual(views[0].Heaviest.Of(heavy).Count - 1, views[0].Heaviest.Position(heavy), "on the last");
                views[0].Heaviest.Next(heavy);
                Assert.IsNull(views[0].Heaviest.Kind, "a step past the last forgets them");
                views[0].Heaviest.Next(heavy);
                Assert.AreEqual(0, views[0].Heaviest.Position(heavy), "the next one starts at the heaviest again");
                Call(form, "OnViewDiagramMenuRequested", views[0], Cursor.Position);
                Pump(30);
                StringAssert.StartsWith(links.Single(l => l.Item.Name == "_heaviest" + heavy + "Menu").Item.Caption, "Heaviest by ", "the item keeps its name");
                diagramMenu.HidePopup();
                views[0].Highlight(views[0].Selected, ExecutionPlan.Render.DiagramView.StatementNode);
                Assert.AreEqual(-1, views[0].Heaviest.Position(heavy), "another selection starts again");
                // Diagram panel's header while the steps go on: on the heaviest the top three ("a → b → c"), past it
                // "previous ← current → next"; a click steps there; gone once another operator is selected
                var active = (PlanView)form.GetType().GetProperty("Active", Members | BindingFlags.DeclaredOnly).GetValue(form);
                var diagramPanel = Field<DevExpress.XtraBars.Docking.DockPanel>(form, "_diagramPanel");
                var header = diagramPanel.CustomHeaderButtons.OfType<DevExpress.XtraBars.Docking.CustomHeaderButton>().Where(b => b.Tag is int).OrderBy(b => (int)b.Tag).ToArray();
                Assert.AreEqual(3, header.Length, "the designer's three");
                Assert.IsTrue(header.All(b => !b.Enabled && b.Caption == ""), "no step: no header");
                Assert.IsTrue(header[2].Visible && !header[0].Visible && !header[1].Visible, "an empty spacer keeps the header as tall");
                var between = diagramPanel.CustomHeaderButtons.OfType<DevExpress.XtraBars.Docking.CustomHeaderButton>().Where(b => b.Tag == null).Reverse().ToArray(); // Left to right
                Assert.AreEqual(2, between.Length, "the designer's arrows between them");
                Assert.IsTrue(between.All(x => !x.Visible && !x.Enabled), "no step: no arrows");
                Assert.IsTrue(kinds.All(k => active.Heaviest.Of(k).Count <= HeaviestSteps.Max), "15 steps at most of a kind");
                var three = kinds.Where(k => active.Heaviest.Of(k).Count >= 3).Cast<ShareKind?>().FirstOrDefault();
                Assert.IsNotNull(three, "a kind with three steps at least");
                active.Heaviest.Next(three.Value);
                Assert.IsTrue(header.All(b => b.Visible), "the heaviest: the top three");
                Assert.IsTrue(between.All(x => x.Visible && x.Caption == "→"), "and an arrow between each two");
                var steps = active.Heaviest.Current;
                StringAssert.StartsWith(header[0].Caption, ExecutionPlan.Core.Diagram.OperatorCatalog.Label(steps[0]) + " (", "its name and figure");
                Assert.IsTrue(header.All(b => b.Caption.EndsWith(")") && !b.Caption.Contains("→")), "no arrows on the operators");
                Assert.IsNotNull(header[0].ImageOptions.Image, "the operator's icon");
                Call(Field<object>(form, "_heaviestHeader"), "OnClick", diagramPanel, new DevExpress.XtraBars.Docking2010.ButtonEventArgs(header[2]));
                Assert.AreEqual(2, active.Heaviest.Position(three.Value), "a click on the third steps there");
                Assert.AreEqual("←", between[0].Caption, "past the heaviest: the previous one first");
                StringAssert.StartsWith(header[1].Caption, ExecutionPlan.Core.Diagram.OperatorCatalog.Label(steps[2]) + " (", "then the current");
                if (header[2].Visible) Assert.AreEqual("→", between[1].Caption, "and the next");
                Call(Field<object>(form, "_heaviestHeader"), "OnClick", diagramPanel, new DevExpress.XtraBars.Docking2010.ButtonEventArgs(header[0]));
                Assert.AreEqual(1, active.Heaviest.Position(three.Value), "and on the previous back");
                active.Highlight(active.Selected, ExecutionPlan.Render.DiagramView.StatementNode);
                Assert.IsTrue(header.All(b => !b.Enabled && b.Caption == ""), "another selection: the header is gone");
                Assert.IsTrue(between.All(x => !x.Visible), "with its arrows");
                string Checked() => string.Join(",", items.Where(i => i.Checked).Select(i => (string)i.Tag));

                items[0].PerformClick(); // Duration
                Pump(60);
                Assert.AreEqual(DiagramCostMode.Duration, Checked(), "the chosen mode alone is checked");
                Assert.IsTrue(views.All(v => v.CostMode == DiagramCostMode.Duration), "every tab shows it");
                Assert.AreEqual(DiagramCostMode.Duration, settings.Get("costMode"), "and it is remembered");

                string ArrowChecked() => string.Join(",", arrows.Where(i => i.Checked).Select(i => (string)i.Tag));
                arrows[1].PerformClick(); // The estimated rows
                Pump(60);
                Assert.AreEqual(DiagramArrowMode.EstimatedRows, ArrowChecked(), "the chosen arrow mode alone is checked");
                Assert.IsTrue(views.All(v => v.ArrowMode == DiagramArrowMode.EstimatedRows), "every tab draws its arrows so");
                Assert.AreEqual(DiagramArrowMode.EstimatedRows, settings.Get("arrowMode"), "and it is remembered");
                var diagram = AllControls(views[0]).OfType<ExecutionPlan.Render.DiagramView>().Single();
                Assert.IsTrue(diagram.Content.Blocks.All(b => b.Layout.Arrows.All(a => a.Weight == a.Child.Operator.EstimateRowsTotal)), "the shown diagram laid out anew: the estimate's thickness");
                arrows[0].PerformClick();
                Pump(60);
                Assert.IsTrue(diagram.Content.Blocks.All(b => b.Layout.Arrows.All(a => a.Weight == (a.Child.Operator.ActualRows ?? a.Child.Operator.EstimateRowsTotal))), "and back to the rows");

                // Show Cumulative Costs: a switch of its own, every tab's and remembered; the next tab starts with it
                var cumulative = Item("_cumulativeCostsMenu");
                Assert.AreEqual(0, cumulative.GroupIndex, "a switch, no choice among others");
                Assert.IsFalse(cumulative.Checked);
                cumulative.PerformClick();
                Pump(60);
                Assert.IsTrue(cumulative.Checked && views.All(v => v.CumulativeCosts), "every tab shows the percentages with the inputs'");
                Assert.IsTrue(diagram.CumulativeCosts, "the shown diagram too");
                Assert.IsTrue(settings.GetBool(PlanView.CumulativeCostsKey, false), "and it is remembered");
                Assert.IsTrue(OpenPlans(form, Samples.Estimated)[0].CumulativeCosts, "a new tab starts with it");
                cumulative.PerformClick();
                Pump(60);
                Assert.IsTrue(!cumulative.Checked && views.All(v => !v.CumulativeCosts) && !diagram.CumulativeCosts, "and back to each operator's own");
            }, "costMode", "arrowMode", PlanView.CumulativeCostsKey);
        }

        // Plan cleared (an execution stats row whose plan has left the cache): the tab is empty as a new one, nothing
        // of the plan in the diagram, the panels or the status bar; a load under way is dropped
        [TestMethod, TestCategory("Live")]
        public void PlanCleared_LeavesTheTabEmpty()
        {
            WithWindow(form =>
            {
                var view = OpenPlans(form, Samples.Actual).Single();
                PlanPanels.Activate(Field<DevExpress.XtraBars.Docking.DockPanel>(form, "_operatorsPanel"));
                WaitFor(() => view.OpenMs != null);
                Pump(60);
                var statements = Field<RowGridControl>(form, "_stmtGrid").View;
                var operators = Field<RowGridControl>(form, "_grid").View;
                var diagram = AllControls(view).OfType<ExecutionPlan.Render.DiagramView>().Single();
                var cost = Field<DevExpress.XtraBars.BarStaticItem>(form, "_statusCost");
                var openTime = Field<DevExpress.XtraBars.BarStaticItem>(form, "_statusOpenTime");
                Assert.IsTrue(statements.DataRowCount == view.Plan.Statements.Count && operators.DataRowCount > 0 && diagram.Content != null, "the plan shown");
                Assert.AreEqual(DevExpress.XtraBars.BarItemVisibility.Always, cost.Visibility);

                view.ClearPlan();
                Pump(60);
                Assert.IsTrue(view.Plan == null && view.Selected == null && view.OpenMs == null && view.MemoryBytes == null && view.SourceLength == 0, "nothing of the plan kept");
                Assert.IsNull(diagram.Content, "the diagram empty");
                Assert.AreEqual(0, statements.DataRowCount, "no statements");
                Assert.AreEqual(0, operators.DataRowCount, "no operators");
                Assert.AreEqual(DevExpress.XtraBars.BarItemVisibility.Never, cost.Visibility, "the plan's figures off the status bar");
                Assert.AreEqual(DevExpress.XtraBars.BarItemVisibility.Never, openTime.Visibility, "its open time too");

                // As an execution stats row's plan loads: from its text, a row with none picked meanwhile
                var loading = view.LoadPlanAsync(System.IO.File.ReadAllText(Samples.PathOf(Samples.Example02)), "Example_02", null);
                view.ClearPlan();
                WaitFor(() => loading.IsCompleted);
                Pump(60);
                Assert.IsFalse(loading.Result, "the load under way dropped");
                Assert.IsTrue(view.Plan == null && !view.IsLoading && statements.DataRowCount == 0, "the tab still empty");
            });
        }

        // Zoom slider of the status bar follows the diagram's zoom (Ctrl + wheel) and sets it; a click on the
        // percentage drops the presets (the current one checked, a pick zooms to it); both are hidden while no diagram
        // is shown (the Overview)
        [TestMethod, TestCategory("Live")]
        public void ZoomSlider_FollowsAndSetsTheZoom()
        {
            WithWindow(form =>
            {
                var view = OpenPlans(form, Samples.Actual).Single();
                Pump(150);
                var slider = Field<DevExpress.XtraBars.BarEditItem>(form, "_zoomSlider");
                var percent = Field<DevExpress.XtraBars.BarButtonItem>(form, "_statusZoom");
                var bars = Field<DevExpress.XtraBars.BarManager>(form, "_statusBars");
                Assert.AreSame(bars.StatusBar, bars.Bars.Cast<DevExpress.XtraBars.Bar>().Single(), "one bar: the status bar");
                Assert.IsFalse(bars.AllowShowToolbarsPopup, "a right click on the bar offers no way to hide it");
                Assert.IsFalse(bars.AllowCustomization);
                var edit = (DevExpress.XtraEditors.Repository.RepositoryItemZoomTrackBar)slider.Edit;
                Assert.AreEqual(10, edit.Minimum);
                Assert.AreEqual(500, edit.Maximum, "the zoom range of the diagram, 10 % ... 500 %");
                Assert.AreEqual(100, edit.Middle, "100 % in the middle, as in Office");

                Assert.AreEqual(DevExpress.XtraBars.BarItemVisibility.Always, slider.Visibility, "a plan is shown: the slider is there");
                Assert.AreEqual("100%", percent.Caption);
                view.SetZoom(1.7); // As Ctrl + wheel does
                Pump(30);
                Assert.AreEqual(170, System.Convert.ToInt32(slider.EditValue), "the slider follows the diagram");
                Assert.AreEqual("170%", percent.Caption);

                slider.EditValue = 50; // Dragged
                Call(Field<MainStatusBar>(form, "_status"), "OnZoomSliderChanged", null, System.EventArgs.Empty);
                Pump(30);
                Assert.AreEqual(0.5, view.ZoomFactor, 1e-9, "the diagram follows the slider");
                Assert.AreEqual("50%", percent.Caption);

                slider.EditValue = 74; // Dragged between two steps
                Call(Field<MainStatusBar>(form, "_status"), "OnZoomSliderChanged", null, System.EventArgs.Empty);
                Pump(30);
                Assert.AreEqual(0.7, view.ZoomFactor, 1e-9, "the slider moves in steps of 10 %");
                Assert.AreEqual(70, System.Convert.ToInt32(slider.EditValue));
                Assert.AreEqual(10, edit.SmallChange);
                Assert.AreEqual(10, edit.LargeChange);

                var presets = Field<DevExpress.XtraBars.PopupMenu>(form, "_zoomMenu");
                Assert.AreSame(presets, percent.DropDownControl, "a click on the percentage drops the presets");
                Assert.IsTrue(percent.ActAsDropDown);
                var items = presets.ItemLinks.Cast<DevExpress.XtraBars.BarItemLink>().Select(l => (DevExpress.XtraBars.BarCheckItem)l.Item).ToList();
                CollectionAssert.AreEqual(new[] { "30%", "50%", "60%", "70%", "80%", "90%", "100%", "110%", "120%", "150%", "200%" }, items.Select(i => i.Caption).ToList());
                presets.ShowPopup(System.Windows.Forms.Cursor.Position);
                Pump(30);
                Assert.AreEqual("70%", items.Single(i => i.Checked).Caption, "the current zoom checked");
                Assert.AreEqual(0.7, view.ZoomFactor, 1e-9, "the drop-down itself changes nothing");
                items.Single(i => i.Caption == "100%").PerformClick();
                presets.HidePopup();
                Pump(30);
                Assert.AreEqual(1.0, view.ZoomFactor, 1e-9, "a preset picked zooms to it");
                Assert.AreEqual(100, System.Convert.ToInt32(slider.EditValue));

                var tabs = Field<DevExpress.XtraBars.TabFormControl>(form, "_planTabs");
                tabs.SelectedPage = tabs.Pages[0]; // The Overview
                Pump(90);
                Assert.AreEqual(DevExpress.XtraBars.BarItemVisibility.Never, slider.Visibility, "no diagram on the Overview: no slider");
                Assert.AreEqual(DevExpress.XtraBars.BarItemVisibility.Never, percent.Visibility);
                form.Close();
            });
        }

        #endregion

        #region Closed tabs and opened files

        // Compare tab's plan the diagram menu was opened on (and so the zoom presets' too): its tab closed, the window
        // keeps nothing of it
        [TestMethod, TestCategory("Live")]
        public void ClosedCompareTab_IsNotKeptByTheMenus()
        {
            WithWindow(form =>
            {
                var plans = OpenPlans(form, Samples.Example02, Samples.Actual);
                var entryOf = typeof(MainForm).GetMethod("EntryOf", BindingFlags.NonPublic | BindingFlags.Static, null, new[] { typeof(PlanView) }, null);
                Call(Field<object>(form, "_compares"), "Open", entryOf.Invoke(null, new object[] { plans[0] }), entryOf.Invoke(null, new object[] { plans[1] }));
                Pump(150);
                var tabs = Field<DevExpress.XtraBars.TabFormControl>(form, "_planTabs");
                var page = tabs.SelectedPage;
                var compare = (Control)page.Tag;
                var side = compare.GetType().GetProperty("ActiveSide", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(compare);
                Call(form, "OnViewDiagramMenuRequested", side, Cursor.Position);
                Pump(30);
                var menu = Field<DevExpress.XtraBars.PopupMenu>(form, "_diagramMenu");
                Assert.IsFalse(menu.ItemLinks.Cast<DevExpress.XtraBars.BarItemLink>().Last().Visible, "Open in Browser is a plan tab's alone");
                menu.HidePopup();
                Assert.AreSame(side, Field<object>(form, "_menuDiagram"), "the menu's diagram");
                Assert.AreSame(side, Field<object>(form, "_zoomTarget"), "the zoom presets' too");
                Call(form, "CloseTab", page);
                Pump(60);
                Assert.IsTrue(compare.IsDisposed, "the tab closed");
                Assert.IsNull(Field<object>(form, "_menuDiagram"), "the menu keeps nothing of it");
                Assert.IsNull(Field<object>(form, "_zoomTarget"), "nor the zoom presets");
            });
        }

        // File is named on its tab at once, while it loads; opened again meanwhile, it is that tab, not a second one
        [TestMethod, TestCategory("Live")]
        public void FileOpenedAgainWhileItLoads_IsItsTab()
        {
            WithWindow(form =>
            {
                var big = Path.GetFullPath(Samples.PathOf(LargeFixture.FileName));
                var tabs = Field<DevExpress.XtraBars.TabFormControl>(form, "_planTabs");
                Call(form, "OpenFiles", new object[] { new[] { big } });
                Pump(30);
                var view = AllControls(form).OfType<PlanView>().Single();
                Assert.IsTrue(view.IsLoading, "still loading");
                Assert.AreEqual(big, view.FilePath, "its file at once");
                Assert.AreEqual(LargeFixture.FileName, tabs.SelectedPage.Text, "the tab named by it");
                Call(form, "OpenFiles", new object[] { new[] { big } });
                Assert.IsTrue(WaitFor(() => !view.IsLoading, 60), "loaded");
                Pump(100);
                Assert.AreEqual(1, AllControls(form).OfType<PlanView>().Count(), "opened again while it loaded: the same tab");
                Assert.IsNotNull(view.Plan);
            });
        }

        // What does not open (another document, a folder, an empty deadlock, a broken pasted plan) says why and leaves no
        // tab: the one shown before is shown again
        [TestMethod, TestCategory("Live")]
        public void WhatDoesNotOpen_LeavesNoTab()
        {
            var folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "ExecutionPlanViewer-" + System.Guid.NewGuid().ToString("N"))).FullName;
            var bad = Path.Combine(folder, "not-a-plan.sqlplan");
            File.WriteAllText(bad, "<root/>");
            var empty = Path.Combine(folder, "empty.xdl");
            File.WriteAllText(empty, "<deadlock/>");
            try
            {
                WithWindow(form =>
                {
                    var closed = 0;
                    var boxes = new Timer { Interval = 100 }; // The message saying why: closed as the user would
                    boxes.Tick += (s, e) => { foreach (var box in Application.OpenForms.Cast<Form>().Where(f => f.Modal).ToList()) { box.Close(); closed++; } };
                    boxes.Start();
                    try
                    {
                        var tabs = Field<DevExpress.XtraBars.TabFormControl>(form, "_planTabs");
                        void Fails(string what, System.Action open)
                        {
                            var page = tabs.SelectedPage;
                            var count = tabs.Pages.Count;
                            closed = 0;
                            open();
                            Assert.IsTrue(WaitFor(() => closed > 0 && tabs.Pages.Count == count, 20), what + ": a message said why, no tab is left");
                            Pump(100);
                            Assert.AreEqual(1, closed, what + ": one message");
                            Assert.AreSame(page, tabs.SelectedPage, what + ": the tab shown before");
                        }
                        void Open(string path) => Call(form, "OpenFiles", new object[] { new[] { path } });
                        Fails("on the Overview", () => Open(bad));
                        OpenPlans(form, Samples.Example01, Samples.Example05);
                        tabs.SelectedPage = tabs.Pages.Cast<DevExpress.XtraBars.TabFormPage>().First(p => p.Text == Samples.Example01);
                        Pump(100);
                        Fails("another document", () => Open(bad));
                        Fails("a folder", () => Open(folder));
                        Fails("an empty deadlock", () => Open(empty));
                        Fails("a broken plan pasted", () => Call(form, "LoadPlanText", "<ShowPlanXML><a></ShowPlanXML>", "The clipboard", "ClipboardPlan"));
                    }
                    finally { boxes.Dispose(); }
                });
            }
            finally { Directory.Delete(folder, true); }
        }

        // A window made smaller leaves the diagram a third of its height, or the share the user had left it; made as large
        // again, the panels have the sizes the user gave them. The default layout keeps its sizes throughout
        [TestMethod]
        public void SmallerWindow_LeavesTheDiagramItsRoom()
        {
            WithWindow(form =>
            {
                form.WindowState = FormWindowState.Normal;
                var small = form.MinimumSize;
                var large = new System.Drawing.Size(small.Width + 500, small.Height + 500);
                OpenPlans(form, Samples.Example01);
                var host = Field<Control>(form, "_dockHost");
                var diagram = Field<DevExpress.XtraBars.Docking.DockPanel>(form, "_diagramPanel");
                var top = Field<DevExpress.XtraBars.Docking.DockPanel>(form, "_statementsPanel"); // Alone at the top: its group has no other panel shown
                var details = Field<DevExpress.XtraBars.Docking.DockPanel>(form, "_detailsGroup");
                var left = Field<DevExpress.XtraBars.Docking.DockPanel>(form, "_leftGroup");
                void Resize(System.Drawing.Size size) { form.Size = size; Pump(10); }
                string Sizes() => top.Height + " / " + details.Height + " / " + left.Width;

                Resize(small);
                Call(form, "OnResetLayoutClick", null, null);
                var designer = Sizes();
                Resize(large);
                Assert.AreEqual(designer, Sizes(), "the default layout in a larger window: the diagram has the rest");
                Resize(small);
                Assert.AreEqual(designer, Sizes(), "and in the small one again");

                // Left 0.4 of the height, more than a third, and 0.2 of the width, less
                Resize(large);
                details.Height = (int)(host.Height * 0.6) - top.Height;
                left.Width = (int)(host.Width * 0.8);
                var own = Sizes();
                Resize(small);
                Assert.IsTrue(diagram.Height >= host.Height * 0.32, "the diagram's height, a third: " + diagram.Height + " of " + host.Height);
                Assert.IsTrue(diagram.Width >= host.Width * 0.19, "its width, the user's share: " + diagram.Width + " of " + host.Width);
                var given = Sizes();
                form.WindowState = FormWindowState.Minimized;
                var dock = Field<DevExpress.XtraBars.Docking.DockManager>(form, "_dock");
                dock.BeginUpdate(); // Laid out meanwhile, the panels shrink to their headers
                dock.EndUpdate();
                form.WindowState = FormWindowState.Normal;
                Pump(10);
                Assert.AreEqual(given, Sizes(), "minimized and back");
                Resize(large);
                Assert.AreEqual(own, Sizes(), "the panels as the user left them");

                // Moved in the small window: these are the user's sizes from then on
                Resize(small);
                details.Height = 200;
                Resize(large);
                Assert.AreEqual(200, details.Height);

                // A tab of another layout, the window made smaller meanwhile
                details.Height = (int)(host.Height * 0.6) - top.Height;
                var page = Field<DevExpress.XtraBars.TabFormControl>(form, "_planTabs").SelectedPage;
                Call(form, "NewTab", true, new ServerPlanView(new UserSettings(), "", "srv", "", 30));
                Pump(10);
                Resize(small);
                Field<DevExpress.XtraBars.TabFormControl>(form, "_planTabs").SelectedPage = page;
                Pump(10);
                Assert.IsTrue(diagram.Height >= host.Height * 0.32, "back on the plan tab: " + diagram.Height + " of " + host.Height);
            }, "dock.layout", "dock.layout.query", "win.bounds", "win.state");
        }

        // A panel docked beside another, on any side: the boxes in the headers (search, the Query's plan kind) are in place
        // once painted. Two panels placed the same box in turn, and the window painted without end
        [TestMethod]
        public void PanelDockedBesideAnother_PaintsToAnEnd()
        {
            WithWindow(form =>
            {
                OpenPlans(form, Samples.Example01);
                Call(form, "NewTab", true, new ServerPlanView(new UserSettings(), "", "srv", "", 30));
                Pump(60);
                var paints = 0;
                var what = "";
                foreach (DevExpress.XtraBars.Docking.DockPanel p in Field<DevExpress.XtraBars.Docking.DockManager>(form, "_dock").Panels)
                    p.Paint += (s, e) => { if (++paints == 500) throw new System.InvalidOperationException(what + ": painted without end"); };
                var kind = Field<QueryPanel>(form, "_query").PlanKind;
                var query = Field<DevExpress.XtraBars.Docking.DockPanel>(form, "_queryPanel");
                // On the left it is a tab's half as on the right, below as above
                foreach (var side in new[] { DevExpress.XtraBars.Docking.DockingStyle.Top, DevExpress.XtraBars.Docking.DockingStyle.Right })
                {
                    what = "Indexes " + side + " of Query";
                    Call(form, "OnResetLayoutClick", null, null);
                    PlanPanels.Activate(query);
                    Pump(20);
                    paints = 0;
                    Field<DevExpress.XtraBars.Docking.DockPanel>(form, "_indexesPanel").DockTo(query, side);
                    Pump(40);
                    Assert.IsTrue(kind.Visible, what + ": the plan kind is there");
                    if (query.ParentPanel == null || !query.ParentPanel.Tabbed)
                        Assert.IsTrue(query.RectangleToScreen(query.ClientRectangle).Contains(kind.PointToScreen(System.Drawing.Point.Empty)), what + ": in its own panel's header");
                    PlanPanels.Activate(Field<DevExpress.XtraBars.Docking.DockPanel>(form, "_statementsPanel"));
                    Pump(40);
                    Assert.IsFalse(kind.Visible, what + ": gone with the Statements in front");
                }

                // Two behind another tab of their group: Windows may paint them there, their search boxes stay away
                what = "Reads over Stats behind Grants";
                Call(form, "OnResetLayoutClick", null, null);
                var stats = Field<DevExpress.XtraBars.Docking.DockPanel>(form, "_statsPanel");
                var reads = Field<DevExpress.XtraBars.Docking.DockPanel>(form, "_readsPanel");
                reads.DockTo(stats, DevExpress.XtraBars.Docking.DockingStyle.Top);
                Pump(40);
                List<Control> Boxes() => AllControls(form).OfType<DevExpress.XtraEditors.SearchControl>()
                    .Where(s => s.Visible && (s.Client == Field<TableIoGrid>(form, "_tableIo").View.GridControl || s.Client == Field<StatsGrid>(form, "_stats").View.GridControl)).ToList<Control>();
                PlanPanels.Activate(stats);
                PlanPanels.Activate(stats.ParentPanel);
                Pump(40);
                Assert.AreEqual(2, Boxes().Count, "side by side: each has its search box");
                PlanPanels.Activate(Field<DevExpress.XtraBars.Docking.DockPanel>(form, "_memoryGrantsPanel"));
                Pump(40);
                foreach (var behind in new[] { reads, stats }) Call(Field<object>(form, "_headers"), "PlaceBoxes", behind, null); // What their Paint does
                Assert.AreEqual(0, Boxes().Count, what);
            }, "dock.layout", "dock.layout.query");
        }

        // The window's shortcuts work in a floating panel too, a window of its own, whether it floats alone or in a group
        [TestMethod]
        public void FloatingPanel_HasTheWindowsShortcuts()
        {
            WithWindow(form =>
            {
                var view = OpenPlans(form, Samples.Example01).Single();
                var panel = Field<DevExpress.XtraBars.Docking.DockPanel>(form, "_operatorsPanel");
                var grid = Field<OperatorGrid>(form, "_grid").View.GridControl;
                var list = Field<DevExpress.Utils.FlyoutPanel>(form, "_tabsFlyout");
                void F12Works(string where)
                {
                    grid.Focus();
                    Assert.AreNotSame(form, grid.FindForm(), where);
                    SendMessage(grid.Handle, 0x100 /* WM_KEYDOWN */, (System.IntPtr)Keys.F12, System.IntPtr.Zero);
                    Pump(60);
                    Assert.IsTrue(list.IsPopupOpen, where + ": F12 opens the list of tabs");
                    list.HidePopup(true);
                    Pump(60);
                }
                PlanPanels.Activate(panel);
                panel.MakeFloat(new System.Drawing.Point(200, 200));
                Pump(90);
                F12Works("alone");
                Field<DevExpress.XtraBars.Docking.DockPanel>(form, "_readsPanel").DockAsTab(panel);
                PlanPanels.Activate(panel);
                Pump(90);
                F12Works("in a group");
                var tabs = Field<DevExpress.XtraBars.TabFormControl>(form, "_planTabs");
                var page = tabs.SelectedPage;
                bool Run(Keys key) => (bool)Call(form, "RunShortcut", key);
                Assert.IsTrue(Run(Keys.Control | Keys.Q), "a menu's shortcut");
                Pump(150);
                Assert.AreSame(tabs.Pages[0], tabs.SelectedPage, "Ctrl+Q shows the Overview");
                tabs.SelectedPage = page;
                Pump(150);
                Assert.IsFalse(Run(Keys.Down), "no command's key: the panel's own");
                Assert.IsTrue(Run(Keys.Control | Keys.W));
                Pump(150);
                Assert.IsTrue(view.IsDisposed, "Ctrl+W closes the tab");
            }, "dock.layout");
        }

        // Files handed over by a later start with no window shown go to the new window, the one OpenWindow made,
        // whether Windows activated it or not
        [TestMethod, TestCategory("Live")]
        public void FilesHandedOver_WithNoWindowShown_GoToTheNewOne()
        {
            WithWindow(form =>
            {
                form.Hide(); // No window shown: the last active one is no more
                var before = Application.OpenForms.OfType<MainForm>().ToList();
                var path = Path.GetFullPath(Samples.PathOf(Samples.Actual));
                typeof(MainForm).GetMethod("OpenInLastActive", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new object[] { new[] { path } });
                var opened = Application.OpenForms.OfType<MainForm>().Except(before).ToList();
                try
                {
                    Assert.AreEqual(1, opened.Count, "a new window");
                    Assert.IsTrue(WaitFor(() => AllControls(opened[0]).OfType<PlanView>().Any(v => v.FilePath == path && v.Plan != null)), "the file in it");
                    Assert.IsFalse(AllControls(form).OfType<PlanView>().Any(v => v.FilePath == path), "not in the hidden one");
                }
                finally { foreach (var w in opened) { w.Close(); w.Dispose(); } }
            });
        }

        #endregion
    }
}
