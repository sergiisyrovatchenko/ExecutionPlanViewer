using DevExpress.Utils;
using DevExpress.Utils.Menu;
using DevExpress.XtraBars;
using DevExpress.XtraBars.Docking;
using DevExpress.XtraEditors;
using DevExpress.XtraGrid.Views.Grid;
using ExecutionPlan.Core;
using ExecutionPlan.Core.Deadlocks;
using ExecutionPlan.Core.Diagram;
using ExecutionPlan.Render;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ExecutionPlan.Viewer
{
    // Main window: a DevExpress TabForm, a tab per open plan (PlanView), the Overview first, tool panels around the
    // Diagram panel, the status bar below. Only routes commands to the active plan
    public sealed partial class MainForm : TabForm
    {
        #region Fields

        // Bumped when the set of panels changes: an older saved layout is then not restored
        private const string PanelLayoutVersion = "0";
        // Panel layouts, each as the user left it: a plan tab's, a server plan tab's (Query panel), an execution stats tab's (its list; ShowLayoutOf)
        private const string PlanLayoutKey = "dock.layout", QueryLayoutKey = "dock.layout.query", StatsLayoutKey = "dock.layout.stats";
        private const int ThawAfterMs = 300;

        private readonly string[] _args;
        private readonly UserSettings _settings = UserSettings.Shared;
        private readonly RecentFiles _recent;
        private readonly PlanPanels _panels;
        private readonly PanelHeaders _headers; // The panels' header buttons: filters, Heavy Operators' figures, Reads' grouping
        private readonly QueryPanel _query; // The Query panel: the active server plan tab's query
        private readonly ExecutionStatsPanel _statsList; // The execution stats panel: the active execution stats tab's list
        private readonly CompareTabs _compares; // The tabs of two plans compared, shown in the Overview's place
        // One empty content container for every tab: plans are in the Diagram panel, the Overview over it. A page
        // without one gets its own, added on every switch, and every panel repaints
        private readonly TabFormContentContainer _sharedContent = new TabFormContentContainer { Dock = DockStyle.Fill };
        private readonly MainStatusBar _status; // The status bar's labels for the tab shown
        private readonly DockLayout _layout; // The panels as the user left them (settings "dock.layout", .query, .stats)
        private bool _showAll;
        private bool _cumulativeCosts;
        private bool _shown; // Before the first paint there is nothing to hide behind a curtain
        private bool _panelsLocked;
        private bool _overviewListed; // The Overview's grid lists the plans (RefreshOverview)
        private bool _closingTabs; // A tab menu's Close ... closes its tabs: the Overview listed once, after the last
        private IPlanDiagram _menuDiagram; // The diagram the diagram menu was opened on: a plan tab's, a compare tab's plan, a deadlock tab's
        private IZoomable _zoomTarget; // What the zoom presets set: the status bar's (MainStatusBar.Zoomed) or the diagram menu's, whichever opened last
        private SwitchCurtain _curtain;
        private int _freezeGeneration; // A late thaw of an older switch does not lift a newer curtain

        #endregion

        #region Setup

        // For the designer; the application passes its command line
        public MainForm() : this(null) { }

        public MainForm(string[] args)
        {
            InitializeComponent();
            _args = args ?? new string[0];
            ApplyTheme();
            _status = new MainStatusBar
            {
                Bars = _statusBars, Tips = _statusTips, Update = _statusUpdate, Zoom = _statusZoom, Info = _statusInfo,
                OpenTime = _statusOpenTime, ParseTime = _statusParseTime, RenderTime = _statusRenderTime, FrameTime = _statusFrameTime,
                Source = _statusSource, Memory = _statusMemory, Kind = _statusKind, Version = _statusVersion,
                PlanFigures = new[]
                {
                    _statusCost, _statusKind, _statusCompile, _statusDuration, _statusCpu, _statusUdf, _statusWaits, _statusReads,
                    _statusStatements, _statusMissing, _statusWarnings
                },
                ZoomSlider = _zoomSlider, ZoomSliderEdit = _zoomSliderEdit, FrameTimer = _frameStatusTimer, AppTimer = _appStatusTimer,
                OpenPlans = () => Application.OpenForms.OfType<MainForm>().SelectMany(f => f.Views)
            };
            _status.Attach();
            _panels = new PlanPanels
            {
                StatementGrid = _stmtGrid, StatementText = _statements, Operators = _grid, TableIo = _tableIo, MemoryGrants = _memoryGrants,
                Warnings = _warnings, Indexes = _indexes, Missing = _missing, Stats = _stats, Waits = _waits, Parameters = _parameters, HeavyOperators = _heavyOperators, Xml = _xml,
                Properties = _properties,
                StatementsPanel = _statementsPanel, TextPanel = _textPanel, OperatorsPanel = _operatorsPanel,
                ReadsPanel = _readsPanel, MemoryGrantsPanel = _memoryGrantsPanel, WarningsPanel = _warningsPanel, IndexesPanel = _indexesPanel, MissingIndexesPanel = _missingIndexesPanel, StatsPanel = _statsPanel,
                WaitsPanel = _waitsPanel, ParametersPanel = _parametersPanel, HeavyOperatorsPanel = _heavyOperatorsPanel, XmlPanel = _xmlPanel, PropertiesPanel = _propertiesPanel,
                Connect = ConnectPlan
            };
            _panels.Attach(_settings);
            _heaviestHeader = new HeaviestHeader(_dock, _diagramPanel); // The header's spacer from the start
            _headers = new PanelHeaders
            {
                Dock = _dock, DiagramPanel = _diagramPanel, HeavyOperatorsPanel = _heavyOperatorsPanel, ReadsPanel = _readsPanel, QueryPanel = _queryPanel,
                ExecutionStatsPanel = _executionStatsPanel,
                Panels = _panels, HeavyOperators = _heavyOperators, TableIo = _tableIo,
                PercentCost = _percentCostMenu, PercentDuration = _percentDurationMenu, PercentCpu = _percentCpuMenu, PercentIo = _percentIoMenu
            };
            _headers.Attach();
            _query = new QueryPanel
            {
                Panel = _queryPanel, Host = _queryPanelContainer, Bars = _statusBars, Menu = _queryMenu,
                UndoItem = _queryUndoMenu, FormatItem = _queryFormatMenu, CommentItems = new BarItem[] { _queryCommentMenu, _queryUncommentMenu }, Headers = _headers, ChangeConnection = ChangeConnection
            };
            _query.Attach();
            _statsList = new ExecutionStatsPanel { Panel = _executionStatsPanel, Grid = _executionStats, Headers = _headers, ChangeConnection = ChangeStatsConnection };
            _statsList.Attach(_settings);
            _overviewPage.ContentContainer = _sharedContent;
            _overviewPage.Tag = this; // Whose Overview it is (see GiveBack)
            SetTip(_overviewPage, "Every open plan with its totals; click a row to show it");
            FitMinimumToScreen();
            RestoreWindowBounds();
            _showAll = _settings.GetBool("allStatements", false);
            _allStatementsMenu.Checked = _showAll;
            CheckCostMode(_settings.Get("costMode", DiagramCostMode.Cost));
            CheckArrowMode(_settings.Get("arrowMode", DiagramArrowMode.ActualRows));
            _cumulativeCosts = _settings.GetBool(PlanView.CumulativeCostsKey, false);
            _cumulativeCostsMenu.Checked = _cumulativeCosts;
            FormatSqlButton.Checked = _panels.FormatSql = _settings.GetBool(FormatSqlKey, false);

            _recent = new RecentFiles(_settings);
            // In every window: the settings they come from are one for all
            _recent.Changed += () => { foreach (var window in Application.OpenForms.OfType<MainForm>().Union(new[] { this })) window._overview.ShowRecentFiles(_recent.Entries); };
            _overview.UseSettings(_settings);
            _overview.ShowRecentFiles(_recent.Entries);
            _overview.ShowRequested += e => { var page = PageOf(e.Tag); if (page != null) _planTabs.SelectedPage = page; };
            _overview.CloseRequested += e => CloseTab(PageOf(e.Tag));
            _overview.RowMenuShowing += (e, menu) => AddTabItems(menu, PageOf(e.Tag), null);
            _compares = new CompareTabs(_planTabs, _overviewContainer, _overview, _sharedContent, _settings);
            _overview.CompareRequested += _compares.Open;
            _compares.ShownChanged += RefreshStatus;
            _compares.DiagramMenuRequested += OnViewDiagramMenuRequested;
            _overview.OpenRequested += OpenFileDialog;
            _overview.PasteRequested += PasteFromClipboard;
            _overview.ServerRequested += GetPlanFromServer;
            _overview.StatsRequested += GetExecutionStats;
            _overview.RecentRequested += OpenRecent;
            _overview.RecentCompareRequested += CompareRecent;
            _overview.RecentRemoveRequested += path => _recent.Remove(path);
            _overview.RecentClearRequested += () => _recent.Clear();
            // The icons the list of the open tabs draws its rows with (its HTML template names them)
            foreach (var icon in new[] { Icons.Actual, Icons.Estimated, Icons.Connect, Icons.Compare, Icons.Deadlock, Icons.ExecutionStats, Icons.PlanSize, Icons.Close }) _tabsIcons.Add(icon, Icons.Get(icon));
            ShowTabCount();
            // Panel layout before the window's handles exist: restored later, it laid the created panels out twice. The
            // dock manager finishes its setup first (else on form load): before that, the designer's layout kept for
            // Reset window layout came out wrong (the statement text no longer left of the diagram)
            _dock.ForceInitialize();
            _layout = new DockLayout(_dock, _settings, PlanLayoutKey, PanelLayoutVersion, OnLayoutLoaded);
            _xmlPanel.Close(); // The plan's XML is opened from the View menu when wanted: closed in the default layout
            _queryPanel.Close();
            _topGroup.ActiveChild = _executionStatsPanel;
            _layout.KeepDefault(StatsLayoutKey); // An execution stats tab's: its list in front of the Statements
            PlanPanels.Activate(_queryPanel);
            _executionStatsPanel.Close();
            _topGroup.ActiveChild = _queryPanel;
            _layout.KeepDefault(QueryLayoutKey); // A server plan tab's: the Query in front of the Statements
            _queryPanel.Close(); // A plan tab's has neither
            _layout.Restore();
            _headers.Space();
            _headers.UpdateHeavyOperators(true);
            LockPanels();
            CheckDetailPanels();
        }

        // The title row holds the icon and the menu, and the tab strip paints Text there: it reads empty outside the
        // designer. The window keeps its title (Title) for the taskbar and Alt+Tab
        public override string Text
        {
            get => DesignMode ? base.Text : "";
            set => base.Text = value;
        }

        public string Title => base.Text;

        private void ApplyTheme()
        {
            _statements.Font = _missing.Font = SyntaxHighlighter.CodeFont;
            // Selected row of every grid is grey (Theme.GridSelection), focused or not: the skin's pale blue of a
            // focused grid reads as a second kind of selection
            var selection = Theme.GridSelection.ToColor();
            void Grey(params DevExpress.Utils.AppearanceObject[] appearances) { foreach (var a in appearances) a.BackColor = selection; }
            void Paint(Control parent)
            {
                foreach (Control c in parent.Controls)
                {
                    if (c is DevExpress.XtraGrid.GridControl grid)
                        foreach (var view in grid.Views.OfType<GridView>()) Grey(view.Appearance.FocusedRow, view.Appearance.SelectedRow, view.Appearance.HideSelectionRow);
                    else if (c is DevExpress.XtraVerticalGrid.VGridControlBase vgrid) Grey(vgrid.Appearance.FocusedRow, vgrid.Appearance.FocusedCell, vgrid.Appearance.FocusedRecord);
                    Paint(c);
                }
            }
            Paint(this);
        }

        #endregion

        #region The window

        private void OnFormLoad(object sender, EventArgs e)
        {
            OpenFiles(_args.Where(File.Exists));
            // SelectedPageChanged does not fire for the first page; a window opened by a dragged tab shows that tab now
            if (_planTabs.SelectedPage == _overviewPage || _args.Length == 0 && _owned.Count > 0) OnTabChanged();
        }

        private void OnFormShown(object sender, EventArgs e)
        {
            _shown = true;
            MainStatusBar.Started();
            RefreshStatus(); // The Overview's start time at once
            ShowUpdate();
        }

        // A newer release (UpdateCheck, once per process): offered on the status bar
        private async void ShowUpdate()
        {
            var release = await UpdateCheck.Available;
            if (release == null || IsDisposed) return;
            _status.ShowRelease(release);
        }

        private void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            // Only the last window saves its bounds and layout: each would overwrite the others'
            if (Application.OpenForms.OfType<MainForm>().Any(f => f != this && f.Visible)) return;
            SaveWindowBounds();
            _layout.Save();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (LastActive == this) LastActive = null;
            _curtain?.Dispose();
            _curtain = null;
            base.OnFormClosed(e);
        }

        private void OnDragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop) || e.Data.GetDataPresent(DataFormats.UnicodeText))
                e.Effect = DragDropEffects.Copy;
        }

        private void OnDragDrop(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
                OpenFiles((string[])e.Data.GetData(DataFormats.FileDrop) ?? Array.Empty<string>());
            else if (e.Data.GetDataPresent(DataFormats.UnicodeText))
                LoadPlanText((string)e.Data.GetData(DataFormats.UnicodeText), "The dropped text", "Plan");
        }

        // Falls back to the default (minimum size, centred) when the saved rectangle is on no current screen or below the minimum
        private void RestoreWindowBounds()
        {
            var parts = _settings.Get("win.bounds").Split(',');
            if (parts.Length == 4 && parts.All(p => int.TryParse(p, NumberStyles.Integer, CultureInfo.InvariantCulture, out _)))
            {
                var n = Array.ConvertAll(parts, p => int.Parse(p, CultureInfo.InvariantCulture));
                var rect = new Rectangle(n[0], n[1], n[2], n[3]);
                if (rect.Width >= MinimumSize.Width && rect.Height >= MinimumSize.Height && Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(rect)))
                {
                    StartPosition = FormStartPosition.Manual;
                    Bounds = rect;
                    if (_settings.Get("win.state") == "Maximized") WindowState = FormWindowState.Maximized;
                    return;
                }
            }
            StartPosition = FormStartPosition.CenterScreen;
            Size = MinimumSize;
        }

        // The smallest window: the smallest screen the viewer is laid out for, at 100 %
        private static readonly Size MinimumWindow = new Size(1500, 900);

        // Never smaller than MinimumWindow scaled with the screen's DPI (not with the designer's font scaling, which took
        // 3 % off the height), nor larger than the screen: at 150 % the DPI alone would ask 2250 x 1350 of 1920 x 1080
        private void FitMinimumToScreen()
        {
            var scale = DeviceDpi / 96.0; // The screen's DPI alone (XtraForm's LogicalToDeviceUnits adds its font scaling)
            var wanted = new Size((int)Math.Round(MinimumWindow.Width * scale), (int)Math.Round(MinimumWindow.Height * scale));
            var area = Screen.FromControl(this).WorkingArea.Size;
            var fit = new Size(Math.Min(wanted.Width, area.Width), Math.Min(wanted.Height, area.Height));
            if (fit != MinimumSize) MinimumSize = fit;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            FitMinimumToScreen();
        }

        protected override void OnDpiChanged(DpiChangedEventArgs e)
        {
            base.OnDpiChanged(e);
            FitMinimumToScreen();
        }

        private void SaveWindowBounds()
        {
            var r = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            _settings.Set("win.bounds", string.Join(",", new[] { r.X, r.Y, r.Width, r.Height }.Select(v => v.ToString(CultureInfo.InvariantCulture))));
            _settings.Set("win.state", WindowState == FormWindowState.Maximized ? "Maximized" : "Normal");
            _settings.Save();
        }

        #endregion

        #region Layout of the centre

        // Front to back: the Overview's container while shown, the panels' host (_dockHost: the DockManager does not
        // re-order every panel when the tab strip adds its container), the empty shared one. Set only when it differs: this runs on every layout pass
        private void ArrangeCentre()
        {
            if (_overviewContainer == null || _dockHost == null) return; // The base constructor lays out before InitializeComponent
            PlaceOverview();
            var hostIndex = _overviewContainer.Visible ? 1 : 0;
            if (_dockHost.Parent == this && Controls.GetChildIndex(_dockHost) > hostIndex) Controls.SetChildIndex(_dockHost, hostIndex);
            if (_diagramPanel.Parent == _dockHost && _diagramPanel.Dock == DockingStyle.Fill && _dockHost.Controls.GetChildIndex(_diagramPanel) != 0)
                _dockHost.Controls.SetChildIndex(_diagramPanel, 0);
        }

        // The Overview lies over everything between tab strip and status bar; the panels stay laid out underneath
        private void PlaceOverview()
        {
            // Not on the window yet while InitializeComponent adds the controls
            if (!_overviewContainer.Visible || _overviewContainer.Parent != this) return;
            _overviewContainer.Dock = DockStyle.None;
            var top = _planTabs.Bottom;
            var bottom = _statusDockBottom.Visible ? _statusDockBottom.Top : ClientSize.Height;
            _overviewContainer.Bounds = new Rectangle(0, top, ClientSize.Width, Math.Max(0, bottom - top));
            if (Controls.GetChildIndex(_overviewContainer) != 0) Controls.SetChildIndex(_overviewContainer, 0);
        }

        protected override void OnControlAdded(ControlEventArgs e)
        {
            base.OnControlAdded(e);
            ArrangeCentre();
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            var size = _dockHost?.Size ?? Size.Empty;
            Dictionary<DockPanel, int> rows = SidesOf(true), columns = SidesOf(false);
            base.OnLayout(levent);
            ArrangeCentre();
            if (_dockHost != null && _dockHost.Size != size) GiveDiagramRoom(rows, columns, size);
        }

        // The diagram has what the panels around it leave, and those keep their sizes: a window made smaller, or a layout
        // left in a larger one, left it its header alone. It is given a third of the window (less when the user had left it
        // less, but for the header alone), the panels their own sizes again as the window grows
        private const double DiagramShare = 1 / 3.0, HeaderShare = 0.1;

        // Panels above and below the diagram, or left and right of it: their sizes as the user left them in a window of size Of, and as given last
        private sealed class Sides
        {
            public Dictionary<DockPanel, int> Own, Given;
            public int Of;
        }

        private readonly Sides _rows = new Sides(), _columns = new Sides();

        private Dictionary<DockPanel, int> SidesOf(bool rows) => (_dock?.RootPanels.Cast<DockPanel>() ?? Enumerable.Empty<DockPanel>())
            .Where(p => p.Visibility == DockVisibility.Visible && (rows ? p.Dock == DockingStyle.Top || p.Dock == DockingStyle.Bottom : p.Dock == DockingStyle.Left || p.Dock == DockingStyle.Right))
            .ToDictionary(p => p, p => rows ? p.Height : p.Width);

        // What the panels and their host were before the window was minimized: laid out meanwhile, they shrink to their headers
        private (Dictionary<DockPanel, int> Rows, Dictionary<DockPanel, int> Columns, Size Host) _minimized;

        // The panels' host was of size was, the sides around the diagram of the sizes rows and columns
        private void GiveDiagramRoom(Dictionary<DockPanel, int> rows, Dictionary<DockPanel, int> columns, Size was)
        {
            if (_dockHost.Size.IsEmpty) { _minimized = (rows, columns, was); return; }
            if (was.IsEmpty) (rows, columns, was) = _minimized;
            if (was.IsEmpty) return;
            _dock.BeginUpdate(); // Laid out once for all of them
            try
            {
                GiveDiagramRoom(_rows, rows, was.Height, _dockHost.Height, true);
                GiveDiagramRoom(_columns, columns, was.Width, _dockHost.Width, false);
            }
            finally { _dock.EndUpdate(); }
        }

        private void GiveDiagramRoom(Sides sides, Dictionary<DockPanel, int> before, int was, int now, bool rows)
        {
            if (before.Count == 0) return;
            // Moved, opened or closed by the user since: these are their sizes now
            if (sides.Given == null || sides.Given.Count != before.Count || before.Any(p => !sides.Given.TryGetValue(p.Key, out var given) || given != p.Value))
            {
                sides.Own = before;
                sides.Of = was;
            }
            double own = sides.Own.Values.Sum();
            var left = 1 - own / sides.Of;
            var share = left < HeaderShare ? DiagramShare : Math.Min(DiagramShare, left);
            var scale = Math.Min(1, now * (1 - share) / own);
            foreach (var p in sides.Own)
            {
                var size = (int)(p.Value * scale);
                if (rows) p.Key.Height = size; else p.Key.Width = size;
            }
            sides.Given = SidesOf(rows);
        }

        // Floating panels are separate windows: the Overview puts them away, a plan tab brings them back
        private void ShowFloatingPanels(bool show)
        {
            foreach (DockPanel panel in _dock.Panels)
                if (panel.FloatForm != null && !panel.FloatForm.IsDisposed && panel.Visibility != DockVisibility.Hidden)
                    panel.FloatForm.Visible = show;
        }

        // Every tab's PlanView is in the Diagram panel, the active one visible
        private void ShowActiveDocument(PlanView active)
        {
            foreach (Control c in _diagramPanelContainer.Controls)
                if (c is PlanView v && v != active) v.Visible = false;
            if (active == null) return;
            active.Visible = true;
            active.BringToFront();
        }

        #endregion

        #region Panels' layout

        // A layout brings its header buttons as they were saved: the Reads grouping's and Format SQL the window's again
        private void OnLayoutLoaded()
        {
            _headers.UpdateTableIo();
            FormatSqlButton.Checked = _panels.FormatSql;
        }

        // View > Reset window layout: the layout shown, a plan tab's, a server plan tab's or an execution stats tab's
        private void ResetPanelLayout()
        {
            _layout.Reset();
            LayoutShown();
            _layout.Save();
        }

        // What a loaded layout does not bring: header spacing, buttons of the Heavy Operators, Query, execution stats and Statements panels, locked panels
        // A server's or execution stats layout as the designer's: the Query or the list first in its group (a layout
        // loaded over another, where it is closed, puts it last), sharing the height with the Diagram half and half at
        // the window's size (a panel docked at the top keeps its height as the window grows)
        private void LayoutShown()
        {
            _headers.Space();
            EnableCostModes(Active);
            LockPanels();
            _query.ShowButtons();
            _statsList.ShowButtons();
            _panels.ShowPlanButtons();
            var own = _layout.Key == QueryLayoutKey ? _queryPanel : _layout.Key == StatsLayoutKey ? _executionStatsPanel : null;
            if (own != null && _layout.IsDefault && own.Visibility == DockVisibility.Visible)
            {
                own.Index = 0;
                var top = own.ParentPanel ?? own;
                top.Height = (top.Height + _diagramPanel.Height) / 2;
            }
            GiveDiagramRoom(SidesOf(true), SidesOf(false), _dockHost.Size);
        }

        // Plan, server plan and execution stats tabs have a layout each: with the Query panel, with the list, with
        // neither. Switched when a tab of another kind is shown; the Overview, compare and deadlock tabs cover the
        // panels and leave them as they are
        private void ShowLayoutOf(PlanView view)
        {
            if (view == null) return;
            var server = view as ServerPlanView;
            var stats = view as ExecutionStatsView;
            var key = server != null ? QueryLayoutKey : stats != null ? StatsLayoutKey : PlanLayoutKey;
            _query.Bind(server);
            _statsList.Bind(stats);
            if (_layout.Key != key)
            {
                _layout.Use(key);
                LayoutShown();
            }
            ShowOwnPanel(_queryPanel, server != null);
            ShowOwnPanel(_executionStatsPanel, stats != null);
        }

        // Tab's own panel (the Query, the list) is there with its tab alone: in a group again if it was closed, a new one
        private void ShowOwnPanel(DockPanel panel, bool shown)
        {
            if (shown && panel.Visibility == DockVisibility.Hidden) { PlanPanels.Activate(panel); LockPanels(); }
            else if (!shown && panel.Visibility != DockVisibility.Hidden) panel.Close();
        }

        private DockPanel[] LockedPanels => new[] { _diagramPanel, _statementsPanel, _textPanel };

        // Diagram, Statements and Statement text are never closed. A restored layout brings its own options, so they are set again after one
        private void LockPanels()
        {
            _dock.DockingOptions.ShowCaptionImage = true;
            foreach (var panel in LockedPanels)
            {
                panel.Options.ShowCloseButton = false;
                if (panel.Visibility == DockVisibility.Hidden) panel.Show();
            }
            // Statements, Query and execution stats are never auto hidden (nor their group: it shows its active panel's buttons)
            foreach (var panel in new[] { _statementsPanel, _queryPanel, _executionStatsPanel, _statementsPanel.ParentPanel, _queryPanel.ParentPanel, _executionStatsPanel.ParentPanel })
                if (panel != null) panel.Options.ShowAutoHideButton = false;
            if (_panelsLocked) return;
            _panelsLocked = true;
            // The Query panel neither, while a server plan tab is shown, the execution stats panel while a stats tab is
            _dock.ClosingPanel += (s, e) =>
            {
                if (LockedPanels.Contains(e.Panel) || e.Panel == _queryPanel && _query.View != null || e.Panel == _executionStatsPanel && _statsList.View != null) e.Cancel = true;
            };
        }

        #endregion

        #region Main menu

        private void OnOpenClick(object sender, EventArgs e) => OpenFileDialog();

        // Ctrl+O in the query opens a script into it (QueryPanel), not a plan
        private void OnShortcutItemClick(object sender, ShortcutItemClickEventArgs e)
        {
            if (e.Item == _openMenu && _query.Editor != null && _query.Editor.Focused) e.Cancel = true;
        }

        private void OnOpenInBrowserClick(object sender, ItemClickEventArgs e) => Active?.OpenInBrowser();
        private void OnConnectClick(object sender, EventArgs e) => GetPlanFromServer();
        private void OnAllStatementsClick(object sender, EventArgs e) => SetShowAll(_allStatementsMenu.Checked);
        private void OnOverviewClick(object sender, EventArgs e) => _planTabs.SelectedPage = _overviewPage;
        private void OnResetLayoutClick(object sender, ItemClickEventArgs e)
        {
            if (CompareTabs.ViewOf(_planTabs.SelectedPage) is CompareView compare) compare.ResetLayout();
            else if (_planTabs.SelectedPage?.Tag is DeadlockView deadlock) deadlock.ResetLayout();
            else ResetPanelLayout();
        }
        private void OnPercentageMenuClick(object sender, ItemClickEventArgs e) { if (e.Item.Tag is string mode) SetCostMode(mode); }
        private void OnArrowMenuClick(object sender, ItemClickEventArgs e) { if (e.Item.Tag is string mode) SetArrowMode(mode); }
        private void OnCumulativeCostsClick(object sender, ItemClickEventArgs e) => SetCumulativeCosts(_cumulativeCostsMenu.Checked);

        #endregion

        #region Diagram menu

        // A right click on a diagram (a plan's, a compare or a deadlock tab's): the one menu of the window, for it
        private void OnViewDiagramMenuRequested(IPlanDiagram diagram, Point screen)
        {
            _menuDiagram = diagram;
            _diagramMenu.ShowPopup(screen);
        }

        // Zoom has the status bar's presets, for that diagram alone; of the figures only the cost for an
        // estimated plan; arrow modes only for an actual one; All statements and Open in Browser only on
        // a plan tab
        private void OnDiagramMenuBeforePopup(object sender, CancelEventArgs e)
        {
            var diagram = _menuDiagram;
            _zoomTarget = diagram;
            CheckZoomPresets();
            var actual = diagram == null || diagram.IsActual;
            foreach (BarItemLink link in _diagramMenu.ItemLinks)
            {
                if (Array.IndexOf(ArrowItems, link.Item) >= 0) link.Visible = actual;
                else if (link.Item == _allStatementsMenu || link.Item == _openInBrowserMenu) link.Visible = diagram is PlanView;
                else if (link.Item == _percentDurationMenu || link.Item == _percentCpuMenu || link.Item == _percentIoMenu) link.Visible = actual;
                // The line under All statements over the first figure shown; none at the top
                if (link.Item == _percentDurationMenu) link.BeginGroup = diagram is PlanView;
                else if (link.Item == _percentCostMenu) link.BeginGroup = diagram is PlanView && !actual;
            }
            HeaviestSteps.ShowItems(_diagramMenu, HeaviestItems, diagram?.Heaviest, actual);
        }

        // "Heaviest by ...": to the operator with the most of a figure of its own, or on to the next; past the last
        // the steps are over and the heaviest is next (PlanView.Heaviest); back and forth through the Diagram panel's header
        private BarButtonItem[] HeaviestItems => new[] { _heaviestDurationMenu, _heaviestCpuMenu, _heaviestReadsMenu, _heaviestCostMenu };
        private readonly HeaviestHeader _heaviestHeader; // The active tab's steps

        private void OnHeaviestClick(object sender, ItemClickEventArgs e)
        {
            var i = Array.IndexOf(HeaviestItems, e.Item);
            if (i >= 0) _menuDiagram?.Heaviest.Next(HeaviestSteps.Kinds[i]);
        }

        private void OnCollapseAllClick(object sender, ItemClickEventArgs e) => _menuDiagram?.CollapseAllJoins();
        private void OnCompactPlanClick(object sender, ItemClickEventArgs e) => _menuDiagram?.CompactPlan();
        private void OnExpandAllClick(object sender, ItemClickEventArgs e) => _menuDiagram?.ExpandAll();

        #endregion

        #region Keyboard

        [DllImport("user32.dll")] private static extern IntPtr GetFocus();

        // Alt+1 .. Alt+4: heaviest steps on the active tab (HeaviestSteps.KindOfKey). F12: list of open tabs. Ctrl+W:
        // closes the tab (not the Overview). Ctrl+R: execution stats of a server. F5: Refresh on an execution stats
        // tab. Ctrl+Space: next tab to the right, with Shift to the left, round past the end
        // Ctrl+A: All statements on a plan tab, outside a text box (there Select all). Ctrl+1 .. Ctrl+3: Compact plan,
        // Expand all, Collapse all
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.F12)
            {
                ShowTabsList();
                return true;
            }
            // Ctrl+V: a plan from the clipboard; in a box being typed in (query, search, a property's editor) the box's own paste
            if (keyData == (Keys.Control | Keys.V) && !(FromHandle(GetFocus()) is TextBoxBase box && !box.ReadOnly))
            {
                PasteFromClipboard();
                return true;
            }
            // Ctrl+S: the active plan saved (the Statements panel's Save plan); in the query, the query (QueryPanel)
            if (keyData == (Keys.Control | Keys.S) && !(_query.Editor?.Focused ?? false))
            {
                Active?.SaveAs();
                return true;
            }
            if (keyData == (Keys.Control | Keys.R))
            {
                GetExecutionStats();
                return true;
            }
            if (keyData == Keys.F5 && Active is ExecutionStatsView stats)
            {
                stats.RefreshStats();
                return true;
            }
            if (keyData == (Keys.Control | Keys.W) && _planTabs.SelectedPage != _overviewPage)
            {
                CloseTab(_planTabs.SelectedPage);
                return true;
            }
            if (keyData == (Keys.Control | Keys.Space) || keyData == (Keys.Control | Keys.Shift | Keys.Space))
            {
                var pages = Pages.ToList();
                var step = (keyData & Keys.Shift) != 0 ? pages.Count - 1 : 1;
                if (pages.Count > 1) _planTabs.SelectedPage = pages[(pages.IndexOf(_planTabs.SelectedPage) + step) % pages.Count];
                return true;
            }
            if (keyData == (Keys.Control | Keys.A) && Active != null && !(FromHandle(GetFocus()) is TextBoxBase))
            {
                SetShowAll(!_showAll);
                return true;
            }
            var diagram = (IPlanDiagram)Active ?? CompareTabs.ViewOf(_planTabs.SelectedPage)?.ActiveSide ?? (_planTabs.SelectedPage?.Tag as DeadlockView)?.PlanSide;
            if (diagram == null) return base.ProcessCmdKey(ref msg, keyData);
            switch (keyData)
            {
                case Keys.Control | Keys.D1: diagram.CompactPlan(); return true;
                case Keys.Control | Keys.D2: diagram.ExpandAll(); return true;
                case Keys.Control | Keys.D3: diagram.CollapseAllJoins(); return true;
            }
            if (HeaviestSteps.KindOfKey(keyData) is ShareKind kind)
            {
                diagram.Heaviest.Next(kind);
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        // A key pressed in a floating panel (DockLayout): a window of its own, where neither ProcessCmdKey nor the menu's
        // shortcuts get it. True when it was a command's
        internal bool RunShortcut(Keys keyData)
        {
            var item = _statusBars.Items.Cast<BarItem>().FirstOrDefault(i => i.ItemShortcut.IsExist && i.ItemShortcut.Key == keyData);
            if (item == _openMenu && _query.Editor != null && _query.Editor.Focused) return false; // As OnShortcutItemClick
            if (item != null) { item.PerformClick(); return true; }
            var msg = new Message();
            return ProcessCmdKey(ref msg, keyData);
        }

        #endregion

        #region Panels of the View menu

        // View > a panel (Tag: its index in PlanPanels.DetailPanels), checked while open; a click opens a closed one in front,
        // where it was, and closes an open one. Without panels (Overview, compare, deadlock tab) the item stays as it was
        private void OnDetailTabMenuClick(object sender, ItemClickEventArgs e)
        {
            var panels = _panels.DetailPanels;
            if (!(e.Item is BarCheckItem item) || !(e.Item.Tag is int index) || index < 0 || index >= panels.Length) return;
            if (Active == null) { CheckDetailPanels(); return; }
            if (item.Checked) PlanPanels.Activate(panels[index]);
            else panels[index].Close();
        }

        // A panel opened or closed, by the menu, its x or a layout: the menu shows it
        private void OnPanelVisibilityChanged(object sender, VisibilityChangedEventArgs e) => CheckDetailPanels();

        private void CheckDetailPanels()
        {
            var panels = _panels?.DetailPanels;
            if (panels == null) return;
            // Each item by its Tag, as OnDetailTabMenuClick reads it
            foreach (var item in new[] { _heavyOperatorsMenu, _operatorsMenu, _readsMenu, _memoryGrantsMenu, _waitsMenu, _statsMenu, _parametersMenu, _missingIndexesMenu, _warningsMenu, _indexesMenu, _xmlMenu, _propertiesMenu })
                if (item.Tag is int i && i >= 0 && i < panels.Length) item.Checked = panels[i].Visibility != DockVisibility.Hidden;
        }

        #endregion

        #region What the diagrams show

        // An estimated plan has the cost alone (no duration; its CPU and I/O are one execution's and overstate a
        // repeated operator): the header's buttons are not offered on its tab, the choice is kept
        private void EnableCostModes(PlanView view) => _headers.UpdateHeavyOperators(view == null || view.IsActual);

        private BarCheckItem[] ArrowItems => new[] { _arrowActualRowsMenu, _arrowEstimatedRowsMenu };

        // What the figure above every operator is a share of: the same in every tab, compare and deadlock ones too,
        // remembered for the next tab and start
        private void SetCostMode(string mode)
        {
            mode = DiagramCostMode.Normalize(mode);
            foreach (var tab in DiagramTabs) tab.CostMode = mode;
            _settings.Set("costMode", mode);
            _settings.Save();
            CheckCostMode(mode);
        }

        private void CheckCostMode(string mode)
        {
            mode = DiagramCostMode.Normalize(mode);
            foreach (var item in new[] { _percentCostMenu, _percentDurationMenu, _percentCpuMenu, _percentIoMenu })
                item.Checked = (string)item.Tag == mode;
        }

        // What the arrows carry: the same in every tab, compare and deadlock ones too, remembered for the next tab and start
        private void SetArrowMode(string mode)
        {
            mode = DiagramArrowMode.Normalize(mode);
            foreach (var tab in DiagramTabs) tab.ArrowMode = mode;
            _settings.Set("arrowMode", mode);
            _settings.Save();
            CheckArrowMode(mode);
        }

        private void CheckArrowMode(string mode)
        {
            mode = DiagramArrowMode.Normalize(mode);
            foreach (var item in ArrowItems) item.Checked = (string)item.Tag == mode;
        }

        // Show Cumulative Costs: percentages with the inputs' in every tab, compare and deadlock ones too, remembered
        // for the next tab and start
        private void SetCumulativeCosts(bool on)
        {
            _cumulativeCostsMenu.Checked = on;
            if (_cumulativeCosts == on) return;
            _cumulativeCosts = on;
            foreach (var tab in DiagramTabs) tab.CumulativeCosts = on;
            _settings.Set(PlanView.CumulativeCostsKey, on);
            _settings.Save();
        }

        // "All statements": every tab's diagram shows the whole plan
        private void SetShowAll(bool showAll)
        {
            _allStatementsMenu.Checked = showAll;
            if (_showAll == showAll) return;
            _showAll = showAll;
            _settings.Set("allStatements", showAll);
            _settings.Save();
            foreach (var view in Views) view.ShowAll = showAll;
        }

        #endregion

        #region Text panels and properties

        // Text box the text panels' menu is open on: both share the query editor's Cut / Copy / Paste / Select all
        // (read-only boxes: Cut and Paste stay off)
        private RichTextBox _menuBox;

        private void OnTextMenuBeforePopup(object sender, CancelEventArgs e)
        {
            _menuBox = sender == _queryMenu ? _query.Editor : sender == _statementsMenu ? _statements : _missing;
            if (_menuBox == null) { e.Cancel = true; return; }
            _textCopyMenu.Enabled = _menuBox.SelectionLength > 0;
            _textCutMenu.Enabled = _textCopyMenu.Enabled && !_menuBox.ReadOnly;
            // Not Clipboard.ContainsText: it waits a second and throws while another program holds the clipboard
            _textPasteMenu.Enabled = _menuBox.CanPaste(DataFormats.GetFormat(DataFormats.UnicodeText));
            _textSelectAllMenu.Enabled = _menuBox.TextLength > 0;
        }

        private void OnTextCutClick(object sender, ItemClickEventArgs e) => _menuBox?.Cut();
        private void OnTextCopyClick(object sender, ItemClickEventArgs e) { if (_menuBox?.SelectionLength > 0) _menuBox.Copy(); }
        private void OnTextPasteClick(object sender, ItemClickEventArgs e) => _menuBox?.Paste(DataFormats.GetFormat(DataFormats.UnicodeText));
        private void OnTextSelectAllClick(object sender, ItemClickEventArgs e) => _menuBox?.SelectAll();
        private void OnQueryUndoClick(object sender, ItemClickEventArgs e) => _query.Undo();
        private void OnQueryFormatClick(object sender, ItemClickEventArgs e) => _query.Format();
        private void OnQueryCommentClick(object sender, ItemClickEventArgs e) => _query.Comment(true);
        private void OnQueryUncommentClick(object sender, ItemClickEventArgs e) => _query.Comment(false);

        // Format SQL, the Statement text's header button (Tag "FormatSql"): pressed, every statement's text is broken
        // into clauses; let go, as the plan has it. Remembered
        private const string FormatSqlKey = "formatSql";
        private CustomHeaderButton FormatSqlButton => _textPanel.CustomHeaderButtons.OfType<CustomHeaderButton>().Single(b => b.Tag as string == "FormatSql");

        private void OnFormatSqlChecked(object sender, DevExpress.XtraBars.Docking2010.ButtonEventArgs e)
        {
            if (e.Button != FormatSqlButton || _dock.IsDeserializing) return; // A layout's button, set again after it (OnLayoutLoaded)
            _panels.FormatSql = FormatSqlButton.Checked;
            if (_settings.GetBool(FormatSqlKey, false) == _panels.FormatSql) return;
            _settings.Set(FormatSqlKey, _panels.FormatSql);
            _settings.Save();
        }

        // Property's value opens in its editor to be selected and copied, never changed: the grid looks and acts editable
        private void OnPropertyEditorShown(object sender, EventArgs e)
        {
            if (_properties.ActiveEditor != null) _properties.ActiveEditor.Properties.ReadOnly = true;
        }

        // Ctrl+C on a property: its value, a check box's as True / False (an open editor copies its own selection)
        private void OnPropertiesKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != Keys.C || e.Modifiers != Keys.Control || _properties.ActiveEditor != null || _properties.FocusedRow == null) return;
            _panels.CopyText(Convert.ToString(_properties.GetCellValue(_properties.FocusedRow, 0), System.Globalization.CultureInfo.InvariantCulture));
            e.Handled = true;
        }

        private void OnTextBoxKeyDown(object sender, KeyEventArgs e)
        {
            var box = (RichTextBox)sender;
            if (e.Control && e.KeyCode == Keys.C && box.SelectionLength > 0) { box.Copy(); e.Handled = true; }
            else if (e.Control && e.KeyCode == Keys.A) { box.SelectAll(); e.Handled = true; }
        }

        #endregion

        #region Tabs

        private IEnumerable<TabFormPage> Pages => _planTabs.Pages.Cast<TabFormPage>();
        private IEnumerable<PlanView> Views => Pages.Select(p => p.Tag).OfType<PlanView>();
        private IEnumerable<DeadlockView> DeadlockViews => Pages.Select(p => p.Tag).OfType<DeadlockView>();
        // The tabs with a diagram: plan, compare and deadlock ones
        private IEnumerable<IDiagramTab> DiagramTabs => Views.Concat<IDiagramTab>(_compares.Views).Concat(DeadlockViews);
        private PlanView Active => _planTabs.SelectedPage?.Tag as PlanView;

        // The file a plan or a deadlock tab shows; null for any other tab, and for one that came without a file
        private static string FileOf(TabFormPage page) => (page.Tag as PlanView)?.FilePath ?? (page.Tag as DeadlockView)?.FilePath;

        // The tab of a view: a plan's, a compare's or a deadlock's
        private TabFormPage PageOf(object view) => view == null ? null : Pages.FirstOrDefault(p => p.Tag == view);

        private TabFormPage PageOfFile(string path) =>
            Pages.FirstOrDefault(p => string.Equals(FileOf(p), path, StringComparison.OrdinalIgnoreCase));

        private static void SetTip(TabFormPage page, string text)
        {
            var tip = new SuperToolTip();
            tip.Items.Add(text);
            page.SuperTip = tip;
        }

        // Icon of a tab's kind, on the tab, in the tabs list and the Overview: execution stats its command's; server
        // plan the connection's until its plan comes; else Actual, Estimated, none without a plan
        private static string KindOf(PlanView view) =>
            view is ExecutionStatsView ? Icons.ExecutionStats
            : view.Plan == null ? (view is ServerPlanView ? Icons.Connect : null) : view.Plan.IsActual ? Icons.Actual : Icons.Estimated;

        // A plan tab's title, its kind's icon before it (KindOf), the file (or the title) in its tooltip
        private static void ShowTitle(TabFormPage page, PlanView view)
        {
            page.Text = view.Title;
            var kind = KindOf(view);
            page.ImageOptions.SvgImage = kind == null ? null : Icons.Get(kind);
            SetTip(page, view.FilePath ?? view.Title);
        }

        // Only a selected tab builds its diagram: of files dropped at once, the others lay out when clicked. A plan
        // tab, or view's (server plan, execution stats)
        private PlanView NewTab(bool select = true, PlanView view = null)
        {
            var page = new TabFormPage();
            view = view ?? new PlanView(_settings);
            view.ShowAll = _showAll;
            page.Tag = view;
            Adopt(page, view);
            _planTabs.Pages.Add(page);
            if (select) _planTabs.SelectedPage = page;
            RefreshOverview();
            return view;
        }

        // A new tab with the plan load brings into it. None came (a message said why): the tab closes, the one shown
        // before is shown again, and the result is null
        private async Task<PlanView> LoadIntoNewTab(Func<PlanView, Task<bool>> load, bool select = true)
        {
            var before = _planTabs.SelectedPage;
            var view = NewTab(select);
            var loaded = await load(view);
            if (IsDisposed) return null;
            if (loaded) return view;
            var page = PageOf(view); // Null: closed while it loaded
            if (page != null && page == _planTabs.SelectedPage && _planTabs.Pages.Contains(before)) _planTabs.SelectedPage = before;
            CloseTab(page);
            return null;
        }

        #endregion

        #region The list of the open tabs

        // List at the strip's right end, as Firefox's: plan, compare and deadlock tabs in the strip's order (icon,
        // title, folder in grey, a closing cross), the current one selected, a search box over it. Its button tells how
        // many there are; with none it is not there
        private IEnumerable<TabFormPage> ListedTabs => Pages.Where(p => p.Tag is PlanView || p.Tag is CompareView || p.Tag is DeadlockView);

        private void ShowTabCount()
        {
            var count = ListedTabs.Count();
            _tabsButton.Caption = count.ToString(CultureInfo.InvariantCulture);
            _tabsButton.Visibility = count > 0 ? BarItemVisibility.Always : BarItemVisibility.Never;
        }

        // When the list closed last (Environment.TickCount): a click on the button closes an open list (as a click
        // outside) and must not open it again at once; F12 does
        private int _tabsClosedAt;

        private void OnTabsHidden(object sender, FlyoutPanelEventArgs e) => _tabsClosedAt = Environment.TickCount;

        private void OnTabsButtonClick(object sender, ItemClickEventArgs e)
        {
            if (e.Link != null && e.Link.ScreenBounds.Contains(MousePosition) && unchecked(Environment.TickCount - _tabsClosedAt) < 300) return;
            ShowTabsList();
        }

        // The button or F12: the list under the button, right edges aligned, as wide as its longest row (400 px at
        // most: the folder ends in an ellipsis) and as high as its rows (two thirds of the window at most), without a
        // fade; the rows have the keyboard
        // A flyout panel, a window of the form's own: a bar's drop-down is a topmost window, tooltips fell behind it
        // and its menus took the bars' look
        private void ShowTabsList()
        {
            var link = _tabsButton.Links.Count > 0 ? _tabsButton.Links[0] : null;
            if (_tabsFlyout.IsPopupOpen || link == null || !ListedTabs.Any()) return;
            var items = ListedTabs.Select(TabsListItem.Of).ToList();
            int Px(int at96) => (int)Math.Round(at96 * DeviceDpi / 96.0);
            int Text(string text) => string.IsNullOrEmpty(text) ? 0 : TextRenderer.MeasureText(text, _tabsList.Font, Size.Empty, TextFormatFlags.NoPadding).Width;
            // Template's fixed parts: row padding (6 + 6), icon (16 + 6), folder's margin (8), cross (10 + 10); then
            // the list's border and the panel's padding. 260: the title's max-width
            var longest = items.Max(i => Math.Min(Text(i.Title), Px(260)) + Text(i.Folder)) + Px(6 + 16 + 6 + 8 + 10 + 10 + 6);
            var row = Px(24); // The template's .row
            var chrome = _tabsFlyout.Padding.Vertical + _tabsList.Top - _tabsSearch.Bottom + 2; // The padding, the gap, the list's border
            var height = Math.Max(row * 4, Math.Min(_tabsSearch.Height + chrome + row * items.Count, ClientSize.Height * 2 / 3));
            var scrolls = _tabsSearch.Height + chrome + row * items.Count > height;
            var margin = Px(8);
            var width = Math.Min(longest + _tabsFlyout.Padding.Horizontal + 2 + (scrolls ? SystemInformation.VerticalScrollBarWidth : 0), Px(400));
            _tabsFlyout.Size = new Size(Math.Min(width, ClientSize.Width - 2 * margin), height);
            var button = RectangleToClient(link.ScreenBounds);
            var x = Math.Max(margin, Math.Min(button.Right, ClientSize.Width - margin) - _tabsFlyout.Width);
            _tabsFlyout.Options.Location = new Point(x, button.Bottom);
            _tabsFlyout.ShowPopup(true);
            // Panel over the whole window: the skin's frame of the window (its padding) is not shown, the search box's
            // and list's own borders are the edge
            if (_tabsFlyout.Parent is Form window) window.Padding = Padding.Empty;
            ListTabs(true); // Once shown: the list box binds its rows when it is (and selects the first)
            _tabsList.Focus();
        }

        // fresh (the list opened): the search box is emptied; else (a tab closed from the list) what is typed stays
        private void ListTabs(bool fresh)
        {
            if (!fresh && !_tabsFlyout.IsPopupOpen) return;
            if (fresh) _tabsSearch.ClearFilter(); // The text and the filter at once (typing filters a moment later)
            var items = ListedTabs.Select(TabsListItem.Of).ToList();
            _tabsList.DataSource = items;
            _tabsList.SelectedIndex = items.FindIndex(i => i.Page == _planTabs.SelectedPage);
        }

        // The selected row's tab; none selected (the search left the row that was), the first row's
        private TabFormPage SelectedListedTab => ((_tabsList.SelectedItem ?? (_tabsList.ItemCount > 0 ? _tabsList.GetItem(0) : null)) as TabsListItem)?.Page;

        private void ShowListedTab(TabFormPage page)
        {
            _tabsFlyout.HidePopup(true);
            if (page != null && _planTabs.Pages.Contains(page)) _planTabs.SelectedPage = page;
        }

        private void CloseListedTab(TabFormPage page)
        {
            CloseTab(page);
            ListTabs(false);
        }

        // A click on a row shows its tab, on its cross closes it
        private void OnTabsListClick(object sender, ListBoxHtmlElementMouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || !(e.Item is TabsListItem item)) return;
            if (e.ElementId == "close") CloseListedTab(item.Page);
            else ShowListedTab(item.Page);
        }

        // A right press opens the row's tab menu; the list shows what is left
        private void OnTabsListMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Right || !(_tabsList.GetItem(_tabsList.IndexFromPoint(e.Location)) is TabsListItem item)) return;
            MenuManagerHelper.ShowMenu(TabMenu(item.Page, () => ListTabs(false)), _tabsList.LookAndFeel, null, _tabsList, e.Location);
        }

        // In the rows: Enter shows the row's tab, Delete closes it, Esc or F12 closes the list, Up from the first goes back to the search box
        private void OnTabsListKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter) ShowListedTab(SelectedListedTab);
            else if (e.KeyCode == Keys.Delete && SelectedListedTab != null) CloseListedTab(SelectedListedTab);
            else if (e.KeyCode == Keys.Escape || e.KeyCode == Keys.F12) _tabsFlyout.HidePopup(true);
            else if (e.KeyCode == Keys.Up && _tabsList.SelectedIndex <= 0) _tabsSearch.Focus();
            else return;
            e.Handled = true;
        }

        // Search box keeps no history of what was typed (it kept every step, "re", "res", in a drop-down)
        private void OnTabsSearchAddingHistory(object sender, DevExpress.XtraEditors.Controls.AddingMRUItemEventArgs e) => e.Cancel = true;

        // In the search box: Down goes into the rows, Enter shows the selected row's tab (the first the text leaves),
        // Esc or F12 closes the list
        private void OnTabsSearchKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Down || e.KeyCode == Keys.PageDown) _tabsList.Focus();
            else if (e.KeyCode == Keys.Enter) ShowListedTab(SelectedListedTab);
            else if (e.KeyCode == Keys.Escape || e.KeyCode == Keys.F12) _tabsFlyout.HidePopup(true);
            else return;
            e.Handled = e.SuppressKeyPress = true;
        }

        // Row of the list as its HTML template shows it (Kind names an icon of _tabsIcons); the search box finds a tab
        // by title or folder (Search, the list's DisplayMember)
        private sealed class TabsListItem
        {
            public TabFormPage Page { get; private set; }
            public string Kind { get; private set; }
            public string Title { get; private set; }
            public string Folder { get; private set; }
            public string Search => Title + " " + Folder;

            public static TabsListItem Of(TabFormPage page)
            {
                var view = page.Tag as PlanView;
                return new TabsListItem
                {
                    Page = page,
                    Kind = page.Tag is DeadlockView ? Icons.Deadlock : view == null ? Icons.Compare : KindOf(view) ?? Icons.PlanSize, // No plan (empty, loading): a blank document; none: the template draws a broken picture
                    Title = view?.IsLoading == true ? page.Text + " (loading...)" : page.Text,
                    Folder = FileOf(page) is string file ? Path.GetDirectoryName(file) : "", // A comparison: its icon says it
                };
            }
        }

        // Selected row grey as every grid's (Theme.GridSelection), drawn under the row's HTML: the template's :select
        // state followed only the mouse, not a selection made in code or by keys. The mouse selects the row it is over,
        // so it is the hover too
        private void OnTabsListDrawItem(object sender, ListBoxDrawItemEventArgs e)
        {
            if ((e.State & DrawItemState.Selected) != 0) e.Cache.FillRectangle(Theme.GridSelection.ToColor(), e.Bounds);
        }

        #endregion

        #region Tab menu

        // A tab's menu, on the strip and in the tabs list: Compare with the plan shown (on the Overview its selected row's),
        // Close (Ctrl+W), Close Other Tabs, Close Tabs to Left / Right, Close All Tabs; the Overview is never closed
        // When the selected tab goes, the one that stays is selected first, so the closed ones are not shown one by one; closed runs after them
        private DXPopupMenu TabMenu(TabFormPage page, Action closed)
        {
            var menu = new DXPopupMenu();
            var shown = _planTabs.SelectedPage;
            OverviewGrid.AddCompare(menu, shown == _overviewPage ? _overview.Grid.CurrentItem : EntryOf(shown), EntryOf(page), (a, b) =>
            {
                _tabsFlyout.HidePopup(true);
                _compares.Open(a, b);
            });
            AddTabItems(menu, page, closed);
            return menu;
        }

        // The closing items added to menu, under its Compare with: a tab's and an Overview row's
        private void AddTabItems(DXPopupMenu menu, TabFormPage page, Action closed)
        {
            var tabs = ListedTabs.ToList();
            var at = tabs.IndexOf(page); // -1: no tab (an Overview row whose tab is gone)
            var first = menu.Items.Count;
            Add("Close", tabs.Where(p => p == page), Icons.Close, Shortcut.CtrlW);
            Add("Close Other Tabs", tabs.Where(p => p != page));
            Add("Close Tabs to Left", tabs.Take(Math.Max(at, 0)));
            Add("Close Tabs to Right", tabs.Skip(at + 1));
            Add("Close All Tabs", tabs, Icons.CloseAll);
            menu.Items[first].BeginGroup = first > 0;

            void Add(string caption, IEnumerable<TabFormPage> pages, string icon = null, Shortcut key = Shortcut.None)
            {
                var closing = pages.ToList();
                menu.Items.Add(new DXMenuItem(caption, (s, a) =>
                {
                    var stays = !closing.Contains(page) ? page : closing.Count == tabs.Count ? _overviewPage : null;
                    if (stays != null && closing.Contains(_planTabs.SelectedPage) && _planTabs.Pages.Contains(stays)) _planTabs.SelectedPage = stays;
                    _closingTabs = true;
                    try { foreach (var p in closing) CloseTab(p); }
                    finally { _closingTabs = false; }
                    RefreshOverview();
                    closed?.Invoke();
                }) { Enabled = closing.Count > 0, Shortcut = key, ImageOptions = { SvgImage = icon == null ? null : Icons.Get(icon) } });
            }
        }

        #endregion

        #region Closing, switching and dragging tabs

        // The Overview is never closed; the last plan tab gone, it is shown
        private void CloseTab(TabFormPage page)
        {
            if (page == null || page == _overviewPage || !_planTabs.Pages.Contains(page)) return;
            _planTabs.ClosePage(page); // A neighbour is selected; PageClosed disposes the tab
        }

        private void OnTabPageClosed(object sender, PageClosedEventArgs e)
        {
            var page = e.Page;
            var view = page.Tag as PlanView;
            page.Tag = null;
            view?.Dispose(); // The panels let go of it already: the page left the strip first (OnTabPagesChanged, Release)
            // A compare or deadlock tab's plan may be the diagram menu's or the zoom presets': nothing of it is kept (both are set again before use)
            _menuDiagram = null;
            _zoomTarget = null;
            if (page.ContentContainer != _sharedContent) page.ContentContainer?.Dispose();
            page.Dispose();
            RefreshStatus();
            RefreshOverview();
            PlanView.CollectSoon(); // The tab's plan is garbage the GC would keep for long without pressure
        }

        private void OnPlanTabChanged(object sender, TabFormSelectedPageChangedEventArgs e) => OnTabChanged();

        private void OnPlanTabChanging(object sender, TabFormSelectedPageChangingEventArgs e)
        {
            Freeze();
            ThawWhenShown(Task.Delay(ThawAfterMs)); // A switch that does not happen after all must not leave the curtain up
        }

        private void OnTabChanged()
        {
            Freeze(); // Usually frozen already by SelectedPageChanging
            var shown = Task.CompletedTask;
            try
            {
                RefreshStatus();
                var view = Active;
                EnableCostModes(view);
                ShowFloatingPanels(view != null);
                ShowActiveDocument(view);
                _overviewContainer.Visible = view == null;
                _compares.Show(_planTabs.SelectedPage);
                ArrangeCentre();
                ShowLayoutOf(view);
                _panels.Bind(view);
                _heaviestHeader.Steps = view?.Heaviest;
                if (view != null) shown = view.EnsureDiagramAsync();
                else RefreshOverview();
            }
            finally { ThawWhenShown(shown); }
        }

        // The Overview cannot be dragged; a compare or deadlock tab moves along the strip but not out of the window (it
        // lives in the Overview's place). Set while the pointer moves: set by the press itself, it re-laid the strip out under it and the press was lost
        private void OnPlanTabsMouseMove(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.None) AllowMoveOf(e.Location);
        }

        private void OnPlanTabsMouseDown(object sender, MouseEventArgs e) => AllowMoveOf(e.Location);

        private void AllowMoveOf(Point location)
        {
            var page = _planTabs.ViewInfo.CalcHitInfo(location).Page;
            if (page == null) return;
            bool movable = ListedTabs.Contains(page), outward = page.Tag is PlanView;
            if (_planTabs.AllowMoveTabs == movable && _planTabs.AllowMoveTabsToOuterForm == outward) return; // Every mouse move: no re-layout when nothing changes
            _planTabs.AllowMoveTabs = movable;
            _planTabs.AllowMoveTabsToOuterForm = outward;
        }

        // A right click on a tab opens its menu (the Overview has none). A middle click closes it: DevExpress does it before this event, when the next tab is already under the mouse
        private void OnPlanTabsMouseUp(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right && _planTabs.ViewInfo.CalcHitInfo(e.Location).Page is TabFormPage page && page != _overviewPage)
                MenuManagerHelper.ShowMenu(TabMenu(page, null), LookAndFeel, null, _planTabs, e.Location);
        }

        #endregion

        #region What the plan tabs tell

        private void OnViewStateChanged(PlanView view)
        {
            var page = PageOf(view);
            if (page != null) ShowTitle(page, view);
            if (view == Active) { RefreshStatus(); EnableCostModes(view); }
            RefreshOverview();
        }

        private void OnViewZoomChanged(PlanView view)
        {
            if (view == Active) _status.ShowZoom();
        }

        private void OnViewFramePainted(PlanView view) => _status.FramePainted(view);

        private void OnViewSaved(string path)
        {
            _recent.Add(path);
            _settings.Save();
        }

        private void OnViewAnonymized(string xml) => _ = LoadIntoNewTab(v => v.LoadPlanAsync(xml, NextPlanTitle("AnonymizedPlan"), null));

        // A server or execution stats tab's plan kept in a plan tab of its own, "Plan N (server / database)", brought
        // to the front; the indexes already read go with it (no connection: Refresh off until one is chosen)
        private void OnPlanKept(PlanView view, byte[] packed, long length) => _ = LoadIntoNewTab(v =>
        {
            v.IndexesRead = view.IndexesRead;
            return v.LoadPackedAsync(packed, length, NextPlanTitle() + " (" + view.Origin + ")");
        });

        #endregion

        #region The Overview

        // Tabs while the Overview is shown (a switch to it refreshes it). Hidden it lists none (emptied once): a tab's
        // change costs nothing there and no row holds a closed tab's plan
        private void RefreshOverview()
        {
            if (_closingTabs) return; // Once after them (AddTabItems)
            var shown = _planTabs.SelectedPage == _overviewPage;
            if (!shown && !_overviewListed) return;
            _overviewListed = shown;
            _overview.ShowPlans(shown ? ListedTabs.Select(EntryOf).ToList() : new List<OverviewEntry>(), shown ? Pages.Select(FileOf) : null);
        }

        // A plan tab's row with its plan's figures; a compare or a deadlock tab's with its title alone
        private static OverviewEntry EntryOf(TabFormPage page) => page.Tag is PlanView v ? EntryOf(v)
            : new OverviewEntry { Title = page.Text, FilePath = FileOf(page), Icon = page.Tag is DeadlockView ? Icons.Deadlock : Icons.Compare, Tag = page.Tag };

        // Tab's icon where it is not the plan's kind (KindOf): execution stats, a server tab before its plan
        private static OverviewEntry EntryOf(PlanView v) => new OverviewEntry
        {
            Title = v.Title, FilePath = v.FilePath, IsLoading = v.IsLoading, Plan = v.Plan, Tag = v,
            Icon = v is ExecutionStatsView || v.Plan == null ? KindOf(v) : null,
        };

        #endregion

        #region Tab switch behind a curtain

        // A switch takes the window apart and puts it together, and WM_SETREDRAW does not stop DevExpress children
        // painting: a picture of the window covers it (SwitchCurtain) until the new tab is painted

        private bool _frozen => _curtain != null && !_curtain.IsDisposed && _curtain.Visible; // The tests read it

        private void Freeze()
        {
            _freezeGeneration++;
            if (_frozen || !_shown || !IsHandleCreated || !Visible || WindowState == FormWindowState.Minimized) return;
            if (ClientSize.Width <= 0 || ClientSize.Height <= 0) return;
            if (_curtain == null || _curtain.IsDisposed) _curtain = new SwitchCurtain();
            _curtain.Cover(this, ClientRectangle);
        }

        // Lifts the curtain when shown completes or after ThawAfterMs, whichever comes first. A tab a plan is loading into
        // waits for its first diagram too: painting the empty tab first held the UI thread ~130 ms before the plan could follow
        private async void ThawWhenShown(Task shown)
        {
            var generation = _freezeGeneration;
            var deadline = Task.Delay(ThawAfterMs);
            try { await Task.WhenAny(shown, deadline); }
            catch (Exception) { /* the diagram reports its own failures */ }
            await Task.Yield(); // The layout passes queued by the switch run first
            var loading = Active;
            if (loading?.IsLoading == true) await Task.WhenAny(loading.Opened, deadline);
            if (generation != _freezeGeneration || !_frozen) return;
            if (!IsDisposed && IsHandleCreated) Update();
            _curtain.Lift();
        }

        #endregion

        #region Status bar and zoom

        // The status bar's labels for the tab shown (MainStatusBar)
        private void RefreshStatus() =>
            _status.Show(Active, CompareTabs.ViewOf(_planTabs.SelectedPage), _planTabs.SelectedPage == _overviewPage, (_planTabs.SelectedPage?.Tag as DeadlockView)?.PlanSide);

        private void OnZoomMenuBeforePopup(object sender, CancelEventArgs e)
        {
            _zoomTarget = _status.Zoomed;
            CheckZoomPresets();
        }

        // Zoom presets (the menu under the percentage and the diagram menu's Zoom, the same items), checked by the zoom of what they set
        private void CheckZoomPresets()
        {
            var current = (int)Math.Round((_zoomTarget?.ZoomFactor ?? 1) * 100);
            foreach (BarItemLink link in _zoomMenu.ItemLinks)
                ((BarCheckItem)link.Item).Checked = (int)link.Item.Tag == current;
        }

        private void OnZoomPresetClick(object sender, ItemClickEventArgs e) => _zoomTarget?.SetZoom((int)e.Item.Tag / 100.0);

        #endregion

        #region Opening files

        private void OpenFileDialog()
        {
            using (var dlg = new OpenFileDialog
            {
                Filter = @"Plans and deadlocks (*.sqlplan;*.xml;*.xdl)|*.sqlplan;*.xml;*.xdl|Execution plans (*.sqlplan;*.xml)|*.sqlplan;*.xml|Deadlock graphs (*.xdl)|*.xdl|All files (*.*)|*.*",
                Title = @"Open",
                Multiselect = true
            })
                if (dlg.ShowDialog(this) == DialogResult.OK) OpenFiles(dlg.FileNames);
        }

        // One tab per file, the first shown: the tab that has the file already, else a new one. Recent files are written
        // once all are loaded: a write after each held the window up
        private async void OpenFiles(IEnumerable<string> paths)
        {
            var first = true;
            var loads = new List<Task>();
            foreach (var path in paths)
            {
                var open = PageOfFile(path);
                if (open == null) loads.Add(OpenAnyAsync(path, first));
                else if (first) _planTabs.SelectedPage = open;
                first = false;
            }
            await Task.WhenAll(loads);
            _settings.Save();
        }

        // The tab the file is loaded into; null when it did not open
        private async Task<PlanView> OpenFileAsync(string path, bool select)
        {
            var view = await LoadIntoNewTab(v => v.LoadFileAsync(path), select);
            if (view == null) return null;
            _recent.Add(path);
            Program.Trace("plan opened  " + path); // LiveTests read it
            return view;
        }

        // A plan or a deadlock file, each in its kind of tab
        private async Task OpenAnyAsync(string path, bool select)
        {
            var deadlock = await DeadlockView.OpensAsDeadlockAsync(path);
            if (IsDisposed) return;
            if (deadlock) await OpenDeadlockAsync(path, select);
            else await OpenFileAsync(path, select);
        }

        // A deadlock file in a tab of its own
        private async Task OpenDeadlockAsync(string path, bool select)
        {
            if (await ShowDeadlocksAsync(() => new StreamReader(path), Path.GetFileName(path), path, select)) _recent.Add(path, deadlock: true);
        }

        // A tab for each deadlock of a document (a list of them has several); false when it is none
        private async Task<bool> ShowDeadlocksAsync(Func<TextReader> open, string title, string path, bool select)
        {
            IReadOnlyList<DeadlockGraph> deadlocks;
            try
            {
                deadlocks = await Task.Run(() => { using (var text = open()) using (var xml = ShowplanXml.CreateReader(text)) return DeadlockGraph.Parse(xml); });
            }
            catch (Exception ex) when (ex is FormatException || ex is IOException || ex is UnauthorizedAccessException)
            {
                if (!IsDisposed) XtraMessageBox.Show(this, ex.Message, "Cannot open " + title, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
            if (IsDisposed) return false;
            TabFormPage first = null;
            for (var i = 0; i < deadlocks.Count; i++)
            {
                var view = new DeadlockView(_settings) { Deadlock = deadlocks[i], FilePath = path };
                view.DiagramMenuRequested += OnViewDiagramMenuRequested;
                view.ZoomChanged += () => { if (_planTabs.SelectedPage?.Tag == view) _status.ShowZoom(); };
                var page = _compares.Add(view, title + (deadlocks.Count > 1 ? " (" + (i + 1).ToString(CultureInfo.InvariantCulture) + ")" : ""), Icons.Deadlock);
                SetTip(page, path ?? title);
                first = first ?? page;
            }
            if (select) _planTabs.SelectedPage = first;
            else RefreshOverview();
            return true;
        }

        #endregion

        #region Recent files

        // A recent file: its tab when open already
        private async void OpenRecent(string path)
        {
            if (await RecentThere(path)) OpenFiles(new[] { path });
        }

        // Whether a recent file can be shown: open in a tab, or there. Asked on a worker: a share that does not answer
        // would hold the window for seconds. One that is gone is taken out of the list, with a word why
        private async Task<bool> RecentThere(string path)
        {
            if (PageOfFile(path) != null) return true;
            UseWaitCursor = true;
            bool exists;
            try { exists = await Task.Run(() => File.Exists(path)); }
            finally { UseWaitCursor = false; }
            if (IsDisposed) return false;
            if (exists) return true;
            _recent.Remove(path);
            XtraMessageBox.Show(this, path + "\n\nThe file no longer exists. It was removed from the recent files.", "Recent files",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return false;
        }

        // Two recent files compared (their menu's Compare with): each in its tab, opened but not shown where it is not
        // open yet, then a against b in a compare tab
        private async void CompareRecent(string a, string b)
        {
            if (!await RecentThere(a) || !await RecentThere(b)) return;
            var views = await Task.WhenAll(LoadedView(a), LoadedView(b));
            _settings.Save(); // The recent files
            if (IsDisposed || views.Any(v => v?.Plan == null)) return; // A file that did not open said why
            var entries = views.Select(EntryOf).ToArray();
            _compares.Open(entries[0], entries[1]);
        }

        // Tab of a file with its plan loaded: the open one (once its load is done, failed or not), else a new one, not
        // shown; null when closed while it loads
        private Task<PlanView> LoadedView(string path)
        {
            if (!(PageOfFile(path)?.Tag is PlanView view)) return OpenFileAsync(path, false);
            if (!view.IsLoading) return Task.FromResult(view);
            var loaded = new TaskCompletionSource<PlanView>();
            Action<PlanView> done = null;
            EventHandler closed = null;
            void Finish(PlanView result)
            {
                view.StateChanged -= done;
                view.Disposed -= closed;
                loaded.TrySetResult(result);
            }
            done = v => { if (!v.IsLoading) Finish(v); };
            closed = (s, e) => Finish(null);
            view.StateChanged += done;
            view.Disposed += closed;
            return loaded.Task;
        }

        #endregion

        #region Pasted and dropped text

        // How many plans without a file were numbered since the start, in every window
        private static int _numberedPlans;

        // Title of a plan without a file: "Plan 1" (dropped, kept from a server's tab), "ClipboardPlan 3",
        // "ClipboardDeadlock 4", "AnonymizedPlan 5" (name)
        private static string NextPlanTitle(string name = "Plan") => name + " " + (++_numberedPlans).ToString(CultureInfo.InvariantCulture);

        private void PasteFromClipboard()
        {
            string text = null;
            try { if (Clipboard.ContainsText()) text = Clipboard.GetText(); }
            catch (ExternalException) { }
            LoadPlanText(text, "The clipboard", "ClipboardPlan");
        }

        // A pasted or dropped text in a tab of its own when it starts as a plan or a deadlock; any other makes no tab,
        // a message says why (what: where it came from; name: the tab's, NextPlanTitle)
        private void LoadPlanText(string text, string what, string name)
        {
            if (PlanParser.LooksLikePlan(text))
                _ = LoadIntoNewTab(v => v.LoadPlanAsync(text, NextPlanTitle(name), null));
            else if (DeadlockGraph.LooksLikeDeadlock(text))
                _ = ShowDeadlocksAsync(() => new StringReader(text), NextPlanTitle(name.Replace("Plan", "Deadlock")), null, true);
            else
                XtraMessageBox.Show(this, what + " holds neither an execution plan nor a deadlock: showplan XML starts with <ShowPlanXML>, a deadlock graph with <deadlock>.", Title, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        #endregion

        #region Server connections

        // Get plan from server: a connection opened in the dialog (with the command's icon), a server plan tab named by
        // it, its query to be typed in the Query panel (ServerPlanView)
        private void GetPlanFromServer()
        {
            ConnectForm.Open(this, _settings, Icons.Connect, dlg =>
            {
                NewTab(view: new ServerPlanView(_settings, dlg.ConnectionString, dlg.Server, dlg.Database, dlg.CommandTimeout));
                PlanPanels.Activate(_queryPanel); // A new tab: its query in front, whatever the layout last had there
                _query.Editor?.Focus();
            });
        }

        // The Query panel's Connection: the connection dialog again, the tab's connection and name the one chosen
        private void ChangeConnection(ServerPlanView view)
        {
            ConnectForm.Open(this, _settings, Icons.Connect, dlg =>
            {
                if (view.IsDisposed) return;
                view.Connect(dlg.ConnectionString, dlg.Server, dlg.Database, dlg.CommandTimeout);
                OnViewStateChanged(view);
                _query.Editor?.Focus();
            });
        }

        // Statements panel's Connect on a plan tab: the dialog, then the server the plan's objects are read from
        private void ConnectPlan(PlanView view)
        {
            ConnectForm.Open(this, _settings, Icons.Connect, dlg =>
            {
                if (!view.IsDisposed) view.UseConnection(dlg.ConnectionString, dlg.Server, dlg.Database, dlg.CommandTimeout);
            });
        }

        // An execution stats tab's Connection: the dialog again, the tab named after the one chosen, its list read with
        // it (the old server's gone at once: ExecutionStatsView.Connect)
        private void ChangeStatsConnection(ExecutionStatsView view)
        {
            ConnectForm.Open(this, _settings, Icons.ExecutionStats, dlg =>
            {
                if (view.IsDisposed) return;
                view.Connect(dlg.ConnectionString, dlg.Server, dlg.Database, dlg.CommandTimeout);
                OnViewStateChanged(view);
                view.RefreshStats();
            });
        }

        // Get execution stats: a connection opened in the dialog (with the command's icon), an execution stats tab
        // named by it, its list read and in front (ExecutionStatsView)
        private void GetExecutionStats()
        {
            ConnectForm.Open(this, _settings, Icons.ExecutionStats, dlg =>
            {
                var view = (ExecutionStatsView)NewTab(view: new ExecutionStatsView(_settings, dlg.ConnectionString, dlg.Server, dlg.Database, dlg.CommandTimeout));
                PlanPanels.Activate(_executionStatsPanel); // A new tab: its list in front, whatever the layout last had there
                view.RefreshStats();
            });
        }

        #endregion
    }
}
