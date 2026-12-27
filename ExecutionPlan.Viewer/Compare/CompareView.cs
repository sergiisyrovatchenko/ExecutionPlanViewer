using DevExpress.XtraBars;
using DevExpress.XtraBars.Docking;
using DevExpress.XtraBars.Docking2010;
using ExecutionPlan.Core;
using ExecutionPlan.Core.Compare;
using ExecutionPlan.Core.Diagram;
using ExecutionPlan.Render;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ExecutionPlan.Viewer
{
    // A compare tab: two plans of a batch, A (selected in the Overview) and B, statement by statement (PlanComparison),
    // opened on the pair that changed most. Dock panels laid out as the user leaves them (settings "compare.layout",
    // shared by all compare tabs), none auto-hidden or maximized
    // Map: totals of the plans on top (PlanTotalsView), then the statements with a curve from each of A to its
    // counterpart in B (StatementAlignmentView). Its header swaps A and B; a statement dragged onto one of the other plan
    // pairs them by hand (with Ctrl it joins that pair: a split, a merge), its menu unlinks or restores the guessed pairs
    // Text: the pair side by side (TextDiffView), its icons leave white space, line breaks or case out (settings
    // "compare.textIgnore"). Tabs beside it: Warnings (WarningDiffGrid) and Stats (StatisticsDiffGrid), a selected row
    // shows its operator
    // After over Before: the pair's plans, operators matched (OperatorMatch): changed yellow, removed red, added green.
    // A click selects the counterpart, the tooltip gives both figures. The diagram menu, "Heaviest by ..." and Alt+1 ..
    // Alt+4 act on the plan last clicked in; the status bar's zoom sets both, Ctrl+wheel one
    // The status bar shows how long the tab took to open and the memory it holds beside the plans' models (OpenMs, MemoryBytes)
    public sealed partial class CompareView : UserControl, IZoomable, IDiagramTab
    {
        #region Setup

        private const string LayoutKey = "compare.layout", LayoutVersion = "0", TextIgnoreKey = "compare.textIgnore";

        private readonly UserSettings _settings;
        private readonly DockLayout _layout;
        private int _renderSequence;
        private StatementPair _pair;

        public CompareView() : this(null) { }

        public CompareView(UserSettings settings)
        {
            InitializeComponent();
            _settings = settings;
            _mapPanel.ImageOptions.SvgImage = Icons.Get(Icons.Compare);
            _textPanel.ImageOptions.SvgImage = Icons.Get(Icons.OriginalText);
            _beforePanel.ImageOptions.SvgImage = _afterPanel.ImageOptions.SvgImage = Icons.Get(Icons.Diagram);
            _warningsPanel.ImageOptions.SvgImage = Icons.Get(Icons.Warnings);
            // The figures and arrows the plan tabs show
            _diagramA.CostMode = _diagramB.CostMode = settings?.Get("costMode") ?? "";
            _diagramA.ArrowMode = _diagramB.ArrowMode = settings?.Get("arrowMode") ?? "";
            _diagramA.CumulativeCosts = _diagramB.CumulativeCosts = settings?.GetBool(PlanView.CumulativeCostsKey, false) ?? false;
            // The Text panel's buttons as last left
            var ignore = (DiffIgnore)(settings?.GetInt(TextIgnoreKey, 0) ?? 0);
            foreach (var b in _textPanel.CustomHeaderButtons.OfType<CustomHeaderButton>().Where(b => b.Tag is string))
                b.Checked = ignore.HasFlag((DiffIgnore)Enum.Parse(typeof(DiffIgnore), (string)b.Tag));
            _layout = new DockLayout(_dock, settings, LayoutKey, LayoutVersion);
            _layout.KeepPanels();
            // "Heaviest by ...": each plan's steps in its panel's header; a click on another operator starts them again
            _sideA = new DiagramSide(_diagramA, () => _pair?.A, () => ZoomChanged?.Invoke(), op => Follow(_diagramA, op.Statement.Index, op.NodeId));
            _sideB = new DiagramSide(_diagramB, () => _pair?.B, () => ZoomChanged?.Invoke(), op => Follow(_diagramB, op.Statement.Index, op.NodeId));
            new HeaviestHeader(_dock, _beforePanel, _sideA.Heaviest);
            new HeaviestHeader(_dock, _afterPanel, _sideB.Heaviest);
            _diagramA.NodeClicked += (st, node) => { _sideA.Heaviest.ForgetUnless(st, node); Follow(_diagramA, st, node); };
            _diagramB.NodeClicked += (st, node) => { _sideB.Heaviest.ForgetUnless(st, node); Follow(_diagramB, st, node); };
            // What changed in the operators: their fill, their tooltips
            _diagramA.MarkOf = _diagramB.MarkOf = MarkOf;
            _diagramA.TooltipOf = _diagramB.TooltipOf = n => _operators?.Tooltip(n);
            _diagramA.Enter += (s, e) => Activate(_diagramA);
            _diagramB.Enter += (s, e) => Activate(_diagramB);
            _diagramA.ZoomChanged += () => Zoomed(_diagramA);
            _diagramB.ZoomChanged += () => Zoomed(_diagramB);
        }

        // Panels as the user left them in any compare tab, else the designer's. Only once the view is first shown:
        // before that the dock manager defers a layout loaded into its panels
        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            _layout.Restore();
        }

        #endregion

        #region The comparison

        public PlanComparison Comparison { get; private set; }
        // The plans compared, A's and B's, from the moment Compare is called (Comparison comes once they are compared)
        public PlanDocument PlanA { get; private set; }
        public PlanDocument PlanB { get; private set; }

        // A statement of the map double-clicked: to be shown in its plan's tab
        public event Action<PlanStatement> StatementOpened;

        private void OnStatementOpened(PlanStatement st) => StatementOpened?.Invoke(st);

        // Compares a with b, then lays out the pair that changed most (OpenMs)
        public void Compare(PlanDocument a, PlanDocument b)
        {
            PlanA = a;
            PlanB = b;
            _openClock = System.Diagnostics.Stopwatch.StartNew();
            CompareAndShow(a, b, null);
        }

        private bool _comparing; // The plans are being compared: the pairs are not changed meanwhile

        // The first comparison failed: the tab has nothing to show
        public event Action CompareFailed;

        // Compares on a worker, the window stays free: statements without a counterpart of the same query hash are
        // paired by likeness, each of A against each of B (1.8 s for 1000 against 1000). Then the guessed pairs are
        // shown, the one select picks selected
        private async void CompareAndShow(PlanDocument a, PlanDocument b, Func<StatementPair, bool> select)
        {
            _comparing = true;
            UseWaitCursor = true;
            PlanComparison comparison;
            try { comparison = await Task.Run(() => PlanComparison.Of(a, b)); }
            catch (Exception) when (Comparison == null && !IsDisposed)
            {
                CompareFailed?.Invoke(); // Nothing to show: the tab goes, the error is reported as any other
                throw;
            }
            finally
            {
                _comparing = false;
                if (!IsDisposed) UseWaitCursor = false;
            }
            if (IsDisposed) return;
            if (_openClock != null) CompareMs = _openClock.ElapsedMilliseconds;
            _pairedByHand = false;
            Show(comparison, select);
        }

        #endregion

        #region Open time and memory (the status bar's)

        private System.Diagnostics.Stopwatch _openClock; // From Compare until the first pair is laid out

        // How long the tab took to open: comparing, then laying out the first pair's plans; null until then (and without Compare)
        public long? OpenMs { get; private set; }
        public long? CompareMs { get; private set; }

        // Memory held beside the plans' models (those are their tabs'): the comparison and the pair's diagrams,
        // matches, warnings and statistics; counted again for each pair shown
        public long? MemoryBytes { get; private set; }
        public (string Part, long Bytes)[] MemoryParts { get; private set; }

        // The open time or the memory is known (again)
        public event Action StateChanged;

        // Counts the memory on a worker thread (ModelSize, as a plan tab's); what it walks is not changed once made
        private async void MeasureMemory()
        {
            var sequence = _renderSequence;
            object comparison = Comparison, a = _diagramA.Content, b = _diagramB.Content, match = _operators;
            object diffs = new object[] { _pairWarnings, _pairStatistics };
            var parts = await Task.Run(() => new (string Part, long Bytes)[]
            {
                ("Comparison", ModelSize.Of(comparison, besideModel: true)),
                ("Diagram layouts", ModelSize.Of(a, besideModel: true) + ModelSize.Of(b, besideModel: true)),
                ("Operators matched", ModelSize.Of(match, besideModel: true)),
                ("Warnings and stats", ModelSize.Of(diffs, besideModel: true)),
            });
            if (IsDisposed || sequence != _renderSequence) return;
            MemoryParts = parts;
            MemoryBytes = parts.Sum(p => p.Bytes);
            StateChanged?.Invoke();
        }

        // The comparison shown, the pair select picks selected (else the one that changed most)
        private void Show(PlanComparison comparison, Func<StatementPair, bool> select)
        {
            Comparison = comparison;
            PlanA = comparison.A;
            PlanB = comparison.B;
            _map.Comparison = comparison;
            _totals.Comparison = comparison;
            var pair = (select == null ? null : comparison.Pairs.FirstOrDefault(select))
                ?? comparison.Pairs.OrderByDescending(p => Math.Abs(p.Delta ?? 0)).FirstOrDefault();
            if (pair != null) SelectPair(pair);
        }

        #endregion

        #region Swapped, paired by hand

        private bool _pairedByHand; // The pairs are not the guessed ones (Reset matching gives those back)
        private PlanStatement _menuStatement; // The statement the map's menu is for
        private bool _menuOfA;

        // A and B swapped (the Map's header): the tab is named the other way round
        public event Action Swapped;

        // B against A, the same pairs; each plan keeps its zoom and the one last clicked in stays so
        private void OnSwapClick(object sender, ButtonEventArgs e)
        {
            if (Comparison == null || _comparing) return;
            var old = _pair;
            var zoom = _diagramA.ZoomFactor;
            _diagramA.ZoomFactor = _diagramB.ZoomFactor;
            _diagramB.ZoomFactor = zoom;
            _activeDiagram = _activeDiagram == _diagramB ? _diagramA : _diagramB;
            Show(Comparison.Swapped(), p => old != null && p.A.SequenceEqual(old.B) && p.B.SequenceEqual(old.A));
            Swapped?.Invoke();
        }

        // A statement dragged onto one of the other plan: the two paired, selected
        private void OnLinkRequested(PlanStatement a, PlanStatement b, StatementPair join)
        {
            if (_comparing) return;
            _pairedByHand = true;
            Show(Comparison.Link(a, b, join), p => p.A.Contains(a) && p.B.Contains(b));
        }

        private void OnMapMenuRequested(PlanStatement st, bool ofA, Point screen)
        {
            if (_comparing) return;
            _menuStatement = st;
            _menuOfA = ofA;
            var pair = Comparison.Pairs.First(p => (ofA ? p.A : p.B).Contains(st));
            _unlinkMenu.Caption = "&Unlink " + StatementPair.Name(ofA, st);
            _unlinkMenu.Enabled = pair.A.Count > 0 && pair.B.Count > 0;
            _resetPairsMenu.Enabled = _pairedByHand;
            _mapMenu.ShowPopup(screen);
        }

        // The statement alone: removed or added; selected
        private void OnUnlinkClick(object sender, ItemClickEventArgs e)
        {
            _pairedByHand = true;
            PlanStatement st = _menuStatement;
            var ofA = _menuOfA;
            Show(Comparison.Unlink(st, ofA), p => (ofA ? p.A : p.B).Contains(st));
        }

        // The pairs guessed again; the selected statement's pair stays selected
        private void OnResetPairsClick(object sender, ItemClickEventArgs e)
        {
            if (_comparing) return;
            var old = _pair;
            CompareAndShow(Comparison.A, Comparison.B, p => old != null && (p.A.Intersect(old.A).Any() || p.B.Intersect(old.B).Any()));
        }

        #endregion

        #region Zoom (the status bar's)

        // The zoom changed: the one shown is another plan's, or a plan was zoomed
        public event Action ZoomChanged;

        public bool HasPlan => Comparison != null;

        // The zoom of the plan last clicked in
        public double ZoomFactor => (_activeDiagram ?? _diagramA).ZoomFactor;

        // Both plans at one zoom
        public void SetZoom(double factor)
        {
            _diagramA.ZoomFactor = _diagramB.ZoomFactor = factor;
            ZoomChanged?.Invoke();
        }

        private void Activate(DiagramView diagram)
        {
            if (_activeDiagram == diagram) return;
            _activeDiagram = diagram;
            ZoomChanged?.Invoke();
        }

        // A plan zoomed with Ctrl+wheel: the zoom shown is its
        private void Zoomed(DiagramView diagram)
        {
            _activeDiagram = diagram;
            ZoomChanged?.Invoke();
        }

        #endregion

        #region The selected pair

        // The pair selected in the map: the text and the plans show it
        public void SelectPair(StatementPair pair)
        {
            _pair = pair;
            _map.SelectedPair = pair;
            _beforePanel.Text = PlanCaption("Before", true, pair.A);
            _afterPanel.Text = PlanCaption("After", false, pair.B);
            ShowText();
            _ = ShowPlansAsync(pair);
        }

        private void OnPairClicked(StatementPair pair) => SelectPair(pair);

        // Plan panel names the statements it shows: "Before - B1", "After - A5 + A6"; its name alone without any
        private static string PlanCaption(string panel, bool ofA, IReadOnlyList<PlanStatement> statements) =>
            statements.Count == 0 ? panel : panel + " - " + StatementPair.Names(ofA, statements);

        #endregion

        #region Text

        // What the Text panel's header buttons leave out of the comparison
        public DiffIgnore TextIgnore =>
            _textPanel.CustomHeaderButtons.OfType<CustomHeaderButton>().Where(b => b.Checked && b.Tag is string)
                .Aggregate(DiffIgnore.None, (all, b) => all | (DiffIgnore)Enum.Parse(typeof(DiffIgnore), (string)b.Tag));

        private void OnTextOptionClick(object sender, ButtonEventArgs e)
        {
            if (_settings != null && _settings.GetInt(TextIgnoreKey, 0) != (int)TextIgnore)
            {
                _settings.Set(TextIgnoreKey, (int)TextIgnore);
                _settings.Save();
            }
            ShowText();
        }

        // The pair's statements, a side's several one under the other
        private void ShowText()
        {
            if (_pair == null) return;
            string Text(IReadOnlyList<PlanStatement> statements) =>
                string.Join(Environment.NewLine + Environment.NewLine, statements.Select(s => (s.StatementText ?? "").Trim()));
            var diff = TextDiff.Of(Text(_pair.A), Text(_pair.B), TextIgnore);
            _text.Diff = diff;
        }

        #endregion

        #region Plans

        // Lays out each side's statements, matches operators, warnings and statistics on a worker (as a plan tab's diagram); a newer selection wins
        private async Task ShowPlansAsync(StatementPair pair)
        {
            var sequence = ++_renderSequence;
            var arrowMode = _diagramA.ArrowMode;
            var (built, match, warnings, statistics) = await Task.Run(() =>
            {
                var m = OperatorMatch.Of(pair.A, pair.B);
                using (var measurer = new DiagramTextMeasurer())
                    return (new[] { Build(pair.A, measurer, arrowMode), Build(pair.B, measurer, arrowMode) }, m,
                        WarningDiff.Of(pair.A, pair.B, m), StatisticsDiff.Of(pair.A, pair.B));
            });
            if (sequence != _renderSequence || IsDisposed) return;
            _operators = match;
            _diagramA.Content = built[0];
            _diagramB.Content = built[1];
            _sideA.Heaviest.Forget();
            _sideB.Heaviest.Forget();
            _pairWarnings = warnings;
            _pairStatistics = statistics;
            ShowWarnings();
            ShowStatistics();
            if (_openClock != null)
            {
                OpenMs = _openClock.ElapsedMilliseconds;
                _openClock = null;
                StateChanged?.Invoke();
            }
            MeasureMemory();
        }

        #endregion

        #region Operators against the other plan's

        private OperatorMatch _operators; // The shown pair's

        // Changed operator pastel yellow, removed soft red, added pastel green (the grids' colours, mostly see-through
        // so the node's own shades show); none for the same operator and the statement's node
        private Color? MarkOf(DiagramNode node)
        {
            if (_operators == null || node.Operator == null) return null;
            var change = _operators.ChangeOf(node.Operator);
            var kind = change == OperatorChange.Changed ? ShareKind.Statistics : change == OperatorChange.Removed ? ShareKind.Duration
                : change == OperatorChange.Added ? ShareKind.Reads : (ShareKind?)null;
            return kind == null ? (Color?)null : Color.FromArgb(84, DiagramColors.ShareBars[kind.Value]);
        }

        // An operator (or a statement's node) selected in one plan: its counterpart is selected in the other and
        // scrolled to; without one nothing is
        private void Follow(DiagramView from, int statementIndex, int nodeId)
        {
            if (_operators == null || _pair == null) return;
            var fromA = from == _diagramA;
            var st = (fromA ? _pair.A : _pair.B).FirstOrDefault(s => s.Index == statementIndex);
            if (st == null) return;
            var other = fromA ? _diagramB : _diagramA;
            if (nodeId == DiagramView.StatementNode)
            {
                var counterpart = _operators.CounterpartOf(st);
                other.Highlight(counterpart?.Index ?? -1, DiagramView.StatementNode, scroll: counterpart != null);
                return;
            }
            var op = _operators.CounterpartOf(st.Operator(nodeId));
            other.Highlight(op?.Statement.Index ?? -1, op?.NodeId ?? -1, scroll: op != null);
        }

        #endregion

        #region Warnings and statistics of the pair

        private IReadOnlyList<WarningDiff> _pairWarnings; // The selected pair's
        private IReadOnlyList<StatisticsDiff> _pairStatistics;

        // The pair's warnings against each other
        private void ShowWarnings()
        {
            if (_pairWarnings != null) _warnings.LoadDiffs(_pairWarnings);
        }

        // The statistics the pair's statements loaded, A's against B's
        private void ShowStatistics()
        {
            if (_pairStatistics != null) _stats.LoadDiffs(_pairStatistics);
        }

        // A warning selected: its operator in its plan (A's when gone), its counterpart in the other. The statement's node
        // for the statement's own and a missing index
        private void OnWarningSelected(WarningDiff warning) =>
            ShowNode(warning.Statement, warning.Warning?.NodeId ?? DiagramView.StatementNode, warning.Change == WarningChange.Gone);

        // Statistics selected: the heaviest operator on their index, B's (A's when only A has one), and its counterpart
        // in the other plan
        private void OnStatisticsSelected(StatisticsDiff statistics)
        {
            var op = statistics.OperatorB ?? statistics.OperatorA;
            if (op != null) ShowNode(op.Statement, op.NodeId, op == statistics.OperatorB);
        }

        // The operator (or the statement: DiagramView.StatementNode) of a row in its plan, its counterpart in the other
        private void ShowNode(PlanStatement st, int nodeId, bool ofA)
        {
            if (_pair == null || !(ofA ? _pair.A : _pair.B).Contains(st)) return;
            var diagram = ofA ? _diagramA : _diagramB;
            diagram.Highlight(st.Index, nodeId, scroll: true);
            Follow(diagram, st.Index, nodeId);
        }

        private static DiagramContent Build(IReadOnlyList<PlanStatement> statements, DiagramTextMeasurer measurer, string arrowMode) =>
            statements.Count == 0 ? null : DiagramContent.Build(statements, measurer, arrowMode);

        #endregion

        #region The plans' menu

        // Right click on a plan: the window's diagram menu for that plan alone, without All statements; the figures and
        // arrows it sets are the window's, for both plans (CostMode, ArrowMode, CumulativeCosts)
        internal event Action<IPlanDiagram, Point> DiagramMenuRequested;

        private readonly DiagramSide _sideA, _sideB;
        private DiagramView _activeDiagram; // The plan last clicked in: Alt+1 .. Alt+4 and the zoom shown are its (A's at first)

        private void OnBeforeMenuRequested(Point screen) => RequestMenu(_sideA, screen);
        private void OnAfterMenuRequested(Point screen) => RequestMenu(_sideB, screen);

        private void RequestMenu(DiagramSide side, Point screen)
        {
            if (!side.HasPlan) return;
            Activate(side.Diagram);
            DiagramMenuRequested?.Invoke(side, screen);
        }

        #endregion

        #region What the diagrams show

        // What the percentage above every operator is a share of, what the arrows carry: the window's, every tab's
        public string CostMode
        {
            get => _diagramA.CostMode;
            set => _diagramA.CostMode = _diagramB.CostMode = value;
        }

        public string ArrowMode
        {
            get => _diagramA.ArrowMode;
            set => _diagramA.ArrowMode = _diagramB.ArrowMode = value;
        }

        public bool CumulativeCosts
        {
            get => _diagramA.CumulativeCosts;
            set => _diagramA.CumulativeCosts = _diagramB.CumulativeCosts = value;
        }

        // The plan last clicked in: what Alt+1 .. Alt+4 and Ctrl+1 .. Ctrl+3 act on (MainForm)
        internal IPlanDiagram ActiveSide => _activeDiagram == _diagramB ? _sideB : _sideA;
        public HeaviestSteps Heaviest => ActiveSide.Heaviest;

        #endregion

        #region Layout

        // The main window's Reset window layout on this tab: the designer's panels, for every compare tab from now on
        public void ResetLayout()
        {
            _layout.Reset();
            _layout.Save();
        }

        // A panel moved or sized: the layout of every compare tab from now on
        private void OnLayoutChanged(object sender, EventArgs e) => _layout.Save();

        #endregion
    }
}
