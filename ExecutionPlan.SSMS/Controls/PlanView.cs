using ExecutionPlan.Core;
using ExecutionPlan.Core.Diagram;
using ExecutionPlan.Render;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ExecutionPlan.SSMS
{
    public partial class PlanView : UserControl
    {
        #region Fields and events

        private DiagramView _diagram;

        private PlanStatement _selected;
        private bool _selectionFromDiagram;
        private bool _showAll;
        private bool _showGrid = true;
        private object _diagramContent;
        private bool _keepScroll; // The diagram drawn next is this one with the plans that came since
        private bool _rendering;
        private bool _renderAgain;

        public PlanDocument Plan { get; private set; }
        private bool HasPlan => Plan != null;
        private string _title;

        // What the diagrams show was changed in this one's menu or by its keys
        public event Action<PlanView> ModesChanged;
        // The diagram's zoom, however it was changed
        public event Action ZoomChanged;
        // The program to open the plan in: its host has the plan's text
        public event Action<string> OpenInViewer;

        #endregion

        #region Setup and options

        public PlanView()
        {
            InitializeComponent();
            _stmtGrid.StatementSelected += SelectStatement;
            // Not the designer's: it would keep copies of the icons
            foreach (var (item, icon) in new[]
            {
                (_diagramAllStatementsMenu, "AllStatements"), (_diagramPercentDurationMenu, "Duration"),
                (_diagramPercentCpuMenu, "Cpu"), (_diagramPercentIoMenu, "Reads"), (_diagramPercentCostMenu, "Cost"),
                (_diagramArrowActualRowsMenu, "ArrowActualRows"), (_diagramArrowEstimatedRowsMenu, "ArrowEstimatedRows"),
                (_diagramCumulativeCostsMenu, "CumulativeCosts"), (_zoomMenu, "Zoom"), (_zoomActualSizeMenu, "ActualSize"),
                (_heaviestDurationMenu, "HeaviestDuration"), (_heaviestCpuMenu, "HeaviestCpu"),
                (_heaviestReadsMenu, "HeaviestReads"), (_heaviestCostMenu, "HeaviestCost"),
                (_compactPlanMenu, "CompactPlan"), (_collapseAllMenu, "CollapseJoins"), (_expandAllMenu, "ExpandAll"),
                (_openInBrowserMenu, "OpenInBrowser")
            })
                item.Image = SvgIcon.Picture(icon, 16);
        }

        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool ShowAll
        {
            get => _showAll;
            set
            {
                if (_showAll == value) return;
                _showAll = value;
                _keepScroll = false;
                _heavyOp = null;
                _ = RenderCurrentAsync();
            }
        }

        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool ShowGrid
        {
            get => _showGrid;
            set
            {
                _showGrid = value;
                if (HasPlan) FitStatements();
            }
        }

        private string _costMode = DiagramCostMode.Cost;

        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public string CostMode
        {
            get => _costMode;
            set
            {
                var mode = DiagramCostMode.Normalize(value);
                if (mode == _costMode) return;
                _costMode = mode;
                if (_diagram != null) _diagram.CostMode = mode;
            }
        }

        private string _arrowMode = DiagramArrowMode.ActualRows;

        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public string ArrowMode
        {
            get => _arrowMode;
            set
            {
                var mode = DiagramArrowMode.Normalize(value);
                if (mode == _arrowMode) return;
                _arrowMode = mode;
                if (_diagram != null) _diagram.ArrowMode = mode;
            }
        }

        private bool _cumulativeCosts;

        // The percentages with the inputs' (Show Cumulative Costs)
        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool CumulativeCosts
        {
            get => _cumulativeCosts;
            set
            {
                _cumulativeCosts = value;
                if (_diagram != null) _diagram.CumulativeCosts = value;
            }
        }

        private int _gridHeight, _gridGiven; // The statements' as wanted, and as given last
        private double _gridShare; // The part of the view they may take
        private int _splitHeight;

        // The statements as high as their rows, a third of the view at most (a low window, the plan tab of SSMS)
        public void FitStatements()
        {
            _gridHeight = _stmtGrid.ColumnHeadersHeight + _stmtGrid.RowCount * _stmtGrid.RowTemplate.Height + SystemInformation.HorizontalScrollBarHeight;
            _gridShare = 1 / 3.0;
            PlaceSplitter();
        }

        // No grid for a lone statement, nor in a view too low for it and the diagram
        private void PlaceSplitter()
        {
            _splitHeight = _split.Height;
            var most = _split.Height - _split.SplitterWidth - _split.Panel2MinSize;
            _split.Panel1Collapsed = !_showGrid || Plan.Statements.Count <= 1 || most < _split.Panel1MinSize;
            if (_split.Panel1Collapsed) return;
            _split.SplitterDistance = Math.Max(_split.Panel1MinSize, Math.Min(most, Math.Min(_gridHeight, (int)Math.Round(_split.Height * _gridShare))));
            _gridGiven = _split.SplitterDistance;
        }

        // A lower view takes from the statements too, not from the diagram alone, a higher one gives it back. The splitter moved
        // by the user: that height and that part of the view
        private void OnSplitSizeChanged(object sender, EventArgs e)
        {
            if (!HasPlan) return;
            if (!_split.Panel1Collapsed && _split.SplitterDistance != _gridGiven)
            {
                _gridHeight = _split.SplitterDistance;
                _gridShare = Math.Max(1 / 3.0, (double)_gridHeight / _splitHeight);
            }
            PlaceSplitter();
        }

        public double ZoomFactor => _diagram?.ZoomFactor ?? 1;

        public void SetZoom(double factor)
        {
            if (_diagram == null) return;
            _diagram.ZoomFactor = factor;
            ZoomChanged?.Invoke();
        }

        public void FocusDiagram() => _diagram?.Focus();

        #endregion

        #region Heaviest operators

        public const int MaxHeavySteps = 15;

        private ShareKind _heavyKind;
        private int _heavyAt = -1;
        private PlanOperator _heavyOp;
        private object _heavyListsOf;
        private readonly Dictionary<ShareKind, List<PlanOperator>> _heavyLists = new Dictionary<ShareKind, List<PlanOperator>>();

        private List<PlanOperator> HeaviestShown(ShareKind kind)
        {
            if (Plan == null || _selected == null) return new List<PlanOperator>();
            var shown = _showAll ? (object)Plan : _selected;
            if (!ReferenceEquals(shown, _heavyListsOf))
            {
                _heavyLists.Clear();
                _heavyListsOf = shown;
            }
            if (!_heavyLists.TryGetValue(kind, out var list))
                _heavyLists[kind] = list = DiagramLayout.Heaviest(_showAll ? Plan.Statements : (IEnumerable<PlanStatement>)new[] { _selected }, kind).Take(MaxHeavySteps).ToList();
            return list;
        }

        private int HeavyPosition(ShareKind kind) => _heavyOp != null && _heavyKind == kind ? _heavyAt : -1;

        private bool IsActual => Plan?.IsActual == true;

        private bool HeaviestVisible(ShareKind kind) => kind == ShareKind.Cost || IsActual;

        // A step past the last forgets the steps, the one after starts over
        private void GoToHeaviest(ShareKind kind)
        {
            var list = HeaviestShown(kind);
            if (_diagram == null || !HeaviestVisible(kind) || list.Count == 0) return;
            var step = HeavyPosition(kind) + 1;
            if (step == list.Count) { _heavyOp = null; return; }
            var op = list[step];
            NavigateToOperator(op.Statement, op.NodeId);
            _heavyKind = kind;
            _heavyAt = step;
            _heavyOp = op;
            _diagram.Highlight(op.Statement.Index, op.NodeId, scroll: true, flash: kind);
        }

        #endregion

        #region The diagram's menu

        private void OnDiagramMenuOpening(object sender, CancelEventArgs e)
        {
            _diagramStatementsGridMenu.Checked = _showGrid;
            _diagramStatementsGridMenu.Enabled = Plan?.Statements.Count > 1;
            _diagramAllStatementsMenu.Checked = _showAll;
            foreach (var item in new[] { _diagramPercentDurationMenu, _diagramPercentCpuMenu, _diagramPercentIoMenu, _diagramPercentCostMenu })
                item.Checked = (string)item.Tag == _costMode;
            foreach (var item in new[] { _diagramArrowActualRowsMenu, _diagramArrowEstimatedRowsMenu })
                item.Checked = (string)item.Tag == _arrowMode;
            _diagramPercentDurationMenu.Visible = _diagramPercentCpuMenu.Visible = _diagramPercentIoMenu.Visible = IsActual;
            _diagramArrowSeparator.Visible = _diagramArrowActualRowsMenu.Visible = _diagramArrowEstimatedRowsMenu.Visible = IsActual;
            _diagramCumulativeCostsMenu.Checked = _cumulativeCosts;

            CheckZoomPreset();

            foreach (var item in new[] { _heaviestDurationMenu, _heaviestCpuMenu, _heaviestReadsMenu, _heaviestCostMenu })
            {
                var kind = (ShareKind)item.Tag;
                item.Visible = HeaviestVisible(kind);
                item.Enabled = HeaviestShown(kind).Count > 0;
            }
            _compactPlanMenu.Enabled = _collapseAllMenu.Enabled = _expandAllMenu.Enabled = _openInBrowserMenu.Enabled = _openInViewerMenu.Enabled = HasPlan;
            _openInViewerMenu.Available = ViewerProgram.FindPath() != null;
        }

        private void CheckZoomPreset()
        {
            var zoom = (int)Math.Round(ZoomFactor * 100);
            foreach (ToolStripMenuItem item in _zoomMenu.DropDownItems) item.Checked = (int)item.Tag == zoom;
        }

        // The menu's zoom presets alone, above the point and to its left (the status bar)
        public void ShowZoomMenu(Point screen)
        {
            CheckZoomPreset();
            _zoomMenu.DropDown.OwnerItem = null; // Else shown beside its menu's item, which takes it back when it opens
            _zoomMenu.DropDown.Show(screen, ToolStripDropDownDirection.AboveLeft);
        }

        // The keys of the menu's items
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            switch (keyData)
            {
                case Keys.Control | Keys.A: ToggleShowAll(); return true;
                case Keys.Alt | Keys.D1: GoToHeaviest(ShareKind.Duration); return true;
                case Keys.Alt | Keys.D2: GoToHeaviest(ShareKind.Cpu); return true;
                case Keys.Alt | Keys.D3: GoToHeaviest(ShareKind.Reads); return true;
                case Keys.Alt | Keys.D4: GoToHeaviest(ShareKind.Cost); return true;
                case Keys.Control | Keys.D1: _diagram?.CompactPlan(); return true;
                case Keys.Control | Keys.D2: _diagram?.ExpandAll(); return true;
                case Keys.Control | Keys.D3: _diagram?.CollapseAllJoins(); return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void ToggleShowAll()
        {
            ShowAll = !_showAll;
            ModesChanged?.Invoke(this);
        }

        private void OnStatementsGridClick(object sender, EventArgs e)
        {
            ShowGrid = !_showGrid;
            ModesChanged?.Invoke(this);
        }

        private void OnAllStatementsClick(object sender, EventArgs e) => ToggleShowAll();

        private void OnPercentClick(object sender, EventArgs e)
        {
            CostMode = (string)((ToolStripItem)sender).Tag;
            ModesChanged?.Invoke(this);
        }

        private void OnArrowClick(object sender, EventArgs e)
        {
            ArrowMode = (string)((ToolStripItem)sender).Tag;
            ModesChanged?.Invoke(this);
        }

        private void OnCumulativeCostsClick(object sender, EventArgs e)
        {
            CumulativeCosts = !_cumulativeCosts;
            ModesChanged?.Invoke(this);
        }

        private void OnOpenInViewerClick(object sender, EventArgs e)
        {
            if (ViewerProgram.FindPath() is string program) OpenInViewer?.Invoke(program);
        }

        private void OnZoomPresetClick(object sender, EventArgs e) => SetZoom((int)((ToolStripItem)sender).Tag / 100.0);
        private void OnCompactPlanClick(object sender, EventArgs e) => _diagram.CompactPlan();
        private void OnCollapseAllClick(object sender, EventArgs e) => _diagram.CollapseAllJoins();
        private void OnExpandAllClick(object sender, EventArgs e) => _diagram.ExpandAll();
        private void OnHeaviestClick(object sender, EventArgs e) => GoToHeaviest((ShareKind)((ToolStripItem)sender).Tag);

        #endregion

        #region Rendering

        public async Task EnsureDiagramAsync()
        {
            if (_diagram == null)
            {
                _diagram = new DiagramView { Dock = DockStyle.Fill, CostMode = _costMode, ArrowMode = _arrowMode, CumulativeCosts = _cumulativeCosts };
                _diagram.NodeClicked += (statementIndex, nodeId) =>
                {
                    var st = StatementByKey(statementIndex);
                    if (st != null) NavigateToOperator(st, nodeId);
                };
                _diagram.ZoomChanged += () => ZoomChanged?.Invoke();
                _diagram.MenuRequested += screen => _diagramMenu.Show(screen);
                _split.Panel2.Controls.Add(_diagram);
                _diagramContent = null;
            }
            if (_diagramContent == null && HasPlan) await RenderCurrentAsync();
        }

        private void SelectStatement(PlanStatement st)
        {
            if (st == null || ReferenceEquals(_selected, st)) return;
            _selected = st;
            if (_heavyOp != null && !ReferenceEquals(_heavyOp.Statement, st)) _heavyOp = null;
            _ = RenderCurrentAsync();
        }

        private PlanStatement StatementByKey(int key) => Plan != null && key >= 0 && key < Plan.Statements.Count ? Plan.Statements[key] : null;

        private object WantedContent => _showAll ? "all" : (object)_selected;

        private async Task RenderCurrentAsync()
        {
            if (_rendering) { _renderAgain = true; return; }
            _rendering = true;
            try
            {
                do
                {
                    _renderAgain = false;
                    await RenderOnceAsync();
                }
                while (_renderAgain && !IsDisposed);
            }
            finally { _rendering = false; }
        }

        private async Task RenderOnceAsync()
        {
            var st = _selected;
            var plan = Plan;
            if (plan == null || st == null || _diagram == null) return;
            var showAll = _showAll;
            var wanted = WantedContent;
            if (Equals(_diagramContent, wanted))
            {
                if (showAll && !_selectionFromDiagram) _diagram.ScrollToStatement(st.Index);
                return;
            }
            var arrowMode = _arrowMode;
            var content = await Task.Run(() =>
            {
                using (var measurer = new DiagramTextMeasurer()) return DiagramContent.Build(showAll ? plan.Statements : (IEnumerable<PlanStatement>)new[] { st }, measurer, arrowMode);
            });
            if (IsDisposed || !ReferenceEquals(plan, Plan) || !Equals(wanted, WantedContent)) return;
            var at = _diagram.AutoScrollPosition;
            _diagram.Content = content;
            _diagramContent = wanted;
            if (_keepScroll) _diagram.AutoScrollPosition = new Point(-at.X, -at.Y);
            else if (showAll) _diagram.ScrollToStatement(_selected.Index);
            _keepScroll = false;
        }

        private void NavigateToOperator(PlanStatement st, int nodeId)
        {
            if (Plan == null) return;
            if (_heavyOp != null && !(ReferenceEquals(_heavyOp.Statement, st) && _heavyOp.NodeId == nodeId)) _heavyOp = null;

            _selectionFromDiagram = true;
            try
            {
                if (!ReferenceEquals(st, _selected))
                {
                    _stmtGrid.SelectStatement(st);
                    SelectStatement(st);
                }
            }
            finally { _selectionFromDiagram = false; }
        }

        #endregion

        #region Loading

        // A file's bytes
        public Task LoadContentAsync(byte[] content, string title) =>
            LoadAsync(() => { using (var reader = new StreamReader(new MemoryStream(content), true)) return PlanParser.Parse(reader); }, title);

        // more: the plans shown and those that came since, what is looked at stays
        public Task LoadPlanAsync(string xml, string title, bool more) => LoadAsync(() => PlanParser.Parse(xml), title, more);

        private async Task LoadAsync(Func<PlanDocument> parse, string title, bool more = false)
        {
            UseWaitCursor = true;
            PlanDocument plan;
            try { plan = await Task.Run(parse); }
            finally { if (!IsDisposed) UseWaitCursor = false; }
            if (IsDisposed) return;

            var kept = more && _selected != null ? plan.Statements.ElementAtOrDefault(_selected.Index) : null;
            var drawn = kept != null && ReferenceEquals(_diagramContent, _selected); // Its diagram is the same: not drawn anew, stays scrolled
            _keepScroll = kept != null && _showAll && (_keepScroll || Equals(_diagramContent, WantedContent));
            Plan = plan;
            _selected = null;
            _heavyOp = null;
            _diagramContent = drawn ? kept : null;
            _title = title;

            _stmtGrid.Load(plan);
            if (kept != null) _stmtGrid.SelectStatement(kept);
            SelectStatement(kept ?? plan.Statements.FirstOrDefault());
        }

        #endregion

        #region Browser

        // The time in the name: the query plans are all of one title
        private async void OnOpenInBrowserClick(object sender, EventArgs e)
        {
            var plan = Plan;
            if (plan == null) return;
            var page = new WebDiagram { Title = _title, CostMode = _costMode, ArrowMode = _arrowMode, ShowCumulativeCosts = _cumulativeCosts };
            var name = string.Concat(_title.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
            var file = Path.Combine(Path.GetTempPath(), "ExecutionPlanViewer", name + " " + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss", CultureInfo.InvariantCulture) + ".html");
            UseWaitCursor = true;
            try
            {
                await Task.Run(() =>
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(file));
                    using (var output = new StreamWriter(file, false, new UTF8Encoding(false))) page.Write(output, plan.Statements);
                });
                System.Diagnostics.Process.Start(file);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is Win32Exception)
            {
                if (!IsDisposed) MessageBox.Show(this, ex.Message, @"Open in Browser", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally { if (!IsDisposed) UseWaitCursor = false; }
        }

        #endregion
    }
}
