using DevExpress.XtraBars;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace ExecutionPlan.Viewer
{
    // Tabs between windows: a dragged tab takes its PlanView along; the window it left releases it, the one it came to adopts it
    public sealed partial class MainForm
    {
        // The plans whose tabs are in this window, with this window's handlers on them
        private readonly HashSet<PlanView> _owned = new HashSet<PlanView>();

        // Raised for every new window (the application runs until the last one closes)
        internal static event Action<MainForm> WindowOpened;

        // The main window used last (the one a file opened from Explorer goes to); null when none is open
        internal static MainForm LastActive { get; private set; }

        // A tab's plan becomes this window's: its view in this window's Diagram panel, its events to this window
        private void Adopt(TabFormPage page, PlanView view)
        {
            view.PrepareStatementRows = _stmtGrid.PrepareRows;
            view.Visible = false;
            view.ShowAll = _showAll;
            _diagramPanelContainer.Controls.Add(view);
            var own = page.ContentContainer;
            page.ContentContainer = _sharedContent;
            if (own != null && own != _sharedContent && own.Parent == this) Controls.Remove(own); // The other window's
            ShowTitle(page, view);
            view.StateChanged += OnViewStateChanged;
            view.ZoomChanged += OnViewZoomChanged;
            view.FramePainted += OnViewFramePainted;
            view.Saved += OnViewSaved;
            view.Anonymized += OnViewAnonymized;
            view.DiagramMenuRequested += OnViewDiagramMenuRequested;
            view.PlanKept += OnPlanKept;
            _owned.Add(view);
        }

        private void Release(PlanView view)
        {
            view.StateChanged -= OnViewStateChanged;
            view.ZoomChanged -= OnViewZoomChanged;
            view.FramePainted -= OnViewFramePainted;
            view.Saved -= OnViewSaved;
            view.Anonymized -= OnViewAnonymized;
            view.DiagramMenuRequested -= OnViewDiagramMenuRequested;
            view.PlanKept -= OnPlanKept;
            if (_heaviestHeader.Steps == view.Heaviest) _heaviestHeader.Steps = null;
            if (_menuDiagram == view) _menuDiagram = null; // A tab gone to another window or closed: nothing kept of it
            if (_zoomTarget == view) _zoomTarget = null;
            _owned.Remove(view);
            if (view is ServerPlanView server) _query.Release(server); // Its query goes with it
            if (view is ExecutionStatsView stats) _statsList.Release(stats); // Its list too
            if (_panels.View == view) _panels.Bind(Active);
        }

        // The tabs changed (opened, closed, dragged in or out); another window's Overview dragged here goes back
        private void OnTabPagesChanged(object sender, EventArgs e)
        {
            if (IsDisposed) return;
            foreach (var view in _owned.Where(v => v.IsDisposed || PageOf(v) == null).ToList()) Release(view);
            var adopted = false;
            foreach (var page in Pages)
                if (page.Tag is PlanView view && !_owned.Contains(view)) { Adopt(page, view); adopted = true; }
            foreach (var foreign in Pages.Where(p => p.Tag is MainForm owner && owner != this).ToList())
                BeginInvoke(new Action(() => GiveBack(foreign)));
            // The Overview stays first: put back once the strip is done with its change
            if (_planTabs.Pages.IndexOf(_overviewPage) > 0)
                BeginInvoke(new Action(() =>
                {
                    if (IsDisposed || !_planTabs.Pages.Contains(_overviewPage)) return;
                    _planTabs.Pages.Remove(_overviewPage);
                    _planTabs.Pages.Insert(0, _overviewPage);
                }));
            RefreshOverview();
            ShowTabCount();
            if (adopted) OnTabChanged();
            else RefreshStatus();
        }

        private void GiveBack(TabFormPage overview)
        {
            if (IsDisposed || !_planTabs.Pages.Contains(overview) || !(overview.Tag is MainForm owner) || owner.IsDisposed) return;
            _planTabs.Pages.Remove(overview);
            owner._planTabs.Pages.Insert(0, overview);
            overview.ContentContainer = owner._sharedContent;
        }

        // A tab dragged out of the window opens a main window like this one, under the pointer
        private void OnOuterFormCreating(object sender, OuterFormCreatingEventArgs e)
        {
            var window = NewWindow(this, new Point(Cursor.Position.X - 120, Cursor.Position.Y - 15));
            e.Form = window;
            // Dropped back on a strip, the window is never shown: dispose it once the button is up
            var check = new Timer { Interval = 250 };
            check.Tick += (s, a) =>
            {
                if (window.IsDisposed || window.Visible) { check.Dispose(); return; }
                if (MouseButtons != MouseButtons.None) return;
                check.Dispose();
                if (!window.Views.Any()) window.Dispose();
            };
            check.Start();
        }

        // A new main window, not shown yet, at a point and with the normal size of another
        private static MainForm NewWindow(MainForm like, Point at)
        {
            var window = new MainForm(new string[0]);
            if (like != null && !like.IsDisposed)
            {
                window.WindowState = FormWindowState.Normal;
                window.StartPosition = FormStartPosition.Manual;
                window.Bounds = new Rectangle(at, like.WindowState == FormWindowState.Normal ? like.Size : like.RestoreBounds.Size);
            }
            WindowOpened?.Invoke(window);
            return window;
        }

        protected override void OnActivated(EventArgs e)
        {
            LastActive = this;
            base.OnActivated(e);
        }

        // A start without files: a new window, a little below and right of the last one
        internal static MainForm OpenWindow()
        {
            var last = Live(LastActive);
            var window = NewWindow(last, last == null ? Point.Empty : new Point(last.Left + 30, last.Top + 30));
            window.Show();
            window.Activate();
            return window;
        }

        // Files handed over by a later start: tabs of the last active window (a new one when none is open)
        internal static void OpenInLastActive(IReadOnlyList<string> files)
        {
            var window = Live(LastActive) ?? Application.OpenForms.OfType<MainForm>().FirstOrDefault(f => f.Visible);
            if (window == null) window = OpenWindow(); // Not LastActive: Windows may not activate it, the process not in front
            window.OpenFiles(files);
            if (window.WindowState == FormWindowState.Minimized) window.WindowState = FormWindowState.Normal;
            window.Activate();
        }

        private static MainForm Live(MainForm window) => window != null && !window.IsDisposed && window.Visible ? window : null;
    }
}
