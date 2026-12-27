using DevExpress.XtraBars.Docking;
using DevExpress.XtraGrid.Views.Grid;
using DevExpress.XtraVerticalGrid;
using DevExpress.XtraVerticalGrid.Events;
using ExecutionPlan.Core;
using ExecutionPlan.Core.Analysis;
using ExecutionPlan.Core.Diagram;
using ExecutionPlan.Core.Text;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using ExecutionPlan.Render;

namespace ExecutionPlan.Viewer
{
    // Main window's tool panels around the plan documents, as Visual Studio's around its editors: Statements grid,
    // statement text, Properties and the detail panels, one set for the window, each in a DockPanel the user may dock, group, float, auto-hide or close
    // They show the active plan (Bind). A panel is filled only when on screen and stale: a plan with 10,000 operators
    // fills the panel the user looks at, not all of them. The controls are the designer's, this class only drives them
    public sealed class PlanPanels
    {
        #region Controls and state

        // The controls and their panels, given by the main window
        public StatementGrid StatementGrid;
        public RichTextBox StatementText;
        public OperatorGrid Operators;
        public TableIoGrid TableIo;
        public MemoryGrantsGrid MemoryGrants;
        public WarningsGrid Warnings;
        public IndexesGrid Indexes;
        public RichTextBox Missing;
        public StatsGrid Stats;
        public WaitsGrid Waits;
        public ParametersGrid Parameters;
        public HeavyOperators HeavyOperators;
        public XmlTreePanel Xml;
        public PropertyGridControl Properties;
        public DockPanel StatementsPanel, TextPanel, OperatorsPanel, ReadsPanel, MemoryGrantsPanel, WarningsPanel, IndexesPanel, MissingIndexesPanel, StatsPanel, WaitsPanel, ParametersPanel, HeavyOperatorsPanel, XmlPanel, PropertiesPanel;
        // The Statements panel's Connect on a plan tab: the connection dialog, its choice the tab's (MainForm)
        public Action<PlanView> Connect;

        private PlanView _view;
        // Panels whose content is stale for the bound view's statement; filled when shown
        private readonly HashSet<DockPanel> _dirty = new HashSet<DockPanel>();
        // Panels that show something of a plan now (an empty one needs no clearing when another plan is bound)
        private readonly HashSet<DockPanel> _holding = new HashSet<DockPanel>();
        // Tree the XML panel holds (PlanView.XmlRoot): a switch back to the same plan does not reload it
        private XmlTree _xmlShownRoot;
        private readonly HashSet<PlanView> _xmlParsing = new HashSet<PlanView>(); // Plans whose source is being parsed for the XML panel
        // The ranges currently painted in the statement text, to be cleared before the next operator's
        private readonly List<KeyValuePair<int, int>> _textMarks = new List<KeyValuePair<int, int>>();
        private static readonly Color TextMarkColor = Theme.MarkText.ToColor();
        // Columns a lookup fetches (pastel orange), painted over the other marks: one inside a marked condition shows
        private static readonly Color ColumnMarkColor = Theme.MarkColumn.ToColor();
        // The operator's index named by a table hint (pastel red)
        private static readonly Color IndexHintMarkColor = Theme.MarkIndexHint.ToColor();

        // Panels the View menu opens and closes, in the order of the detail panels' tabs (Properties, its own group, last)
        public DockPanel[] DetailPanels => new[] { HeavyOperatorsPanel, OperatorsPanel, ReadsPanel, MemoryGrantsPanel, WaitsPanel, StatsPanel, ParametersPanel, MissingIndexesPanel, WarningsPanel, IndexesPanel, XmlPanel, PropertiesPanel };
        // Every panel: the Statements grid and the statement text, then the detail panels
        private IEnumerable<DockPanel> AllPanels => new[] { StatementsPanel, TextPanel }.Concat(DetailPanels);
        // The panels whose grid shows one statement's rows: filled and cleared alike
        private Dictionary<DockPanel, IStatementGrid> _statementGrids;
        // Grid of each panel that has one (Statements and the statement grids): its header shows the grid's filter
        public IReadOnlyDictionary<DockPanel, GridView> Grids { get; private set; }

        // The view the panels show (null: the Overview, nothing to show)
        public PlanView View => _view;

        #endregion

        #region Setup

        // Hooks the controls once the main window has created them
        public void Attach(UserSettings settings)
        {
            // The grids of one statement's rows, each in its panel, the key its column layout is kept under
            var grids = new (DockPanel Panel, RowGridControl Grid, string Layout)[]
            {
                (OperatorsPanel, Operators, "grid.operators"), (ReadsPanel, TableIo, "grid.tableio"), (MemoryGrantsPanel, MemoryGrants, "grid.memorygrants"),
                (StatsPanel, Stats, "grid.stats"), (WaitsPanel, Waits, "grid.waits"), (ParametersPanel, Parameters, "grid.parameters"),
                (WarningsPanel, Warnings, "grid.warnings"), (IndexesPanel, Indexes, "grid.indexes"),
            };
            _statementGrids = grids.ToDictionary(g => g.Panel, g => (IStatementGrid)g.Grid);
            Grids = new[] { (Panel: StatementsPanel, Grid: (RowGridControl)StatementGrid, Layout: "grid.statements") }.Concat(grids).ToDictionary(g => g.Panel, g => g.Grid.View);

            // The plan's grids act on the selection alone; a double-click does nothing more (it would bring forward a panel the user did not pick)
            StatementGrid.ItemSelected += st => _view?.SelectStatement(st);

            // Column widths / order of the grids are remembered per grid
            GridLayout.Attach(StatementGrid, "grid.statements", settings);
            foreach (var g in grids) GridLayout.Attach(g.Grid, g.Layout, settings);

            // A warning selected: its operator in the diagram, the XML and the text, as in the operator grids; the statement's node for its own
            Warnings.ItemSelected += w => ShowNode(w.Statement, w.NodeId ?? DiagramView.StatementNode, ShareKind.Cost);
            Operators.ItemSelected += ShowOperator;
            MemoryGrants.ItemSelected += ShowOperator;
            // A tile: as a step of "Heaviest by ...", flashed in its tree map's colour
            HeavyOperators.ItemSelected += (op, kind) => _view?.GoToOperator(op, kind);
            // The values a warning rests on, marked as the tooltip marks them
            Properties.CustomDrawRowHeaderCell += OnPropertyHeaderDraw;
            Properties.CustomDrawRowValueCell += OnPropertyValueDraw;
            Properties.ToolTipController = GridTooltips.Shared;
            GridTooltips.Shared.GetActiveObjectInfo += OnPropertiesTip;
            Properties.Disposed += (s, e) => GridTooltips.Shared.GetActiveObjectInfo -= OnPropertiesTip;
            // A Reads row points at its operator, the heaviest of several, in the diagram, the XML and the text
            TableIo.ItemSelected += a => ShowOperator(a.Heaviest, ShareKind.Reads);
            // Statistics row likewise: statistics of an index have its name, so the heaviest operator on that index (longest,
            // then most CPU, logical reads, estimated cost); none for statistics of their own (_WA_Sys_..., CREATE STATISTICS)
            Stats.ItemSelected += s => ShowOperator(StatisticsOperator(s));

            // Statements' Save plan, Anonymize plan and Keep plan (server or execution stats tab): the plan of the tab
            // shown, on while there is one (ShowPlanButtons)
            StatementsPanel.CustomButtonClick += (s, e) =>
            {
                var tag = (e.Button as CustomHeaderButton)?.Tag as string;
                if (tag == "SavePlan") _view?.SaveAs();
                else if (tag == "AnonymizePlan") _view?.Anonymize();
                else if (tag == "KeepPlan") _view?.KeepPlan();
                // Plan tab's server (its objects are read from it): the Indexes' Refresh is on from then (ShowPlanButtons)
                else if (tag == "Connect" && _view != null)
                {
                    Connect?.Invoke(_view);
                    ShowPlanButtons();
                }
            };
            // The Indexes' Refresh: the indexes read
            IndexesPanel.CustomButtonClick += (s, e) =>
            {
                if (_view != null && (e.Button as CustomHeaderButton)?.Tag as string == "Refresh") _ = RefreshIndexesAsync(_view);
            };

            // A panel that comes on screen (its tab picked, slid out, floated, shown from the menu) is filled if stale
            foreach (var panel in AllPanels)
            {
                var p = panel;
                p.ControlContainer.VisibleChanged += (s, e) => OnPanelVisibilityChanged(p);
            }
        }

        #endregion

        #region Going to an operator

        // The heaviest operator of the shown statement on the index the statistics are named after; null for none
        private PlanOperator StatisticsOperator(StatisticsInfo s) =>
            _view?.Selected is PlanStatement st ? DiagramLayout.HeaviestOperator(st.OperatorsOnIndexOf(s)) : null;

        // The operator of a grid row in the diagram and the panels (ShowAround)
        private void ShowOperator(PlanOperator op) => ShowOperator(op, ShareKind.Cost);

        // The same, the operator flashed in the diagram in the bar colour of flash
        private void ShowOperator(PlanOperator op, ShareKind flash)
        {
            if (op != null) ShowNode(op.Statement, op.NodeId, flash);
        }

        // An operator or the statement itself (DiagramView.StatementNode)
        private void ShowNode(PlanStatement st, int nodeId, ShareKind flash)
        {
            _view?.Highlight(st, nodeId, flash);
            ShowAround(st, nodeId);
        }

        // Operator (DiagramView.StatementNode: the statement itself) in the Heavy Operators, Reads, Grants, Warnings, Indexes, XML, Properties and statement text panels
        private void ShowAround(PlanStatement st, int nodeId)
        {
            var node = nodeId == DiagramView.StatementNode ? (int?)null : nodeId;
            SelectInHeavyOperators(st, node);
            ShowInTableIo(st, nodeId);
            if (node != null) { ShowInMemoryGrants(st, nodeId); ShowInWarnings(st, nodeId); ShowInIndexes(st, nodeId); }
            ShowInXml(st.Index, node);
            ShowInText(node == null ? null : st.Operator(nodeId));
        }

        #endregion

        #region The active plan

        // The panels show view (the active tab's; null for the Overview): every one is stale, the visible ones fill now
        public void Bind(PlanView view)
        {
            if (ReferenceEquals(view, _view)) return;
            if (_view != null)
            {
                _view.PlanLoaded -= OnPlanLoaded;
                _view.StatementChanged -= OnStatementChanged;
                _view.StatementShown -= OnStatementShown;
                _view.ShowAllChanged -= OnShowAllChanged;
                _view.NodeClicked -= OnNodeClicked;
                _view.XmlReleased -= OnXmlReleased;
                _view.XmlInView = false;
            }
            _view = view;
            if (view != null)
            {
                view.PrepareStatementRows = StatementGrid.PrepareRows; // Thread-safe: the rows are built while the plan loads
                view.PlanLoaded += OnPlanLoaded;
                view.StatementChanged += OnStatementChanged;
                view.StatementShown += OnStatementShown;
                view.ShowAllChanged += OnShowAllChanged;
                view.NodeClicked += OnNodeClicked;
                view.XmlReleased += OnXmlReleased;
            }
            LoadStatements();
            SelectHeavyOperator();
            MarkAllDirty();
            // Panels out of sight let go of the previous plan now (filled for this one when shown): a closed tab's plan
            // must not live on in rows nobody looks at
            foreach (var p in AllPanels) if (p != StatementsPanel && _holding.Contains(p) && !IsShown(p)) Clear(p);
            FillVisible();
        }

        // Empties a panel (it stays stale)
        private void Clear(DockPanel panel)
        {
            _holding.Remove(panel);
            if (_statementGrids.TryGetValue(panel, out var grid)) grid.LoadStatement(null);
            else if (panel == MissingIndexesPanel) Missing.Clear();
            else if (panel == HeavyOperatorsPanel) { HeavyOperators.LoadStatements(null); _heavyPlan = null; }
            else if (panel == TextPanel) { StatementText.Clear(); _textMarks.Clear(); }
            else if (panel == XmlPanel) { Xml.LoadXml(null); _xmlShownRoot = null; }
            else if (panel == PropertiesPanel) Properties.SelectedObject = null;
        }

        // The Statements panel shows the bound plan's statements, its selected statement current (silently)
        private void LoadStatements()
        {
            var view = _view;
            ShowPlanButtons();
            if (view?.Plan == null) { StatementGrid.LoadPlan(null); return; }
            StatementGrid.LoadPlan(view.Plan, view.StatementRows);
            if (view.Selected != null) StatementGrid.SelectStatement(view.Selected);
        }

        // Save plan and Anonymize plan are on while the rows are a plan's; Keep plan is there for a plan got from a server;
        // Connect on a plan tab alone, its tip the server chosen; the Indexes' Refresh is on with a plan and a connection
        // Again after a layout is loaded: it brings the buttons as they were saved
        public void ShowPlanButtons()
        {
            foreach (var b in StatementsPanel.CustomHeaderButtons.OfType<CustomHeaderButton>())
            {
                var tag = b.Tag as string;
                if (tag == "SavePlan" || tag == "AnonymizePlan") b.Enabled = _view?.Plan != null;
                else if (tag == "KeepPlan") b.Visible = _view?.OwnConnection == true && _view.Plan != null;
                else if (tag == "Connect")
                {
                    b.Visible = _view?.OwnConnection != true;
                    b.ToolTip = _view?.Origin == null ? "Connect to the server the plan's objects are on" : "Connected to " + _view.Origin + "; click to connect to another server";
                }
            }
            foreach (var b in IndexesPanel.CustomHeaderButtons.OfType<CustomHeaderButton>())
                if (b.Tag as string == "Refresh") b.Enabled = _view?.Plan != null && _view.ConnectionString != null && !_view.ReadingIndexes;
        }

        // Indexes' Refresh: the indexes of every statement's objects read from the tab's server (IndexSource), kept on
        // the tab (PlanView.IndexesRead) and shown for its statement; Refresh is off meanwhile. Failed queries are told, the others shown
        private async Task RefreshIndexesAsync(PlanView view)
        {
            if (view.Plan == null || view.ConnectionString == null || view.ReadingIndexes) return;
            view.ReadingIndexes = true;
            ShowPlanButtons();
            try
            {
                var objects = view.Plan.Statements.SelectMany(st => st.Operators).SelectMany(op => op.Objects).ToList();
                var read = await IndexSource.ReadAsync(view.ConnectionString, objects, view.CommandTimeout);
                if (view.IsDisposed) return;
                view.IndexesRead = read;
                if (read.Errors.Count > 0)
                    DevExpress.XtraEditors.XtraMessageBox.Show(view, string.Join(Environment.NewLine, read.Errors), "Indexes", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            catch (Exception ex)
            {
                if (!view.IsDisposed) DevExpress.XtraEditors.XtraMessageBox.Show(view, ex.Message, "Indexes", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                view.ReadingIndexes = false;
                if (ReferenceEquals(view, _view))
                {
                    ShowPlanButtons();
                    _dirty.Add(IndexesPanel);
                    if (IsShown(IndexesPanel)) FillPanel(IndexesPanel);
                }
            }
        }

        private void OnPlanLoaded(PlanView view)
        {
            _xmlShownRoot = null;
            Xml.LoadXml(null); // The previous plan's tree; the new one is parsed when the XML panel shows it
            LoadStatements(); // Makes the first row current, silently; the view selects its first statement next
            SelectHeavyOperator();
        }

        private void OnStatementChanged(PlanView view)
        {
            if (view.Selected != null && !ReferenceEquals(StatementGrid.CurrentItem, view.Selected)) StatementGrid.SelectStatement(view.Selected);
            MarkAllDirty();
            Dirty(StatementsPanel, false); // Already current
            if (view.ShowAll && _heavyOfAll && ReferenceEquals(_heavyPlan, view.Plan)) Dirty(HeavyOperatorsPanel, false); // All statements: the same operators
        }

        // The diagram shows the statement: the panels on screen fill (the diagram comes first)
        private void OnStatementShown(PlanView view) => FillVisible();

        // The diagram switched to or from all statements: the Heavy Operators panel shows what the diagram shows
        private void OnShowAllChanged(PlanView view)
        {
            _dirty.Add(HeavyOperatorsPanel);
            if (IsShown(HeavyOperatorsPanel)) FillPanel(HeavyOperatorsPanel);
        }

        private void OnNodeClicked(PlanView view, PlanStatement st, int nodeId) => NavigateToOperator(st, nodeId);

        private void OnXmlReleased(PlanView view)
        {
            if (_xmlShownRoot == null || view.XmlRoot != null) return;
            _xmlShownRoot = null;
            Xml.LoadXml(null);
            _dirty.Add(XmlPanel);
        }

        private void MarkAllDirty()
        {
            foreach (var p in AllPanels) _dirty.Add(p);
        }

        private void Dirty(DockPanel panel, bool dirty)
        {
            if (dirty) _dirty.Add(panel); else _dirty.Remove(panel);
        }

        #endregion

        #region Filling what is on screen

        // Panel is on screen: docked or floating and not behind another tab, or slid out of its auto-hide bar
        public static bool IsShown(DockPanel panel) =>
            panel != null && !panel.IsDisposed && panel.Visibility != DockVisibility.Hidden && panel.ControlContainer != null && panel.ControlContainer.Visible;

        private void OnPanelVisibilityChanged(DockPanel panel)
        {
            if (panel == XmlPanel && _view != null) _view.XmlInView = IsShown(XmlPanel);
            if (IsShown(panel)) FillPanel(panel);
        }

        private void FillVisible()
        {
            if (_view != null) _view.XmlInView = IsShown(XmlPanel);
            foreach (var p in AllPanels) if (IsShown(p)) FillPanel(p);
        }

        // Fills a panel for the bound view's statement if its content is stale (or clears it when no plan is bound)
        private void FillPanel(DockPanel panel)
        {
            if (panel == null || !_dirty.Contains(panel)) return;
            var view = _view;
            var st = view?.Selected;
            if (view != null && st == null)
            {
                // Empty tab, or a plan still loading (filled when its first statement is shown): nothing of another plan
                if (_holding.Contains(panel)) Clear(panel);
                return;
            }
            _dirty.Remove(panel);
            if (st != null) _holding.Add(panel); else _holding.Remove(panel);
            if (panel == IndexesPanel) Indexes.Read = view?.IndexesRead;
            if (_statementGrids.TryGetValue(panel, out var grid)) grid.LoadStatement(st);
            else if (panel == StatementsPanel) LoadStatements();
            else if (panel == MissingIndexesPanel) FillMissingIndexes(st);
            else if (panel == HeavyOperatorsPanel) FillHeavyOperators(view, st);
            else if (panel == TextPanel) FillStatementText(st);
            else if (panel == XmlPanel) _ = ShowXmlAsync();
            else if (panel == PropertiesPanel) ShowProperties();
        }

        #endregion

        #region Panels from the menu

        // Shows a panel (it was closed: back where it was) and brings it to the front of its group
        public static void Activate(DockPanel panel)
        {
            if (panel == null) return;
            if (panel.Visibility == DockVisibility.Hidden) panel.Show();
            if (panel.ParentPanel != null && panel.ParentPanel.Tabbed) panel.ParentPanel.ActiveChild = panel;
            if (panel.Visibility == DockVisibility.AutoHide) panel.ShowSliding();
        }

        #endregion

        #region Selection across the panels

        // Node clicked in the diagram: its statement becomes current (another one in "All statements") and it is selected in the grids
        private void NavigateToOperator(PlanStatement st, int nodeId)
        {
            var view = _view;
            if (view?.Plan == null || st == null) return;
            if (!ReferenceEquals(st, view.Selected))
            {
                StatementGrid.SelectStatement(st); // Silently; the view switch below
                view.SelectStatement(st);
            }

            // The panels get the selection, none is brought forward: the user works in the panel they picked (a hidden grid shows the operator selected when it comes on screen)
            FillPanel(OperatorsPanel); // The grid gets the selection, so it must be current

            // The statement's own node: its element in the XML, its Properties
            if (nodeId != DiagramView.StatementNode) Operators.SelectOperator(st, nodeId);
            ShowAround(st, nodeId);
        }

        // Reads row of the operator's table (without one the selection stays), silently: the grid's own selection would
        // point the diagram at the table's heaviest operator instead
        private void ShowInTableIo(PlanStatement st, int nodeId)
        {
            FillPanel(ReadsPanel);
            TableIo.SelectOperator(st, nodeId);
        }

        // Indexes row of the operator's index (or heap), silently; an operator without one leaves the selection
        private void ShowInIndexes(PlanStatement st, int nodeId)
        {
            FillPanel(IndexesPanel);
            Indexes.SelectOperator(st, nodeId);
        }

        // The operator's row in the Grants grid (silently); an operator without a grant leaves the selection
        private void ShowInMemoryGrants(PlanStatement st, int nodeId)
        {
            FillPanel(MemoryGrantsPanel);
            MemoryGrants.SelectOperator(st, nodeId);
        }

        // Operator's first warning in the Warnings grid (silently); without one the selection stays, as does one of its warnings already current (picked in that grid)
        private void ShowInWarnings(PlanStatement st, int nodeId)
        {
            FillPanel(WarningsPanel);
            Warnings.SelectOperator(st, nodeId);
        }

        #endregion

        #region Heavy Operators panel

        // Whether the Heavy Operators panel shows all the statements (the diagram's "All statements") of _heavyPlan
        private bool _heavyOfAll;
        private PlanDocument _heavyPlan;

        // The operators of the statement, or of all the plan's statements when the diagram shows them all
        private void FillHeavyOperators(PlanView view, PlanStatement st)
        {
            _heavyOfAll = view != null && view.ShowAll;
            _heavyPlan = st == null ? null : view?.Plan;
            HeavyOperators.LoadStatements(st == null ? null : _heavyOfAll ? view.Plan.Statements : new[] { st });
        }

        // Operator's tile selected in each tree map of the Heavy Operators panel (silently; the maps are filled when the panel shows)
        private void SelectInHeavyOperators(PlanStatement st, int? nodeId) => HeavyOperators?.SelectOperator(st, nodeId);

        // The one the shown tab points at (none: nothing), not the last tab's: a closed plan would live on in it
        private void SelectHeavyOperator() => SelectInHeavyOperators(_view?.StatementAt(_view.XmlTargetStatement), _view?.XmlTargetNode);

        #endregion

        #region XML panel

        // Points the XML and Properties panels at a statement / operator: at once when on screen, else when next shown
        private void ShowInXml(int statementIndex, int? nodeId)
        {
            var view = _view;
            if (view == null) return;
            view.XmlTargetStatement = statementIndex;
            view.XmlTargetNode = nodeId;
            if (IsShown(XmlPanel)) _ = ShowXmlAsync();
            else _dirty.Add(XmlPanel);
            if (IsShown(PropertiesPanel)) ShowProperties();
            else _dirty.Add(PropertiesPanel);
        }

        // XML panel: the source is parsed on a worker the first time it is shown (the model was parsed without keeping
        // the tree), then the tree navigates by position (QueryPlan ordinal = statement Index, NodeId). The tree stays
        // with the plan until released (PlanView)
        private async Task ShowXmlAsync()
        {
            var view = _view;
            if (view == null) { _xmlShownRoot = null; Xml.LoadXml(null); return; }
            view.XmlInView = IsShown(XmlPanel);
            if (view.XmlRoot != null) { ShowXmlTree(view); return; }
            // Another plan's tree must not stand in for this one while it is parsed
            if (_xmlShownRoot != null) { Xml.LoadXml(null); _xmlShownRoot = null; }
            if (view.Source == null || !_xmlParsing.Add(view)) return; // One parse per plan; its end shows the tree

            var generation = view.LoadGeneration;
            var source = view.Source;
            view.SetStatus("Parsing the XML for the XML panel...");
            XmlTree root = null;
            // The tree straight from the inflating stream: the text never exists as one string (48 MB for a 24 MB plan)
            try
            {
                var gz = await source; // Still packing right after the plan came
                root = await Task.Run(() => { using (var reader = CompressedText.OpenText(gz)) return XmlTree.Load(reader); });
            }
            catch (Exception ex) { view.SetStatus("XML: " + ex.Message); }
            finally { _xmlParsing.Remove(view); }
            if (view.IsDisposed) return;
            var current = ReferenceEquals(view, _view);
            if (generation != view.LoadGeneration)
            {
                // The tab loaded another plan meanwhile: its own parse was refused while this one ran
                if (current && IsShown(XmlPanel)) _ = ShowXmlAsync();
                return;
            }
            if (root == null) return;
            view.XmlRoot = root;
            view.RestoreStatus();
            if (!current) return; // Another tab is shown now: the tree waits on its plan
            if (IsShown(XmlPanel)) ShowXmlTree(view);
            else _dirty.Add(XmlPanel);
        }

        private void ShowXmlTree(PlanView view)
        {
            if (!ReferenceEquals(_xmlShownRoot, view.XmlRoot)) { Xml.LoadXml(view.XmlRoot); _xmlShownRoot = view.XmlRoot; }
            ApplyXmlTarget(view);
        }

        private void ApplyXmlTarget(PlanView view)
        {
            if (view.XmlTargetStatement >= 0) Xml.SelectPlanNode(view.XmlTargetStatement, view.XmlTargetNode);
        }

        #endregion

        #region Properties panel

        // Properties of the operator the panels point at (PlanView.XmlTargetNode), or of its statement, as SSMS lists
        // them (PlanProperties), from the model
        private void ShowProperties()
        {
            var view = _view;
            var index = view == null ? -1 : view.XmlTargetStatement >= 0 ? view.XmlTargetStatement : view.Selected?.Index ?? -1;
            _propertiesStatement = null;
            if (index < 0) { Properties.SelectedObject = null; return; }
            var st = view.StatementAt(index);
            var nodeId = view.XmlTargetStatement >= 0 ? view.XmlTargetNode : null;
            if (nodeId == null) _propertiesStatement = st;
            var rows = nodeId == null ? PlanProperties.OfStatement(st) : PlanProperties.OfOperator(st?.Operator(nodeId.Value));
            // Rows come in groups (Common, Actual, ... or Statement, Actual, Estimated, ...) shown as headers
            Properties.OptionsView.ShowRootCategories = rows.Any(r => r.Category != null);
            Properties.SelectedObject = new PlanPropertyBag(rows);
        }

        // The statement whose rows the panel shows; null for an operator's
        private PlanStatement _propertiesStatement;

        // Statement's text over its Statement row, coloured as T-SQL as in the Statements grid, instead of the grid's
        // plain hint
        private void OnPropertiesTip(object sender, DevExpress.Utils.ToolTipControllerGetActiveObjectInfoEventArgs e)
        {
            if (!ReferenceEquals(e.SelectedControl, Properties) || string.IsNullOrEmpty(_propertiesStatement?.StatementText)) return;
            var hit = Properties.CalcHitInfo(e.ControlMousePosition);
            var row = hit.Row == null ? null : PlanPropertyBag.Of(Properties.GetPropertyDescriptor(hit.Row));
            if (hit.HitInfoType != HitInfoTypeEnum.ValueCell || row == null || row.Category != "Statement" || row.Name != "Statement") return;
            e.Info = GridTooltips.Markup(_propertiesStatement, SyntaxHighlighter.ToTooltipMarkup(_propertiesStatement.StatementText), Properties);
        }

        private static readonly Color MarkText = Theme.TipMarkText.ToColor();

        // Row whose value a warning rests on: its name in the mark's red, also when marked rows are inside it, so the
        // mark shows while it is closed (its value: OnPropertyValueDraw)
        private void OnPropertyHeaderDraw(object sender, CustomDrawRowHeaderCellEventArgs e)
        {
            if (PlanPropertyBag.Of(Properties.GetPropertyDescriptor(e.Row))?.Marked == true) e.Appearance.ForeColor = MarkText;
        }

        // Value a warning rests on in the mark's red, like its name. With a share: a bar under it as long as the share (ShareBar)
        private void OnPropertyValueDraw(object sender, CustomDrawRowValueCellEventArgs e)
        {
            var row = PlanPropertyBag.Of(Properties.GetPropertyDescriptor(e.Row));
            if (row == null) return;
            if (row.Marked) e.Appearance.ForeColor = MarkText;
            if (row.Share == null || !ShareBar.Has(row.ShareKind)) return;
            ShareBar.Draw(e.Graphics, e.Bounds, e.Appearance.BackColor, row.Share.Value, row.ShareKind);
            e.Appearance.BackColor = Color.Transparent; // The cell's own drawing writes the text over the bar
            e.DefaultDraw();
            e.Handled = true;
        }

        #endregion

        #region Statement text: the selected operator's place in the query

        // Marks where op shows in the statement text (QueryTextAnchor: table reference, conditions, ORDER BY / GROUP BY
        // / TOP) and scrolls the first mark into view; null clears. The text may be stale (filled when its panel is
        // shown): the operator is remembered with the plan and marked when it arrives (FillStatementText)
        private void ShowInText(PlanOperator op)
        {
            if (_view == null) return;
            _view.TextOperator = op;
            if (_dirty.Contains(TextPanel)) return;
            ApplyTextMarks();
        }

        private void ApplyTextMarks()
        {
            var box = StatementText;
            if (box.IsDisposed || box.TextLength == 0) return;
            var selStart = box.SelectionStart;
            var selLength = box.SelectionLength;
            NativeControl.WithoutRedraw(box, () =>
            {
                foreach (var m in _textMarks)
                {
                    if (m.Key + m.Value > box.TextLength) continue;
                    box.Select(m.Key, m.Value);
                    box.SelectionBackColor = box.BackColor;
                }
                _textMarks.Clear();
                var op = _view?.TextOperator;
                if (op != null && ReferenceEquals(op.Statement, _view.Selected))
                {
                    // The anchors are searched in the box's own text (as written or formatted), so the offsets are the box's; the tokenizer skips comments
                    foreach (var a in QueryTextAnchor.Find(op, box.Text).OrderBy(a => a.Kind == AnchorKind.Column || a.Kind == AnchorKind.IndexHint ? 1 : 0))
                    {
                        box.Select(a.Start, a.Length);
                        box.SelectionBackColor = a.Kind == AnchorKind.Column ? ColumnMarkColor : a.Kind == AnchorKind.IndexHint ? IndexHintMarkColor : TextMarkColor;
                        _textMarks.Add(new KeyValuePair<int, int>(a.Start, a.Length));
                    }
                }
                if (_textMarks.Count > 0)
                {
                    var first = _textMarks.OrderBy(m => m.Key).First();
                    box.Select(first.Key, 0);
                    box.ScrollToCaret();
                }
                else box.Select(Math.Min(selStart, box.TextLength), Math.Min(selLength, Math.Max(0, box.TextLength - selStart)));
            });
        }

        private void FillStatementText(PlanStatement s)
        {
            if (s == null) { StatementText.Clear(); _textMarks.Clear(); return; }
            // The query alone (the user's call): figures, waits and parameters that used to head the text are in the
            // diagram header, the Statements grid and the Waits / Parameters panels
            var text = (s.StatementText ?? "").Replace("\r\n", "\n").Replace("\n", "\r\n");
            SyntaxHighlighter.SetText(StatementText, _formatSql ? SqlFormatter.Format(text) : text, SyntaxLanguage.Sql); // As written, or broken into clauses (FormatSql)
            _textMarks.Clear(); // The text is new: nothing painted yet
            if (_view?.TextOperator != null) ApplyTextMarks(); // The selected operator's place in the text that just arrived (also after Format SQL)
        }

        // Format SQL (Statement text's header button, remembered by the window): every statement's text broken into
        // clauses; off, as the plan has it. The text shown follows at once
        public bool FormatSql
        {
            get => _formatSql;
            set
            {
                if (_formatSql == value) return;
                _formatSql = value;
                if (_view?.Selected is PlanStatement st && !_dirty.Contains(TextPanel)) FillStatementText(st);
            }
        }
        private bool _formatSql;

        #endregion

        #region Missing indexes and copying

        private void FillMissingIndexes(PlanStatement st)
        {
            if (st == null) { Missing.Clear(); return; }
            var sb = new StringBuilder();
            foreach (var m in st.MissingIndexes.OrderByDescending(m => m.Impact))
            {
                sb.AppendFormat(CultureInfo.InvariantCulture, "-- Statement {0}, estimated impact {1:0.##}%", m.StatementId, m.Impact).AppendLine();
                sb.AppendLine(m.CreateStatement.Replace("\n", "\r\n"));
                sb.AppendLine();
            }
            SyntaxHighlighter.SetText(Missing, sb.Length == 0 ? "-- No missing index suggestions for this statement." : sb.ToString(), SyntaxLanguage.Sql);
        }

        // Copies text to the clipboard; a busy clipboard is reported in the plan's status line
        public void CopyText(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            try { Clipboard.SetText(text); }
            catch (System.Runtime.InteropServices.ExternalException) { _view?.SetStatus("The clipboard is busy; try again"); }
        }

        #endregion
    }
}
