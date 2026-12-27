using DevExpress.XtraEditors;
using ExecutionPlan.Core;
using ExecutionPlan.Core.Diagram;
using ExecutionPlan.Render;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ExecutionPlan.Viewer
{
    // One open plan, the document of its tab: the diagram and what belongs to this plan alone (model, selected
    // statement, compressed source, parsed XML while in use), loading and the actions on it
    // Grids and text boxes around it are the window's panels (PlanPanels), shared by every tab: they show the active
    // document and come back to its state. A server's plan tab is one too (ServerPlanView)
    public partial class PlanView : UserControl, IPlanDiagram, IDiagramTab
    {
        #region Fields

        private readonly UserSettings _settings;
        // Drawn by the application itself (GDI+ and DirectWrite, no browser), created when the tab is first shown
        // (EnsureDiagramAsync)
        private DiagramView _diagram;
        // The diagram's content per key ("all" or a statement), laid out once on a worker thread; cleared per plan
        private readonly Dictionary<object, DiagramContent> _diagramCache = new Dictionary<object, DiagramContent>();
        private double _zoomFactor = 1.0;

        // Statement chosen in the Statements panel; the diagram and every other panel show only it
        private PlanStatement _selected;
        // Incremented per load so a slow parse that finished late cannot overwrite a newer plan
        private int _loadGeneration;
        // True while a click in the diagram is mirrored into the panels: their selection comes back as a highlight and
        // must not scroll the diagram
        private bool _selectionFromDiagram;
        private int _lastSelectTicks = int.MinValue / 2;
        private bool _renderPending;
        private bool _showAll;
        // What the diagram currently shows ("all" or the statement object); null after a new plan is loaded
        private object _diagramContent;
        // Incremented per render request so a layout that finishes late does not overtake a newer selection
        private int _renderSequence;
        // Plan's source, gzip-compressed (a file byte for byte, a text as UTF-8; a 24 MB plan is about 2 MB), for the
        // XML panel, Save As and Anonymize. As a string it would be the biggest object of the process (48 MB as UTF-16)
        // for what is rarely used; inflating it takes tens of milliseconds on a worker. The XML tree (larger than
        // the model) is not kept either
        // Packed while the plan is parsed and not waited for: the plan is on screen as soon as it is parsed. What wants
        // the source awaits it, and tells of a packing that failed (the file gone meanwhile)
        private Task<byte[]> _source;
        private long _sourceLength; // Size of the original source, bytes (file) or characters (text), for the "big plan" thresholds

        // The XML tree (1.6 to 4 times the model) is dropped when the XML panel has not shown this plan for
        // XmlReleaseAfterSeconds; the next look parses the source again (0.4 s for 24 MB)
        private readonly IdleClock _xmlIdle = new IdleClock();

        // How long something kept for a panel has been out of use: let go once that is long enough
        private sealed class IdleClock
        {
            private DateTime? _since;

            // True when it has been out of use for seconds (0: never); in use starts the count again
            public bool Expired(bool inUse, int seconds, DateTime now)
            {
                if (inUse) { _since = null; return false; }
                if (seconds <= 0) return false;
                if (_since == null) { _since = now; return false; }
                return (now - _since.Value).TotalSeconds >= seconds;
            }

            public void Reset() => _since = null;
        }

        #endregion

        #region The plan and its figures

        public PlanDocument Plan { get; private set; }
        public bool HasPlan => Plan != null;
        public bool IsLoading { get; private set; }
        // Tab caption: file name, "Plan N" (dropped text), "ClipboardPlan N", "AnonymizedPlan N", "Plan N (server / db)" (kept), "server / db" (server plan), "server / db, db" (execution stats) or "(empty)"
        public string Title { get; protected set; } = "(empty)";
        // Connection the plan's objects are read over (the Indexes panel): a server tab's own, or the one chosen with
        // the Statements panel's Connect; null until then. Origin names it ("server / database", or the server alone),
        // CommandTimeout is the dialog's, in seconds, for every query over it
        public string ConnectionString { get; private set; }
        public string Origin { get; private set; }
        public int CommandTimeout { get; private set; }

        public void UseConnection(string connectionString, string server, string database, int commandTimeout)
        {
            ConnectionString = connectionString;
            CommandTimeout = commandTimeout;
            Origin = string.IsNullOrEmpty(database) ? server : server + " / " + database;
            IndexesRead = null;
        }

        // What the Indexes panel's Refresh read over the connection (null: nothing yet), and whether it is reading now
        public IndexesRead IndexesRead { get; set; }
        public bool ReadingIndexes { get; set; }

        // The file the plan came from (or is loading from), or null for clipboard / server / dropped text
        public string FilePath { get; private set; }
        // A passing message for the status bar ("Parsing ...", "Exporting ..."); "" when nothing is going on
        public string StatusText { get; private set; } = "";
        // How long the plan took to open: parsed, and its first diagram drawn (the rest from the start of the load);
        // null until that is on screen. On the status bar's left
        public long? OpenMs { get; private set; }
        public long? ParseMs { get; private set; }
        public long? RenderMs => OpenMs - ParseMs;
        // Steps behind those times (the status bar's tooltips), set once the first diagram is on screen: until then the previous plan's times keep their steps
        public LoadSteps Steps { get; private set; }

        // When each step of a load ended, in ms from its start. Parse and packing run in parallel once a parse slot is taken; the plan does not wait for the packing
        public sealed class LoadSteps
        {
            public long SlotTaken; // A parse slot (ParseGate) taken: the parse and the packing start
            public long Parsed, Prepared; // The XML parsed; the totals and the Statements rows built (worker)
            public long Handed; // The plan on the UI thread (ParseMs)
            public long PackMs = -1; // How long the source took to compress (worker); -1 while it still packs
            public long LayoutStart = -1, LayoutEnd = -1; // The first diagram laid out, its text measured (worker)
            public long ShowStart = -1; // The UI thread sets it and draws it, until OpenMs
        }
        // The size of the plan's source: bytes of the file, characters of a pasted or fetched text
        public long SourceLength => _sourceLength;
        // Managed memory the tab holds for its plan (ModelSize), in all and by part: model, compressed source, diagrams,
        // Statements rows, XML tree while kept; null until counted. Counted again on a worker when one comes or goes
        public long? MemoryBytes { get; private set; }
        public (string Part, long Bytes)[] MemoryParts { get; private set; }
        // Runs from the start of a load to its first diagram, steps noted as they end; null once that is shown
        private Stopwatch _loadClock;
        private LoadSteps _loadSteps;
        private bool _measuring, _measureAgain;
        // Size of each part of this plan, counted once: none changes after it is made, so a new diagram is counted
        // alone, not the model again
        private readonly Dictionary<object, long> _partBytes = new Dictionary<object, long>(ModelSize.ByReference.Instance);
        // Completes when the plan being loaded has its first diagram on screen (or failed): the curtain of a tab switch
        // waits for it, so the empty tab is not painted first. A superseding load takes the waiters over
        private TaskCompletionSource<bool> _opened = new TaskCompletionSource<bool>();
        public Task Opened => _opened.Task;

        #endregion

        #region What the panels keep per plan

        // The statement the panels and the diagram show; null before a plan is loaded
        public PlanStatement Selected => _selected;
        // The Statements panel's rows, built on the worker thread while the plan loaded (see PrepareStatementRows)
        public object StatementRows { get; private set; }
        // Builds the Statements rows off the UI thread (the grid hands its PrepareRows over; thread-safe)
        public Func<IEnumerable<PlanStatement>, object> PrepareStatementRows { get; set; }
        // The plan's XML tree, parsed from the source for the XML panel; null until then and after it was released
        public XmlTree XmlRoot
        {
            get => _xmlRoot;
            set { if (ReferenceEquals(_xmlRoot, value)) return; _xmlRoot = value; MeasureMemorySoon(); }
        }
        private XmlTree _xmlRoot;
        // Where the XML and Properties panels point: the statement (Index, -1: nothing yet) and the operator (NodeId;
        // null: the statement itself)
        public int XmlTargetStatement { get; set; } = -1;
        public int? XmlTargetNode { get; set; }
        // Operator whose place is marked in the statement text (kept to mark it again when shown)
        public PlanOperator TextOperator { get; set; }
        // Set by the panels while the XML panel shows this plan's tree: the tree is not released meanwhile
        public bool XmlInView { get; set; }
        // The compressed source (XML panel, Save As, Anonymize), packed or still packing; null before a plan is loaded
        internal Task<byte[]> Source => _source;
        // Changes with every load: work started for one plan checks it before it applies its result
        internal int LoadGeneration => _loadGeneration;

        #endregion

        #region Events

        // Title, FilePath or StatusText changed
        public event Action<PlanView> StateChanged;
        // The diagram zoom factor changed (wheel, keyboard or host)
        public event Action<PlanView> ZoomChanged;
        // The plan saved to a file (SaveAs): its path, for the host's recent files
        public event Action<string> Saved;
        // The plan anonymized (Anonymize): its text, for the host to open as a new plan
        public event Action<string> Anonymized;
        // A new plan was loaded (before its first statement is selected) or cleared (ClearPlan): the panels take its statements
        public event Action<PlanView> PlanLoaded;
        // Another statement was selected (Statements panel, a diagram click, a new plan; none: the plan cleared)
        public event Action<PlanView> StatementChanged;
        // The selected statement is on screen in the diagram: the panels fill now (the diagram comes first)
        public event Action<PlanView> StatementShown;
        // An operator was clicked in the diagram: (statement, node id); the panels select it
        public event Action<PlanView, PlanStatement, int> NodeClicked;
        // The XML tree was released (XmlRoot is null again)
        public event Action<PlanView> XmlReleased;
        // A right click on the diagram, at this screen point: the window shows its diagram menu (MainForm._diagramMenu)
        public event Action<PlanView, System.Drawing.Point> DiagramMenuRequested;
        // The diagram painted a frame (FrameTimes)
        public event Action<PlanView> FramePainted;
        // How long the diagram's last frames took to paint, in ms, the newest last; empty before the first
        public double[] FrameTimes => _diagram?.FrameTimes ?? new double[0];
        public long FramesPainted => _diagram?.FramesPainted ?? 0;

        #endregion

        #region Setup

        // For the designer; the application gives every view the settings it shares
        public PlanView() : this(null) { }

        public PlanView(UserSettings settings)
        {
            InitializeComponent();
            _settings = settings ?? new UserSettings();
            _costMode = DiagramCostMode.Normalize(_settings.Get("costMode", DiagramCostMode.Cost)); // The last choice, estimated cost the first time
            _arrowMode = DiagramArrowMode.Normalize(_settings.Get("arrowMode", DiagramArrowMode.ActualRows)); // The same, the actual rows
            _cumulativeCosts = _settings.GetBool(CumulativeCostsKey, false);
            Dock = DockStyle.Fill;
            Heaviest = new HeaviestSteps(
                () => Plan == null || _selected == null ? null : _showAll ? Plan.Statements : (IEnumerable<PlanStatement>)new[] { _selected },
                () => _diagram, op => SelectAsClicked(op.Statement, op.NodeId));
            _xmlReleaseTimer.Start();
        }

        #endregion

        #region Designer events

        private void OnXmlReleaseTimerTick(object sender, EventArgs e)
        {
            ReleaseXmlTreeIfIdle();
        }
        private void OnSelectTimerTick(object sender, EventArgs e) { _selectTimer.Stop(); if (!IsDisposed) _ = ShowSelectedAsync(); }

        #endregion

        #region Host API (MainForm)

        // Diagram mode: whole plan (true) or the selected statement only
        public bool ShowAll
        {
            get => _showAll;
            set
            {
                if (_showAll == value) return;
                _showAll = value;
                Heaviest.Forget(); // Other operators shown: "Heaviest by ..." starts again
                ShowAllChanged?.Invoke(this);
                _ = RenderCurrentAsync();
            }
        }

        // The diagram switched between the whole plan and the selected statement (the panels that follow it refill)
        public event Action<PlanView> ShowAllChanged;

        private string _costMode;

        // What the percentage above every operator is a share of: estimated cost (default), or the operator's own duration,
        // CPU or I/O (DiagramCostMode). A new tab starts with the last choice (settings "costMode"); the host sets every tab
        public string CostMode
        {
            get => _costMode;
            set
            {
                var mode = DiagramCostMode.Normalize(value);
                if (mode == _costMode) return;
                _costMode = mode;
                if (_diagram != null) _diagram.CostMode = mode; // Relabels in place, no new layout
            }
        }

        private string _arrowMode;

        // What the arrows of an actual plan carry (DiagramArrowMode): actual rows (default) or estimated. A new tab
        // starts with the last choice (settings "arrowMode"); the host sets every tab
        public string ArrowMode
        {
            get => _arrowMode;
            set
            {
                var mode = DiagramArrowMode.Normalize(value);
                if (mode == _arrowMode) return;
                _arrowMode = mode;
                if (_diagram != null) _diagram.ArrowMode = mode; // The shown statements laid out anew, the cached ones when shown
            }
        }

        // The settings key of Show Cumulative Costs (the host keeps it)
        public const string CumulativeCostsKey = "cumulativeCosts";

        private bool _cumulativeCosts;

        // Show Cumulative Costs: the percentages with the inputs'. A new tab starts with the last choice; the host sets every tab
        public bool CumulativeCosts
        {
            get => _cumulativeCosts;
            set
            {
                _cumulativeCosts = value;
                if (_diagram != null) _diagram.CumulativeCosts = value;
            }
        }

        // Diagram zoom; kept here for a diagram not created yet
        public double ZoomFactor => _zoomFactor;

        #endregion

        #region The diagram's menu (the window's: MainForm._diagramMenu)

        // No plan yet counts as actual: the menu offers everything until one comes
        public bool IsActual => Plan == null || Plan.IsActual;

        public void CollapseAllJoins() => _diagram?.CollapseAllJoins();
        public void CompactPlan() => _diagram?.CompactPlan();
        public void ExpandAll() => _diagram?.ExpandAll();

        // "Heaviest by ..." steps through the operators the diagram shows, each selected everywhere as a click would.
        // Forgotten when another operator is selected or other statements are shown
        public HeaviestSteps Heaviest { get; }

        // Goes to an operator picked for its figure of kind ("Heaviest by ...", a Heavy Operators tile): selected
        // everywhere as a click would, scrolled into view, unfolded and flashed in the kind's colour
        public void GoToOperator(PlanOperator op, ShareKind kind)
        {
            if (op == null) return;
            SelectAsClicked(op.Statement, op.NodeId); // The diagram scrolls once below
            _diagram?.Highlight(op.Statement.Index, op.NodeId, scroll: true, flash: kind);
        }

        // Selects an operator everywhere as a click in the diagram does: steps forgotten unless it is the last step's;
        // the panels' selection, echoed back as a highlight, does not scroll the diagram
        private void SelectAsClicked(PlanStatement st, int nodeId)
        {
            Heaviest.ForgetUnless(st.Index, nodeId);
            _selectionFromDiagram = true;
            try { NodeClicked?.Invoke(this, st, nodeId); }
            finally { _selectionFromDiagram = false; }
        }

        public void SetZoom(double factor)
        {
            _zoomFactor = Math.Max(0.1, Math.Min(5.0, factor));
            if (_diagram != null) _diagram.ZoomFactor = _zoomFactor;
            ZoomChanged?.Invoke(this);
        }

        #endregion

        #region The diagram

        // Creates the diagram if the view has none (the tab is shown) and shows the current statement in it
        public async Task EnsureDiagramAsync()
        {
            if (_diagram == null)
            {
                _diagram = new DiagramView { Dock = DockStyle.Fill, CostMode = _costMode, ArrowMode = _arrowMode, CumulativeCosts = _cumulativeCosts };
                _diagram.ZoomFactor = _zoomFactor;
                _diagram.NodeClicked += (statementIndex, nodeId) =>
                {
                    var st = StatementAt(statementIndex);
                    if (st != null) SelectAsClicked(st, nodeId);
                };
                _diagram.MenuRequested += screen => DiagramMenuRequested?.Invoke(this, screen);
                _diagram.ZoomChanged += () => { _zoomFactor = _diagram.ZoomFactor; ZoomChanged?.Invoke(this); };
                _diagram.FramePainted += () => FramePainted?.Invoke(this);
                Controls.Add(_diagram);
                _diagramContent = null;
            }
            if (_renderPending || (_diagramContent == null && HasPlan))
            {
                _renderPending = false;
                _loadClock?.Start(); // Stopped while the tab was hidden (RenderCurrentAsync)
                await RenderCurrentAsync();
            }
        }

        // The designer's components (the timers) with the view; the base class disposes the diagram
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _selectTimer.Stop();
                _renderPending = false;
                components?.Dispose();
            }
            base.Dispose(disposing);
        }

        // Selects st: the panels are told at once (StatementChanged), the diagram follows, then the panels fill
        // (StatementShown). Within 300 ms of the previous selection (keys held down) it waits 120 ms, so only the
        // statement the user stops on is laid out
        public void SelectStatement(PlanStatement st)
        {
            if (st == null || ReferenceEquals(_selected, st)) return;
            _selected = st;
            Heaviest.ForgetUnless(st.Index); // A step to another statement's operator selects it
            XmlTargetStatement = st.Index;
            XmlTargetNode = null;
            StatementChanged?.Invoke(this);

            var now = Environment.TickCount;
            var rapid = now - _lastSelectTicks < 300;
            _lastSelectTicks = now;
            _selectTimer.Stop();
            if (rapid) _selectTimer.Start();
            else _ = ShowSelectedAsync();
        }

        // Order of appearance: the Statements panel is already current, the diagram comes next, then the other panels
        private async Task ShowSelectedAsync()
        {
            await RenderCurrentAsync();
            if (IsDisposed) return;
            StatementShown?.Invoke(this);
        }

        // Seconds the parsed XML tree is kept while not shown (xml.releaseTreeAfterSec in the settings file, no UI): a
        // large plan's tree takes as much as its file, the panel parses it again. 0 keeps it; 60 by default
        private static int XmlReleaseAfterSeconds(UserSettings settings) => Math.Max(0, Math.Min(86400, settings.GetInt("xml.releaseTreeAfterSec", 60)));

        // Every 15 s: drops the XML tree when the XML panel has not shown it for long enough. 0 disables
        private void ReleaseXmlTreeIfIdle()
        {
            if (XmlRoot == null) { _xmlIdle.Reset(); return; }
            if (!_xmlIdle.Expired(XmlInView, XmlReleaseAfterSeconds(_settings), DateTime.UtcNow)) return;

            XmlRoot = null;
            _xmlIdle.Reset();
            XmlReleased?.Invoke(this); // The XML panel lets go of it too, if it still holds it
            if (_sourceLength > 4 * 1024 * 1024) CollectSoon(); // The tree is big garbage in one go; do not wait for gen2 pressure
        }

        #endregion

        #region Diagram content

        // The plan's statement with this Index (the diagram's and the XML's key for it); null when there is none
        public PlanStatement StatementAt(int index) => index >= 0 && index < (Plan?.Statements.Count ?? 0) ? Plan.Statements[index] : null;

        // Brings the diagram in line with the mode and statement: lays out the selected statement ("All statements":
        // the whole plan once, then only scrolls). Built on a worker (DirectWrite widths) and kept per content; a newer
        // selection or plan wins
        private async Task RenderCurrentAsync()
        {
            var st = _selected;
            var plan = Plan;
            if (plan == null || st == null) return;
            var showAll = _showAll;
            object wanted = showAll ? "all" : (object)st;
            if (_diagram == null)
            {
                // No diagram yet (tab never shown): built when it is. The load's clock waits too, the time the tab
                // stays hidden is not the plan's
                _renderPending = true;
                _loadClock?.Stop();
                return;
            }
            var sequence = ++_renderSequence; // Before the check: a layout under way is dropped when the one shown is wanted again
            if (Equals(_diagramContent, wanted))
            {
                // Whole plan is on screen: only bring the statement into view, but not when the user clicked in it: that node is where they look
                if (showAll && !_selectionFromDiagram) _diagram.ScrollToStatement(st.Index);
                return;
            }
            if (!_diagramCache.TryGetValue(wanted, out var content))
            {
                var arrowMode = _arrowMode;
                var loadClock = _loadClock; // The first diagram of a load: its layout is one of the load's steps
                var steps = _loadSteps;
                if (loadClock != null) steps.LayoutStart = loadClock.ElapsedMilliseconds;
                content = await Task.Run(() =>
                {
                    using (var measurer = new DiagramTextMeasurer())
                    {
                        var built = DiagramContent.Build(showAll ? plan.Statements : (IEnumerable<PlanStatement>)new[] { st }, measurer, arrowMode);
                        if (loadClock != null) steps.LayoutEnd = loadClock.ElapsedMilliseconds;
                        return built;
                    }
                });
                if (sequence != _renderSequence || !ReferenceEquals(plan, Plan) || _diagram == null) return;
                // Sixteen layouts kept at most, then all let go
                if (_diagramCache.Count >= 16) _diagramCache.Clear();
                _diagramCache[wanted] = content;
                MeasureMemorySoon();
            }
            if (_loadClock != null) _loadSteps.ShowStart = _loadClock.ElapsedMilliseconds;
            _diagram.Content = content;
            _diagramContent = wanted;
            if (showAll) _diagram.ScrollToStatement(st.Index);
            StartupTrace.Mark("diagram shown");
            if (_loadClock != null) ShowOpenedIn();
        }

        // The plan's first diagram is on screen: drawn now, then the times from the start of the load in the status bar
        private void ShowOpenedIn()
        {
            _diagram.Update();
            OpenMs = _loadClock.ElapsedMilliseconds;
            Steps = _loadSteps;
            ParseMs = Steps.Handed;
            _loadClock = null;
            _loadSteps = null;
            StateChanged?.Invoke(this);
            _opened.TrySetResult(true);
            if (StartupTrace.Enabled) Program.Trace("load  " + Title + "  opened in " + DiagramText.Ms(OpenMs) + ": parsed " + DiagramText.Ms(ParseMs) + ", diagram " + DiagramText.Ms(RenderMs));
            MeasureMemorySoon();
        }

        // Counts the tab's memory (MemoryBytes) on a worker once the plan is on screen; a change meanwhile has it count
        // once more. The UI thread lists what to walk, and parts are only replaced, never changed: just those not
        // counted yet are walked (_partBytes)
        private async void MeasureMemorySoon()
        {
            if (Plan == null || _loadClock != null) return; // Counted when the plan is on screen
            if (_measuring) { _measureAgain = true; return; }
            _measuring = true;
            try
            {
                do
                {
                    _measureAgain = false;
                    var generation = _loadGeneration;
                    object plan = Plan, source = _source?.Status == TaskStatus.RanToCompletion ? _source.Result : null, rows = StatementRows, xml = _xmlRoot;
                    var diagrams = _diagramCache.Values.ToArray();
                    var held = new[] { plan, source, rows, xml }.Concat(diagrams).Where(p => p != null).ToArray();
                    var fresh = held.Where(p => !_partBytes.ContainsKey(p)).ToArray();
                    // What the diagrams and the rows share with the model (its statements and operators) is the model's
                    var counted = await Task.Run(() => fresh.Select(p => ModelSize.Of(p, besideModel: p != plan)).ToArray());
                    if (IsDisposed) return;
                    if (generation != _loadGeneration) continue;
                    for (var i = 0; i < fresh.Length; i++) _partBytes[fresh[i]] = counted[i];
                    foreach (var gone in _partBytes.Keys.Except(held, ModelSize.ByReference.Instance).ToArray()) _partBytes.Remove(gone);
                    long Bytes(object part) => part != null && _partBytes.TryGetValue(part, out var b) ? b : 0;
                    MemoryParts = new[] { ("Plan model", Bytes(plan)), ("Compressed source", Bytes(source)), ("Diagram layouts", diagrams.Sum(Bytes)), ("Statements rows", Bytes(rows)), ("XML tree", Bytes(xml)) };
                    MemoryBytes = MemoryParts.Sum(p => p.Bytes);
                    StateChanged?.Invoke(this);
                    if (StartupTrace.Enabled) Program.Trace("memory  " + Title + "  " + Figures.Bytes(MemoryBytes.Value));
                }
                while (_measureAgain && !IsDisposed);
            }
            finally { _measuring = false; }
        }

        // Selects an operator in the diagram, scrolls to it unless the selection came from a click there, and flashes
        // it in the colour of flash (cost's amber; reads' green for the Reads grid)
        public void Highlight(PlanStatement st, int nodeId, ShareKind flash = ShareKind.Cost)
        {
            Heaviest.ForgetUnless(st?.Index ?? -1, nodeId);
            if (_diagram != null && st != null) _diagram.Highlight(st.Index, nodeId, scroll: !_selectionFromDiagram, flash: flash);
        }

        public void ScrollToStatement(PlanStatement st)
        {
            if (_diagram != null && st != null) _diagram.ScrollToStatement(st.Index);
        }

        #endregion

        #region Loading a plan

        // Opens a plan file, parsed from its stream and compressed from its bytes: never one string (48 MB as UTF-16
        // for a 24 MB plan, and a large-object-heap segment the GC would keep committed long after)
        public async Task<bool> LoadFileAsync(string path)
        {
            long length;
            IsLoading = true;
            // Name and path at once: the tab, the tabs list and the Overview show it while it loads, and the same file
            // opened meanwhile is this tab (MainForm.PageOfFile)
            FilePath = path;
            Title = Path.GetFileName(path);
            StateChanged?.Invoke(this);
            try
            {
                length = await Task.Run(() => // A share that does not answer holds a worker, not the window
                {
                    var file = new FileInfo(path);
                    if (!file.Exists && Directory.Exists(path)) throw new IOException(path + "\n\nThis is a folder. Open the plan files in it.");
                    return file.Length;
                });
            }
            catch (Exception ex)
            {
                IsLoading = false;
                _opened.TrySetResult(false);
                StateChanged?.Invoke(this); // Not loading any more: the Overview's row, a compare waiting for it (MainForm.LoadedView)
                XtraMessageBox.Show(this, ex.Message, "Cannot open file", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
            // Command line's plan has been parsing since the process started (PlanPreload): its result is taken
            return PlanPreload.Take(path, out var preParse, out var prePack)
                ? await LoadCoreAsync(Path.GetFileName(path), path, length, () => preParse.GetAwaiter().GetResult(), () => prePack.GetAwaiter().GetResult())
                : await LoadCoreAsync(Path.GetFileName(path), path, length,
                    () => { using (var reader = new StreamReader(path, new UTF8Encoding(false), true, 1 << 16)) return PlanParser.Parse(reader); },
                    () => CompressedText.CompressFile(path));
        }

        // Parses plan text (clipboard, dropped, server) on a worker, then shows it. path: the file it came from, or null
        public Task<bool> LoadPlanAsync(string xml, string title, string path) =>
            LoadCoreAsync(title, path, xml?.Length ?? 0, () => PlanParser.Parse(xml), () => CompressedText.Compress(xml));

        // A plan another tab has packed (Keep plan): parsed from the compressed source, which this tab takes as is, so
        // the text is never one string nor packed again. length: size of the text
        public Task<bool> LoadPackedAsync(byte[] packed, long length, string title) =>
            LoadCoreAsync(title, null, length, () => { using (var reader = CompressedText.OpenText(packed)) return PlanParser.Parse(reader); }, () => packed);

        // Load pipeline: parse and pack run in parallel on workers, totals and Statements rows are built there too; the
        // UI thread only assigns them and shows the first statement, without waiting for the packing (Source)
        // length: size of the source (bytes or characters) for the "big plan" thresholds. ParseGate and PackGate limit
        // how many are parsed and packed at a time over all tabs
        private async Task<bool> LoadCoreAsync(string title, string path, long length, Func<PlanDocument> parse, Func<byte[]> pack)
        {
            var generation = ++_loadGeneration;
            var clock = Stopwatch.StartNew();
            _loadClock = null;
            // Previous plan's times and memory stay in the status bar until replaced (ShowOpenedIn, MeasureMemorySoon):
            // cleared here, their labels went and came back and the bar flickered
            _partBytes.Clear(); // The previous plan's parts: not kept alive until the next count
            var steps = new LoadSteps();
            // A new task only once the last one is done: a new tab's curtain waits from the moment IsLoading is set
            // (LoadFileAsync). Completed here, it lifted at once and the empty tab was painted on the UI thread before
            // the parse could start (~100 ms on the first plan, ~30 on the next)
            if (_opened.Task.IsCompleted) _opened = new TaskCompletionSource<bool>();
            IsLoading = true;
            UseWaitCursor = true;
            SetStatus("Parsing " + title + "...");
            var prepareRows = PrepareStatementRows;

            PlanDocument plan;
            object statementRows;
            Task<byte[]> packing = null;
            try
            {
                await ParseGate.WaitAsync();
                steps.SlotTaken = clock.ElapsedMilliseconds;
                packing = PackAsync(pack, steps);
                var parsing = Task.Run(() =>
                {
                    PlanDocument parsed;
                    try { parsed = parse(); } // The tree is rebuilt from the compressed source only for the XML panel
                    catch (FormatException ex) { throw new PlanFormatException(ex); } // The document's fault (the parser's only contract exception); anything else is a defect
                    steps.Parsed = clock.ElapsedMilliseconds;
                    // What the UI needs right after parsing is computed here too, so the UI thread only assigns it: the
                    // totals (status bar) and the Statements rows
                    _ = parsed.Totals; // Computed once, here: the status bar reads them on the UI thread
                    var rows = prepareRows?.Invoke(parsed.Statements);
                    steps.Prepared = clock.ElapsedMilliseconds;
                    return new { Plan = parsed, Rows = rows };
                });
                // Slot is given back once the plan is parsed: the next parse need not wait for this one's packing
                _ = parsing.ContinueWith(t => { _ = t.Exception; ParseGate.Release(); }, TaskScheduler.Default);
                var loaded = await parsing;
                plan = loaded.Plan;
                statementRows = loaded.Rows;
            }
            catch (Exception ex)
            {
                if (generation != _loadGeneration || IsDisposed) return false; // Superseded by a newer load, or the tab is gone
                IsLoading = false;
                UseWaitCursor = false;
                _opened.TrySetResult(false);
                SetStatus("");
                StateChanged?.Invoke(this); // Not loading any more, as LoadFileAsync's
                if (ex is PlanFormatException bad)
                    XtraMessageBox.Show(this, bad.InnerException.Message, "Cannot parse plan", MessageBoxButtons.OK, MessageBoxIcon.Error);
                else if (ex is IOException || ex is UnauthorizedAccessException)
                    XtraMessageBox.Show(this, ex.Message, "Cannot open file", MessageBoxButtons.OK, MessageBoxIcon.Error);
                else
                    // Defect of the viewer (crash on a valid plan, row building) or the machine (out of memory), not the file
                    ErrorForm.ShowError(FindForm(), "The viewer could not load this plan: " + ex.GetType().Name + ": " + ex.Message
                        + "\n\nThe document looks like a showplan; this is a problem with Execution Plan Viewer (or with memory), not with the plan file.",
                        ex, "loading a plan");
                return false;
            }
            if (generation != _loadGeneration || IsDisposed) return false; // The tab was closed while parsing
            IsLoading = false;
            UseWaitCursor = false;

            steps.Handed = clock.ElapsedMilliseconds;
            _loadSteps = steps;
            _loadClock = clock; // Stopped when the first diagram is on screen (ShowOpenedIn)
            Hold(plan, statementRows, packing, length);
            _ = MeasureWhenPacked(packing);
            FilePath = path;
            Title = title;

            // Status bar shows the plan's figures (StatusFigures); panels and diagram follow the selected statement
            StatusText = "";
            StateChanged?.Invoke(this);

            // On screen in this order: Statements panel (rows built on the worker), diagram, the other panels
            PlanLoaded?.Invoke(this);
            SelectStatement(plan.Statements.FirstOrDefault());

            // What the load left behind (parser's buffers, a pasted plan's text: 48 MB for a 24 MB plan) is garbage
            // once the callers' async frames have completed, but the GC would leave it in gen2 for long: a collection
            // follows on big plans, off the UI thread
            if (length > 4 * 1024 * 1024) CollectSoon();
            return true;
        }

        // The tab holds plan (null: none) and what comes with it, nothing of the one before: statement, diagrams, XML
        // tree (parsed when the XML panel shows it), source
        private void Hold(PlanDocument plan, object statementRows, Task<byte[]> source, long length)
        {
            Plan = plan;
            StatementRows = statementRows;
            _selected = null;
            Heaviest.Forget();
            _diagramContent = null;
            _diagramCache.Clear();
            _renderSequence++;
            _renderPending = false;
            _source = source;
            _sourceLength = length;
            var hadXml = XmlRoot != null;
            XmlRoot = null;
            XmlTargetStatement = -1;
            XmlTargetNode = null;
            TextOperator = null;
            if (hadXml) XmlReleased?.Invoke(this);
        }

        // The tab without a plan, as a new one (an execution stats row whose plan is gone): diagram, panels and the
        // status bar's figures empty; a load under way is dropped
        public void ClearPlan()
        {
            if (Plan == null && !IsLoading) return;
            _loadGeneration++; // A load under way does not land after
            IsLoading = false;
            UseWaitCursor = false;
            _opened.TrySetResult(false);
            _loadClock = null;
            _loadSteps = null;
            Hold(null, null, null, 0);
            OpenMs = ParseMs = null;
            Steps = null;
            MemoryBytes = null;
            MemoryParts = null;
            _partBytes.Clear();
            if (_diagram != null) _diagram.Content = null;
            StateChanged?.Invoke(this);
            // The panels as for a new plan: the Statements panel empty, then the others (no statement: emptied)
            PlanLoaded?.Invoke(this);
            StatementChanged?.Invoke(this);
            StatementShown?.Invoke(this);
        }

        #endregion

        #region Packing and memory

        // Plans parsed at a time over all tabs: twenty 25 MB files dropped at once take 2.4 s either way, but five at a
        // time have the first on screen in 0.5 s instead of 1.5 s
        private static readonly SemaphoreSlim ParseGate = new SemaphoreSlim(5);

        // Sources packed at a time over all tabs. A gate of its own: packing outlasts the parse on big plans (21 MB: parsed
        // in 51 ms, packed in 119) and held the parse slot; now it neither holds back the next parses nor runs unbounded
        private static readonly SemaphoreSlim PackGate = new SemaphoreSlim(3);

        // Source packed on a worker once a slot is free. Timed from then by its own clock: the load's stops while the tab is hidden, the packing goes on
        private static Task<byte[]> PackAsync(Func<byte[]> pack, LoadSteps steps)
        {
            var packing = Task.Run(async () =>
            {
                await PackGate.WaitAsync().ConfigureAwait(false);
                try
                {
                    var packClock = Stopwatch.StartNew();
                    var packed = pack();
                    steps.PackMs = packClock.ElapsedMilliseconds;
                    return packed;
                }
                finally { PackGate.Release(); }
            });
            // Failure is told by what wants the source; a failed load wants none: no second report from the finalizer
            _ = packing.ContinueWith(t => { _ = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
            return packing;
        }

        // Memory counted again once the source is packed (maybe after the plan is on screen); a failed packing is told by what wants the source
        private async Task MeasureWhenPacked(Task<byte[]> packing)
        {
            try { await packing; }
            catch (Exception) { return; }
            if (!IsDisposed && ReferenceEquals(packing, _source)) MeasureMemorySoon();
        }

        // Full collection with LOH compaction in a second, on a worker. A method of its own on purpose: a lambda inside
        // LoadCoreAsync would share its closure and keep the 48 MB source text alive while waiting to collect it
        // The text lived on the large object heap: without CompactOnce its space would stay committed as free blocks.
        // Asked again meanwhile (Close All Tabs), it waits for the last one: one collection for all
        internal static void CollectSoon()
        {
            var asked = Interlocked.Increment(ref _collectAsked);
            _ = Task.Run(async () =>
            {
                await Task.Delay(1000);
                if (asked != Volatile.Read(ref _collectAsked)) return;
                GC.Collect();
                GC.WaitForPendingFinalizers(); // A closed tab's controls hold its plan until they are finalized
                System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
                GC.Collect();
            });
        }

        private static int _collectAsked;

        #endregion

        #region Status

        // Wraps a parser failure, so LoadCoreAsync tells a bad document from a failure of the viewer's own preparation
        private sealed class PlanFormatException : Exception
        {
            public PlanFormatException(Exception inner) : base(inner.Message, inner) { }
        }

        // The status line of this plan (the main window shows the active plan's)
        internal void SetStatus(string text)
        {
            StatusText = text ?? "";
            StateChanged?.Invoke(this);
        }

        // The passing message is over
        internal void RestoreStatus() => SetStatus("");

        #endregion

        #region Actions on the loaded plan

        public void SaveAs() => _ = SaveAsAsync();

        private async Task SaveAsAsync()
        {
            var source = _source;
            if (Plan == null || source == null) return;
            using (var dlg = new SaveFileDialog
            {
                Filter = @"Execution plan (*.sqlplan)|*.sqlplan|XML (*.xml)|*.xml",
                FileName = FilePath != null ? Path.GetFileName(FilePath) : "plan.sqlplan",
                Title = @"Save execution plan"
            })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                var file = dlg.FileName;
                try
                {
                    var gz = await source; // Packed by now but for a click right after the plan came
                    await Task.Run(() => WriteWithUtf8Declaration(gz, file));
                    if (IsDisposed) return;
                    if (!OwnConnection) // A server's tab stays its server's: the file is a copy of the plan shown
                    {
                        FilePath = file;
                        Title = Path.GetFileName(file);
                        StateChanged?.Invoke(this);
                    }
                    Saved?.Invoke(file);
                }
                catch (Exception ex)
                {
                    if (!IsDisposed) XtraMessageBox.Show(this, ex.Message, "Cannot save file", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private static readonly Regex XmlDeclaration = new Regex(@"^\s*<\?xml[^>]*\?>[ \t]*\r?\n?", RegexOptions.Compiled);

        // Source text in UTF-8 with a declaration that says so: SQL Server declares utf-16, and XmlReader-based tools (SSMS, PowerShell) reject a UTF-8 file that keeps it
        // Streamed as it is inflated, only the head is looked at as a string: a 24 MB plan is never one 48 MB string, nor copied
        private static void WriteWithUtf8Declaration(byte[] packed, string path)
        {
            using (var reader = CompressedText.OpenText(packed))
            using (var writer = new StreamWriter(path, false, new UTF8Encoding(true), 1 << 16))
            {
                var buffer = new char[1 << 16];
                var read = reader.ReadBlock(buffer, 0, buffer.Length);
                writer.WriteLine("<?xml version=\"1.0\" encoding=\"utf-8\"?>");
                writer.Write(XmlDeclaration.Replace(new string(buffer, 0, read).TrimStart('\ufeff'), "", 1));
                while ((read = reader.Read(buffer, 0, buffer.Length)) > 0) writer.Write(buffer, 0, read);
            }
        }

        // Diagram as a page of its own in the browser (WebDiagram): every statement, figures and arrows as this tab
        // shows them. Written on a worker to the temporary folder under the title and the time (tabs of one title do not overwrite each other)
        public void OpenInBrowser() => _ = OpenInBrowserAsync();

        private async Task OpenInBrowserAsync()
        {
            var plan = Plan;
            if (plan == null) return;
            var page = new WebDiagram { Title = Title, CostMode = _costMode, ArrowMode = _arrowMode, ShowCumulativeCosts = _cumulativeCosts };
            var invalid = Path.GetInvalidFileNameChars();
            var name = string.Concat((Title ?? "plan").Select(c => Array.IndexOf(invalid, c) >= 0 ? '_' : c));
            var file = Path.Combine(Path.GetTempPath(), "ExecutionPlanViewer", name + " " + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss", CultureInfo.InvariantCulture) + ".html");
            SetStatus("Opening the plan in the browser...");
            try
            {
                await Task.Run(() =>
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(file));
                    using (var output = new StreamWriter(file, false, new UTF8Encoding(false))) page.Write(output, plan.Statements);
                });
                Process.Start(file);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is System.ComponentModel.Win32Exception)
            {
                if (!IsDisposed) XtraMessageBox.Show(this, ex.Message, "Open in Browser", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally { if (!IsDisposed) RestoreStatus(); }
        }

        // Tab that gets its plans over its own connection (server, execution stats): Keep plan instead of Connect, and never an empty tab a plan opened elsewhere goes into
        public virtual bool OwnConnection => false;

        // Plan shown, its compressed source and text size, to be opened in a plan tab of its own (KeepPlan)
        public event Action<PlanView, byte[], long> PlanKept;

        // Keep plan (on a tab of its own connection): opens the plan in a tab of its own while this one gets another, so the plans kept can be compared later
        public async void KeepPlan()
        {
            var source = Source;
            if (source == null) return;
            var length = SourceLength;
            byte[] packed;
            try { packed = await source; } // Packed by now but for a click right after the plan came
            catch (Exception ex)
            {
                if (!IsDisposed) XtraMessageBox.Show(this, ex.Message, "Keep plan", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            if (!IsDisposed) PlanKept?.Invoke(this, packed, length);
        }

        // "Anonymize plan": source inflated and rewritten on a worker (PlanAnonymizer), opened as a new plan
        // (Anonymized) titled "AnonymizedPlan N" to be checked and saved. The original tab is not touched
        public void Anonymize() => _ = AnonymizeAsync();

        private async Task AnonymizeAsync()
        {
            var source = _source;
            if (source == null) return;
            SetStatus("Anonymizing the plan...");
            string result;
            try
            {
                var gz = await source;
                result = await Task.Run(() => PlanAnonymizer.Anonymize(CompressedText.Decompress(gz)));
            }
            catch (Exception ex)
            {
                if (IsDisposed) return;
                RestoreStatus();
                XtraMessageBox.Show(this, ex.Message, "Anonymize plan", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            if (IsDisposed) return;
            RestoreStatus();
            Anonymized?.Invoke(result);
        }

        #endregion
    }
}
