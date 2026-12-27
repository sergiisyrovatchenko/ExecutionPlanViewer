using DevExpress.XtraBars.Docking;
using DevExpress.XtraBars.Docking2010;
using ExecutionPlan.Core;
using ExecutionPlan.Core.Deadlocks;
using ExecutionPlan.Render;
using System;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ExecutionPlan.Viewer
{
    // A deadlock tab: sessions over the graph and a session's plan side by side, on dock panels as the user leaves them
    // (settings "deadlock.layout", shared by all deadlock tabs). Play goes through the steps, a second each
    // Connected to the server, the selected session's statement shows its plan from the cache and the indexes of its objects
    public sealed partial class DeadlockView : UserControl, IDiagramTab
    {
        #region Setup

        private const string LayoutKey = "deadlock.layout", LayoutVersion = "8", Extension = ".xdl";

        private readonly DockLayout _layout;
        private readonly UserSettings _settings;
        // The grids' filters in their panels' headers, as the main window's grids show theirs
        private readonly PanelHeaders _headers;

        public DeadlockView() : this(null) { }

        public DeadlockView(UserSettings settings)
        {
            InitializeComponent();
            _settings = settings;
            _diagram.CostMode = settings?.Get("costMode") ?? "";
            _diagram.ArrowMode = settings?.Get("arrowMode") ?? "";
            _diagram.CumulativeCosts = settings?.GetBool(PlanView.CumulativeCostsKey, false) ?? false;
            _sessionsPanel.ImageOptions.SvgImage = Icons.Get(Icons.Statements);
            _graphPanel.ImageOptions.SvgImage = Icons.Get(Icons.Deadlock);
            _planPanel.ImageOptions.SvgImage = Icons.Get(Icons.Diagram);
            _indexesPanel.ImageOptions.SvgImage = Icons.Get(Icons.Indexes);
            GridLayout.Attach(_indexes, "grid.indexes", settings ?? new UserSettings()); // A plan tab's Indexes: its menu, its columns
            _grid.AttachLayout(settings ?? new UserSettings());
            // The window's diagram menu and keys on the plan, as on a compare tab's
            PlanSide = new DiagramSide(_diagram, () => _shown?.Statement == null ? null : new[] { _shown.Statement }, () => ZoomChanged?.Invoke());
            _diagram.ZoomChanged += () => ZoomChanged?.Invoke();
            Disposed += (s, e) => _planCts?.Cancel();
            _headers = new PanelHeaders { Dock = _dock };
            _headers.AddFilter(_sessionsPanel, _grid.View);
            _headers.AddFilter(_indexesPanel, _indexes.View);
            _layout = new DockLayout(_dock, settings, LayoutKey, LayoutVersion, UpdateHeaders);
            _layout.KeepPanels();
            UpdateHeaders();
        }

        #endregion

        #region The deadlock

        // Whether a file is opened in a deadlock tab, not in a plan's: by its extension
        public static bool IsDeadlockFile(string path) => path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase);

        // An .xml file by its first element too: a deadlock saved from system_health. Read off the UI thread, a share may be slow; any other file is told at once
        public static async Task<bool> OpensAsDeadlockAsync(string path) =>
            IsDeadlockFile(path) || path.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) && await Task.Run(() => DeadlockGraph.IsDeadlockFile(path));

        // The file it came from; null for a pasted one
        public string FilePath { get; set; }

        public DeadlockGraph Deadlock
        {
            get => _graph.Graph;
            set
            {
                _graph.Graph = value;
                _grid.LoadDeadlock(value);
                // The victim, as the grid's first row
                _graph.Selected = value?.Sessions.FirstOrDefault();
                ShowPlanOf(_graph.Selected);
                UpdateHeaders();
            }
        }

        #endregion

        #region The steps

        // 1 to StepCount; 0 everything, no step current
        public int Step => _graph.Step;

        private int StepCount => Deadlock?.StepCount ?? 0;

        private void ShowStep(int step)
        {
            _graph.Step = step;
            _grid.Step = step >= 1 && step < StepCount ? Deadlock.Links[step - 1] : null;
            if (step == StepCount) _playTimer.Stop();
            UpdateHeaders();
        }

        // Play goes on from the step shown, from the first one when all are
        private void OnGraphButtonClick(object sender, ButtonEventArgs e)
        {
            var play = !_playTimer.Enabled;
            _playTimer.Stop();
            switch ((e.Button as CustomHeaderButton)?.Tag)
            {
                case "Previous": ShowStep(Step - 1); break;
                case "Next": ShowStep(Step + 1); break;
                case "Play":
                    if (play)
                    {
                        _playTimer.Start();
                        if (Step == 0 || Step == StepCount) ShowStep(1);
                    }
                    UpdateHeaders();
                    break;
            }
        }

        private void OnPlayTick(object sender, EventArgs e) => ShowStep(Step + 1);

        private void OnStepClicked(int step)
        {
            _playTimer.Stop();
            ShowStep(step);
        }

        #endregion

        #region Sessions and locks

        private void OnSessionSelected(DeadlockSession session)
        {
            _graph.Selected = session;
            ShowPlanOf(session);
        }

        // The grid selects its row silently
        private void OnSessionClicked(DeadlockSession session)
        {
            _grid.SelectSession(session);
            OnSessionSelected(session);
        }

        private bool _updatingHeaders;

        private void OnGroupingChecked(object sender, ButtonEventArgs e)
        {
            if (_updatingHeaders) return;
            _grid.ByLock = ((CustomHeaderButton)e.Button).Checked != true; // Pressed: by session, released: by lock
            UpdateHeaders();
        }

        // The headers' buttons as things stand; a layout loaded brings its own
        private void UpdateHeaders()
        {
            _updatingHeaders = true;
            try
            {
                _headers?.UpdateFilters();
                foreach (var b in _sessionsPanel.CustomHeaderButtons.OfType<CustomHeaderButton>().Where(b => (b.Tag as string) == "Connection"))
                {
                    b.ImageOptions.SvgImage = Icons.Get(Icons.Connect);
                    b.ImageOptions.SvgImageSize = new Size(16, 16);
                }
                foreach (var b in _sessionsPanel.CustomHeaderButtons.OfType<CustomHeaderButton>().Where(b => (b.Tag as string) == "Session"))
                {
                    b.Checked = !_grid.ByLock;
                    b.ImageOptions.SvgImage = Icons.Get(Icons.CompactPlan);
                    b.ImageOptions.SvgImageSize = new Size(16, 16);
                }
                foreach (var b in _graphPanel.CustomHeaderButtons.OfType<CustomHeaderButton>().Where(b => b.Tag is string))
                {
                    var tag = (string)b.Tag;
                    var pause = tag == "Play" && _playTimer.Enabled;
                    b.Enabled = tag == "Play" ? StepCount > 0 : tag == "Next" ? Step < StepCount : Step > 1;
                    if (tag == "Play") b.Caption = b.ToolTip = pause ? "Pause" : "Play: a step a second";
                    b.ImageOptions.SvgImage = Icons.Get(pause ? Icons.Pause : tag == "Play" ? Icons.Actual : tag == "Next" ? Icons.ExpandAll : Icons.CollapseJoins);
                    b.ImageOptions.SvgImageSize = new Size(16, 16);
                }
            }
            finally { _updatingHeaders = false; }
        }

        #endregion

        #region The plan

        private string _connectionString, _server;
        private int _commandTimeout;
        private CancellationTokenSource _planCts;
        // Plans read over this connection, by the statement's handle and offsets, with their indexes: asked for once
        private readonly System.Collections.Generic.Dictionary<string, PlanRead> _plans = new System.Collections.Generic.Dictionary<string, PlanRead>();

        private sealed class PlanRead
        {
            public DiagramContent Content;
            public PlanStatement Statement;
            public IndexesRead Indexes;
        }

        // Server the plans are read from (a connection chosen again reads them again); the selected session's at once
        public void UseConnection(string connectionString, string server, int commandTimeout)
        {
            _plans.Clear();
            _connectionString = connectionString;
            _server = server;
            _commandTimeout = commandTimeout;
            ShowPlanOf(_graph.Selected);
        }

        // The sessions' Connection, as a plan tab's Statements has its Connect
        private void OnSessionsButtonClick(object sender, ButtonEventArgs e)
        {
            if ((e.Button as CustomHeaderButton)?.Tag as string != "Connection") return;
            // The deadlock's database: the selected session's, else the first one named
            var database = new[] { _graph.Selected }.Concat(Deadlock?.Sessions ?? Enumerable.Empty<DeadlockSession>())
                .Select(s => s?.Database).FirstOrDefault(d => !string.IsNullOrEmpty(d));
            ConnectForm.Open(this, _settings ?? new UserSettings(), Icons.Connect, dlg =>
            {
                if (!IsDisposed) UseConnection(dlg.ConnectionString, dlg.Server, dlg.CommandTimeout);
            }, database);
        }

        // Plan of the session's statement from the server's cache, the header says whose or why there is none; a newer selection wins
        private async void ShowPlanOf(DeadlockSession session)
        {
            _planCts?.Cancel();
            var cts = _planCts = new CancellationTokenSource();
            Show(null);
            if (_connectionString == null) { _planPanel.Text = "Plan: Connection reads it from the server's cache"; return; }
            var whose = "Plan of " + session?.Name + " on " + _server;
            if (session?.SqlHandle == null) { _planPanel.Text = session == null ? "Plan" : whose + ": the deadlock names no statement"; return; }
            var key = BitConverter.ToString(session.SqlHandle) + "/" + session.StatementStart + "/" + session.StatementEnd;
            if (_plans.TryGetValue(key, out var known)) { Show(known); _planPanel.Text = whose; return; }
            _planPanel.Text = whose + ": reading...";
            try
            {
                var xml = await ExecutionStatsSource.GetCachedPlanAsync(_connectionString, session.SqlHandle, session.StatementStart, session.StatementEnd, _commandTimeout, cts.Token);
                if (xml == null)
                {
                    if (!cts.IsCancellationRequested && !IsDisposed) _planPanel.Text = whose + ": no longer in the cache";
                    return;
                }
                var arrowMode = _diagram.ArrowMode;
                var read = await Task.Run(() =>
                {
                    var plan = PlanParser.Parse(xml);
                    using (var measurer = new DiagramTextMeasurer())
                        return new PlanRead { Content = DiagramContent.Build(plan.Statements, measurer, arrowMode), Statement = plan.Statements.FirstOrDefault() };
                });
                if (cts.IsCancellationRequested || IsDisposed) return;
                Show(read);
                _planPanel.Text = whose + ": reading its indexes...";
                // Objects of its operators, as a plan tab's Indexes reads them; a failed query leaves the plan's names
                var objects = read.Statement?.Operators.SelectMany(op => op.Objects).ToList();
                string failed = null;
                try
                {
                    if (objects?.Count > 0) read.Indexes = await IndexSource.ReadAsync(_connectionString, objects, _commandTimeout, cts.Token);
                    failed = read.Indexes?.Errors.FirstOrDefault();
                }
                catch (Exception ex) when (!cts.IsCancellationRequested) { failed = ex.Message; }
                if (cts.IsCancellationRequested || IsDisposed) return;
                if (failed == null) _plans[key] = read; // A failed read is tried again
                Show(read);
                _planPanel.Text = whose + (failed != null ? ": indexes not read, " + failed.Split('\n')[0].Trim() : "");
            }
            // A newer selection, another connection or the tab closed: whatever the stop threw is not told
            catch (Exception) when (cts.IsCancellationRequested) { }
            // No plan for the statement (an EXEC of a system procedure), or the server refused: said in the header
            catch (Exception ex)
            {
                if (IsDisposed) return;
                _planPanel.Text = whose + (ex is FormatException ? ": no plan" : ": no plan, " + ex.Message.Split('\n')[0].Trim());
            }
        }

        private PlanRead _shown;

        // A plan read and its objects' indexes; null clears both
        private void Show(PlanRead read)
        {
            _shown = read;
            PlanSide.Heaviest.Forget();
            _diagram.Content = read?.Content;
            ZoomChanged?.Invoke(); // A plan or none: the window's zoom slider shows or goes
            _indexes.Read = read?.Indexes;
            _indexes.LoadStatement(read?.Statement);
        }

        #endregion

        #region The diagram

        // The plan as the window's diagram menu and keys act on it
        internal DiagramSide PlanSide { get; }

        // The plan's zoom changed, or a plan came or went: the window's zoom slider follows
        internal event Action ZoomChanged;

        // A right click on the plan: the window's diagram menu for it
        internal event Action<IPlanDiagram, Point> DiagramMenuRequested;

        private void OnDiagramMenuRequested(Point screen) { if (PlanSide.HasPlan) DiagramMenuRequested?.Invoke(PlanSide, screen); }

        // A click on another operator starts "Heaviest by ..." again
        private void OnDiagramNodeClicked(int statement, int node) => PlanSide.Heaviest.ForgetUnless(statement, node);

        // The window's figures and arrows, every diagram's
        public string CostMode { set => _diagram.CostMode = value; }
        public string ArrowMode { set => _diagram.ArrowMode = value; }
        public bool CumulativeCosts { set => _diagram.CumulativeCosts = value; }

        #endregion

        #region Layout

        // Once the view is first shown: before, the dock manager defers a layout loaded into its panels
        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            _layout.Restore();
        }

        // Another tab shown: the steps wait
        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible || !_playTimer.Enabled) return;
            _playTimer.Stop();
            UpdateHeaders();
        }

        // The main window's Reset window layout on this tab
        public void ResetLayout()
        {
            _layout.Reset();
            _layout.Save();
        }

        private void OnLayoutChanged(object sender, EventArgs e) => _layout.Save();

        #endregion
    }
}
