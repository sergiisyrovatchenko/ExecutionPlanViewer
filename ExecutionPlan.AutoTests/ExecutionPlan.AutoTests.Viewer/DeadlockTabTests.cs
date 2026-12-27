using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using DevExpress.XtraBars;
using DevExpress.XtraBars.Docking;
using DevExpress.XtraBars.Docking2010;
using ExecutionPlan.Viewer;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static ExecutionPlan.Tests.FormProbe;

namespace ExecutionPlan.Tests
{
    // Tab of a deadlock file: opened and pasted, its grid, its graph's steps
    [TestClass]
    public class DeadlockTabTests
    {
        #region Helpers

        private static string PathOf(string name) => Path.GetFullPath(Samples.PathOf(@"Deadlocks\" + name + ".xdl"));

        private static TabFormPage[] Deadlocks(MainForm form) =>
            Field<TabFormControl>(form, "_planTabs").Pages.Cast<TabFormPage>().Where(p => p.Tag is DeadlockView).ToArray();

        private static DeadlockView Open(MainForm form, string name)
        {
            Call(form, "OpenFiles", new object[] { new[] { PathOf(name) } });
            Assert.IsTrue(WaitFor(() => Deadlocks(form).Any(p => ((DeadlockView)p.Tag).FilePath == PathOf(name))), name + " opened");
            Pump(90);
            return (DeadlockView)Deadlocks(form).First(p => ((DeadlockView)p.Tag).FilePath == PathOf(name)).Tag;
        }

        // Presses a header's button as a click does
        private static void Press(DeadlockView view, string panel, string tag)
        {
            var dockPanel = Field<DockPanel>(view, panel);
            var button = dockPanel.CustomHeaderButtons.OfType<CustomHeaderButton>().Single(b => Equals(b.Tag, tag));
            Assert.IsTrue(button.Enabled, tag + " can be pressed");
            Assert.IsNotNull(panel == "_graphPanel" ? button.ImageOptions.SvgImage : new object(), tag + ": an icon");
            if (button.Style == DevExpress.XtraBars.Docking2010.ButtonStyle.CheckButton) button.Checked = button.Checked != true; // A toggle
            else Call(view, "OnGraphButtonClick", view, new ButtonEventArgs(button));
        }

        #endregion

        #region Opening

        // File that lists a lock and no session: laid out, not thrown
        [TestMethod]
        public void AGraphWithoutSessions_IsLaidOut()
        {
            using (var view = new DeadlockGraphView { Size = new System.Drawing.Size(400, 300) })
            {
                view.Graph = ExecutionPlan.Core.Deadlocks.DeadlockGraph.Parse(ExecutionPlan.Core.ShowplanXml.CreateReader(
                    "<deadlock><resource-list><keylock id=\"l1\" objectname=\"db.dbo.T\" indexname=\"PK_T\"/></resource-list></deadlock>")).Single();
                Assert.IsTrue(view.AutoScrollMinSize.Width > 0, "the lock laid out");
            }
        }

        [TestMethod, TestCategory("Live")]
        public void ADeadlockFile_OpensInATabOfItsOwn_OncePerFile()
        {
            WithWindow(form =>
            {
                var view = Open(form, "SQL_2022_ThreeSessions");
                Assert.IsTrue(view.Visible, "shown");
                Assert.AreEqual("Plan: Connection reads it from the server's cache", Field<DevExpress.XtraBars.Docking.DockPanel>(view, "_planPanel").Text, "the plan beside the graph waits for a server");
                Assert.AreEqual("SQL_2022_ThreeSessions.xdl", Deadlocks(form).Single().Text);
                Open(form, "SQL_2022_ThreeSessions");
                Assert.AreEqual(1, Deadlocks(form).Length, "the same file again: its tab");

                // Overview lists it among the plans, its title and icon alone
                var tabs = Field<TabFormControl>(form, "_planTabs");
                tabs.SelectedPage = Field<TabFormPage>(form, "_overviewPage");
                Pump(60);
                var rows = Field<OverviewPage>(form, "_overview").Grid;
                var entry = Enumerable.Range(0, rows.RowCount).Select(i => rows.View.GetRow(rows.View.GetVisibleRowHandle(i)))
                    .Select(r => (OverviewEntry)r.GetType().GetField("Item").GetValue(r)).Single(e => e.Tag == view);
                Assert.IsTrue(entry.Title == "SQL_2022_ThreeSessions.xdl" && entry.Icon == "Deadlock" && entry.Plan == null, entry.Title);
                tabs.SelectedPage = Deadlocks(form).Single();
                Pump(60);

                // Deadlock saved as .xml (as system_health's are) opens as one too
                var xml = Path.Combine(Path.GetTempPath(), "deadlock-" + Guid.NewGuid().ToString("N") + ".xml");
                File.Copy(PathOf("SQL_2022_ReverseOrder"), xml);
                try
                {
                    Call(form, "OpenFiles", new object[] { new[] { xml } });
                    Assert.IsTrue(WaitFor(() => Deadlocks(form).Any(p => ((DeadlockView)p.Tag).FilePath == xml)), "an .xml deadlock in a deadlock tab");
                    Assert.IsTrue(new RecentFiles(Field<UserSettings>(form, "_settings")).Entries.Single(f => f.Path == xml).IsDeadlock, "a deadlock in the recent files");
                    Call(form, "CloseTab", Deadlocks(form).Single(p => ((DeadlockView)p.Tag).FilePath == xml));
                    Pump(60);
                }
                finally { File.Delete(xml); }
                CollectionAssert.Contains(new RecentFiles(Field<UserSettings>(form, "_settings")).Files.ToList(), PathOf("SQL_2022_ThreeSessions"));

                var items = Field<OverviewPage>(form, "_overview").RecentMenu(PathOf("SQL_2022_ThreeSessions")).Items.Cast<DevExpress.Utils.Menu.DXMenuItem>();
                Assert.IsFalse(items.Any(i => i.Caption == "Compare with"), "a deadlock is compared with nothing");

                Call(form, "CloseTab", Deadlocks(form).Single());
                Pump(60);
                Assert.IsTrue(view.IsDisposed, "its view goes with the tab");
            }, RecentFiles.Key, "deadlock.layout");
        }

        // Ctrl+V: the first element tells a deadlock from a plan
        [TestMethod, TestCategory("Live")]
        public void ADeadlocksText_OpensInADeadlockTab()
        {
            WithWindow(form =>
            {
                Call(form, "LoadPlanText", File.ReadAllText(PathOf("SQL_2022_ReverseOrder")), "The clipboard", "ClipboardPlan");
                Assert.IsTrue(WaitFor(() => Deadlocks(form).Length == 1), "opened");
                StringAssert.StartsWith(Deadlocks(form)[0].Text, "ClipboardDeadlock ");
                Assert.IsNull(((DeadlockView)Deadlocks(form)[0].Tag).FilePath);
                Assert.IsFalse(AllControls(form).OfType<PlanView>().Any(), "no plan tab");
            }, "deadlock.layout");
        }

        #endregion

        #region Steps and grid

        [TestMethod, TestCategory("Live")]
        public void TheSteps_GoForthAndBack_AndPlayStopsAtTheLast()
        {
            WithWindow(form =>
            {
                var view = Open(form, "SQL_2022_KeyLookup");
                Assert.AreEqual(0, view.Step, "everything shown at first");
                Press(view, "_graphPanel", "Next");
                Press(view, "_graphPanel", "Next");
                Assert.AreEqual(2, view.Step);
                Press(view, "_graphPanel", "Previous");
                Assert.AreEqual(1, view.Step);

                var timer = Field<Timer>(view, "_playTimer");
                Assert.AreEqual(1000, timer.Interval, "a second each");
                timer.Interval = 20;
                Press(view, "_graphPanel", "Play");
                Assert.IsTrue(WaitFor(() => view.Step == 5), "up to the victim");
                Pump(60);
                Assert.IsTrue(view.Step == 5 && !timer.Enabled, "and no further");
                Press(view, "_graphPanel", "Play");
                Assert.IsTrue(timer.Enabled && view.Step < 5, "from the first step again");
                Press(view, "_graphPanel", "Play");
                Assert.IsFalse(timer.Enabled, "paused");
            }, RecentFiles.Key, "deadlock.layout");
        }

        [TestMethod, TestCategory("Live")]
        public void TheGrid_ListsSessionsOrLocks_AndFollowsTheGraph()
        {
            WithWindow(form =>
            {
                var view = Open(form, "SQL_2022_AppLockAndTable");
                var grid = Field<DeadlockGrid>(view, "_grid");
                var graph = Field<DeadlockGraphView>(view, "_graph");
                Assert.AreEqual(2, grid.RowCount);
                Assert.AreEqual(view.Deadlock.Sessions[0].Spid, grid.CellValue(0, "Spid"));
                Assert.AreEqual(view.Deadlock.Sessions[0].BatchStarted, grid.CellValue(0, "BatchStarted"));
                Assert.AreEqual("(X) NightlyImport", grid.CellValue(0, "Holds"));
                Assert.AreEqual("(IX) Report", grid.CellValue(0, "WaitsFor"));

                var other = view.Deadlock.Sessions[1];
                Assert.IsTrue(grid.SelectSession(other));
                Call(view, "OnSessionSelected", other);
                Assert.AreSame(other, graph.Selected);

                Press(view, "_sessionsPanel", "Session");
                Assert.IsTrue(grid.ByLock, "released: by lock");
                Assert.AreEqual(4, grid.RowCount, "an owner and a waiter for each lock");
                Assert.AreEqual(2, Enumerable.Range(1, 2).Count(i => grid.View.IsGroupRow(-i)), "grouped by the two locks");
                Assert.AreEqual(1, Field<DockPanel>(view, "_sessionsPanel").CustomHeaderButtons.OfType<CustomHeaderButton>().Count(b => Equals(b.Tag, "Session")), "one toggle");

                // Restore Default Layout keeps the rows grouped by lock
                var menu = new DevExpress.XtraGrid.Menu.GridViewColumnMenu(grid.View);
                menu.Init(grid.View.Columns.ColumnByFieldName("Spid"));
                typeof(DevExpress.XtraGrid.Views.Grid.GridView).GetMethod("RaisePopupMenuShowing", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                    .Invoke(grid.View, new object[] { new DevExpress.XtraGrid.Views.Grid.PopupMenuShowingEventArgs(DevExpress.XtraGrid.Views.Grid.GridMenuType.Column, menu, (DevExpress.XtraGrid.Views.Grid.ViewInfo.GridHitInfo)null, true) });
                menu.Items.Cast<DevExpress.Utils.Menu.DXMenuItem>().Single(i => i.Caption == GridLayout.RestoreDefaultLayout).GenerateClickEvent();
                Assert.AreEqual(2, Enumerable.Range(1, 2).Count(i => grid.View.IsGroupRow(-i)), "still grouped by lock");
                Assert.IsTrue(grid.View.Columns.ColumnByFieldName("Mode").Visible && !grid.View.Columns.ColumnByFieldName("Holds").Visible, "the lock's columns");

                Press(view, "_sessionsPanel", "Session");
                Assert.IsFalse(grid.ByLock, "pressed: by session");
                Assert.AreEqual(2, grid.RowCount);
                Assert.IsTrue(grid.View.Columns.ColumnByFieldName("Holds").Visible && !grid.View.Columns.ColumnByFieldName("Mode").Visible);

                // Filter shows in the panel's header, as for the window's grids
                CustomHeaderButton Filter() => Field<DockPanel>(view, "_sessionsPanel").CustomHeaderButtons.OfType<CustomHeaderButton>().Single(b => Equals(b.Tag, "Filter"));
                Assert.IsFalse(Filter().Enabled, "no filter");
                grid.View.ActiveFilterString = "[Spid] = '" + other.Spid + "'";
                Assert.AreEqual(1, grid.RowCount);
                Assert.IsTrue(Filter().Enabled && Filter().Caption.Contains(other.Spid), Filter().Caption);
                Assert.IsTrue(Field<DockPanel>(view, "_sessionsPanel").CustomHeaderButtons.OfType<CustomHeaderButton>().Single(b => Equals(b.Tag, "ClearFilter")).Visible, "the cross");
            }, RecentFiles.Key, "deadlock.layout");
        }

        #endregion
    }
}
