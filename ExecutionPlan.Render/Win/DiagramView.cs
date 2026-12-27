using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Windows.Forms;
using ExecutionPlan.Core;
using ExecutionPlan.Core.Diagram;

namespace ExecutionPlan.Render
{
    // The native diagram control; WebDiagram is its browser twin
    public sealed partial class DiagramView : ScrollableControl
    {
        #region Fields and events

        private DiagramContent _content;
        private readonly DiagramTextMeasurer _measurer = new DiagramTextMeasurer(); // UI thread only
        private double _zoom = 1.0;
        private string _costMode = DiagramCostMode.Cost, _arrowMode = DiagramArrowMode.ActualRows;
        private int _selectedStatement = -1, _selectedNode = -1;
        private DiagramTooltipWindow _tip;
        private Rectangle _tipOutside; // keepClear of ShowTipFor; empty for the diagram's own tooltips
        private Point? _tipQuietAt; // Cursor position at a jump: no tooltip until it moves
        private readonly Timer _showTimer = new Timer { Interval = 400 }, _hideTimer = new Timer { Interval = 150 };
        private object _tipFor, _pendingTip; // A node, or a figure of a statement's header (FigureAt)
        private DiagramContent.Block _pendingTipBlock;
        private DiagramNode _hotToggle;
        private DiagramContent.Block _hotToggleBlock;
        // Canvas origin of the block being drawn
        private double _ox, _oy;
        // Fonts at the current zoom and DPI, with their text widths
        private readonly Dictionary<FontSpec, DWriteFont> _deviceFonts = new Dictionary<FontSpec, DWriteFont>();
        private readonly Dictionary<DWriteFont, Dictionary<string, float>> _deviceWidths = new Dictionary<DWriteFont, Dictionary<string, float>>();
        // Texts of the current paint, drawn in one go
        private readonly DWriteText.Batch _text = new DWriteText.Batch();
        private Rectangle _paintArea;
        private double _deviceScale = -1;

        // Statement Index, NodeId or StatementNode; a click on an arrow counts too
        public event Action<int, int> NodeClicked;
        // "NodeId" of the statement's own node
        public const int StatementNode = -1;
        // Right click, in screen coordinates
        public event Action<Point> MenuRequested;
        // Only by Ctrl + wheel, not by ZoomFactor
        public event Action ZoomChanged;
        public event Action FramePainted;

        // Background of a node, null for none (changed operators in the compare tab)
        // Set it again when its answers change, to repaint
        public Func<DiagramNode, Color?> MarkOf
        {
            get => _markOf;
            set { _markOf = value; Invalidate(); }
        }
        private Func<DiagramNode, Color?> _markOf;

        // Replaces a node's tooltip (compare tab); null keeps its own
        public Func<DiagramNode, DiagramTooltip> TooltipOf { get; set; }

        #endregion

        #region Setup

        public DiagramView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            // Else WinForms makes a window-sized paint buffer anew for every frame
            BufferedGraphicsManager.Current.MaximumBuffer = SystemInformation.VirtualScreen.Size;
            BackColor = DiagramColors.Back;
            AutoScroll = true;
            TabStop = true;
            _showTimer.Tick += (s, e) => { _showTimer.Stop(); if (_pendingTip != null) ShowTip(_pendingTipBlock, _pendingTip); };
            _hideTimer.Tick += (s, e) =>
            {
                if (!_tipOutside.IsEmpty && _tipOutside.Contains(MousePosition)) return; // Still over keepClear of ShowTipFor
                _hideTimer.Stop();
                if (TipShown && _tip.Bounds.Contains(MousePosition)) return; // The pointer is in the tooltip
                HideTip();
            };
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _showTimer.Dispose(); _hideTimer.Dispose(); _flashTimer?.Dispose(); _glideTimer?.Dispose();
                _navigator?.Close();
                _text.Dispose();
                foreach (var f in _deviceFonts.Values) f.Dispose();
                _tip?.Dispose();
                _measurer.Dispose();
                foreach (var pen in _pens.Values) pen.Dispose();
                foreach (var brush in _brushes.Values) brush.Dispose();
                _path.Dispose();
            }
            base.Dispose(disposing);
        }

        #endregion

        #region What is shown

        // Null clears the view
        public DiagramContent Content
        {
            get => _content;
            set
            {
                HideTip();
                _content = value;
                _arrowShapes.Clear();
                _markFrames.Clear();
                // Built in another arrow mode
                if (value != null && value.ArrowMode != _arrowMode) Rearrow();
                UpdateScrollSize();
                AutoScrollPosition = Point.Empty;
                Invalidate();
            }
        }

        public double ZoomFactor
        {
            get => _zoom;
            set
            {
                var z = Math.Max(0.1, Math.Min(5.0, value));
                if (Math.Abs(z - _zoom) < 1e-9) return;
                HideTip();
                // The middle of the window stays in place
                var mid = ToLogical(new Point(ClientSize.Width / 2, ClientSize.Height / 2));
                // Else the old frame shows shifted for a moment
                NativeControl.WithoutRedraw(this, () =>
                {
                    _zoom = z;
                    UpdateScrollSize();
                    AutoScrollPosition = new Point((int)(mid.X * S - ClientSize.Width / 2.0), (int)(mid.Y * S - ClientSize.Height / 2.0));
                });
                Invalidate();
            }
        }

        // Figure above the operators (DiagramCostMode)
        public string CostMode
        {
            get => _costMode;
            set { _costMode = DiagramCostMode.Normalize(value); Invalidate(); }
        }

        // The figure includes the inputs (DiagramNode.TotalPct)
        public bool CumulativeCosts
        {
            get => _cumulativeCosts;
            set { _cumulativeCosts = value; Invalidate(); }
        }

        private bool _cumulativeCosts;

        // Lays every block out again
        public string ArrowMode
        {
            get => _arrowMode;
            set
            {
                var mode = DiagramArrowMode.Normalize(value);
                if (mode == _arrowMode) return;
                _arrowMode = mode;
                if (_content != null) Rearrow();
            }
        }

        private void Rearrow()
        {
            _content.ArrowMode = _arrowMode;
            Refold(_content.Blocks);
        }

        // Device pixels per diagram pixel
        private double S => _thumbScale > 0 ? _thumbScale : _zoom * DeviceDpi / 96.0;

        // Scroll offset; none in a thumbnail
        private Point Origin => _thumbScale > 0 ? Point.Empty : AutoScrollPosition;

        // Set only while RenderThumbnail draws
        private double _thumbScale;
        // Limits the navigator's picture to 32 MB
        private const double MaxThumbnailPixels = 8.0 * 1024 * 1024;

        protected override void OnDpiChangedAfterParent(EventArgs e)
        {
            base.OnDpiChangedAfterParent(e);
            UpdateScrollSize();
            Invalidate();
        }

        // An estimated plan has only the cost
        private string EffectiveCostMode => _content != null && !_content.IsActual ? DiagramCostMode.Cost : _costMode;

        // Always both bars or none: the navigator's button is where they meet
        private void UpdateScrollSize()
        {
            if (_content == null) { AutoScrollMinSize = Size.Empty; return; }
            var size = new Size((int)Math.Ceiling(_content.Width * S), (int)Math.Ceiling(_content.Height * S));
            if (size.Width > Width || size.Height > Height)
            {
                var vbar = NativeMethods.Metric(2 /* SM_CXVSCROLL */, DeviceDpi, SystemInformation.VerticalScrollBarWidth);
                var hbar = NativeMethods.Metric(3 /* SM_CYHSCROLL */, DeviceDpi, SystemInformation.HorizontalScrollBarHeight);
                size = new Size(Math.Max(size.Width, Width - vbar + 1), Math.Max(size.Height, Height - hbar + 1));
                // WinForms compares with the whole window, so a larger range turns both bars on first
                if (!HScroll || !VScroll) AutoScrollMinSize = new Size(Math.Max(size.Width, Width + 1), Math.Max(size.Height, Height + 1));
            }
            if (size != AutoScrollMinSize) AutoScrollMinSize = size;
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            UpdateScrollSize();
        }

        #endregion

        #region Navigator

        // The navigator's picture; scale is picture pixels per scroll pixel
        // Fits maxSize, but a long plan keeps its short side at minSide * longScale and is cut into bands
        internal Bitmap RenderThumbnail(Size maxSize, int minSide, out double scale, double longScale)
        {
            scale = 0;
            if (_content == null || _content.Width <= 0 || _content.Height <= 0) return null;
            var screen = S;
            var t = ThumbnailScale(maxSize, minSide, out var longPlan);
            if (longPlan) t *= longScale;
            var size = new Size(Math.Max(1, (int)Math.Ceiling(_content.Width * t)), Math.Max(1, (int)Math.Ceiling(_content.Height * t)));
            var picture = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb); // Fastest format for GDI+
            _thumbScale = t;
            try
            {
                using (var g = Graphics.FromImage(picture))
                {
                    PaintArea(g, new Rectangle(Point.Empty, size));
                    g.ResetTransform();
                    DiagramNavigator.DrawHotspots(g, _content, t, LogicalToDeviceUnits(18), LogicalToDeviceUnits(3));
                }
            }
            finally { _thumbScale = 0; }
            scale = t / screen;
            return picture;
        }

        // Picture pixels per diagram pixel; longPlan: the short side is kept at minSide
        private double ThumbnailScale(Size maxSize, int minSide, out bool longPlan)
        {
            var t = Math.Min(maxSize.Width / _content.Width, maxSize.Height / _content.Height);
            var shortSide = Math.Min(_content.Width, _content.Height);
            longPlan = shortSide * t < minSide;
            if (longPlan) t = minSide / shortSide;
            return Math.Min(S, Math.Min(t, Math.Sqrt(MaxThumbnailPixels / (_content.Width * _content.Height))));
        }

        // Draws once without a window, on an STA worker thread: JIT and fonts do not slow the first diagram
        public static void WarmUp(DiagramContent content)
        {
            var size = new Size(600, 400);
            using (var view = new DiagramView { Size = size, Content = content })
            using (var picture = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppRgb))
            using (var g = Graphics.FromImage(picture))
                view.PaintArea(g, new Rectangle(Point.Empty, size));
        }

        // Visible part in scroll pixels
        internal Rectangle ViewInScroll => new Rectangle(ScrollAt, ClientSize);

        private Point ScrollAt => new Point(-AutoScrollPosition.X, -AutoScrollPosition.Y);

        // In scroll pixels
        internal void ScrollTo(Point topLeft)
        {
            AutoScrollPosition = topLeft;
            Update(); // Follows the navigator's frame while dragged
        }

        private DiagramNavigator _navigator;

        // The navigator's button, where the scroll bars meet; empty unless both are shown
        private Rectangle CornerOnScreen()
        {
            if (!IsHandleCreated || !HScroll || !VScroll) return Rectangle.Empty;
            NativeMethods.GetWindowRect(Handle, out var w);
            var client = RectangleToScreen(ClientRectangle);
            return Rectangle.FromLTRB(client.Right, client.Bottom, w.Right, w.Bottom);
        }

        // Buffered, or the plus flickers while scrolling
        private void PaintCorner()
        {
            var corner = CornerOnScreen();
            if (corner.Width <= 2 || corner.Height <= 2) return;
            NativeMethods.GetWindowRect(Handle, out var w);
            var dc = NativeMethods.GetWindowDC(Handle);
            if (dc == IntPtr.Zero) return;
            try
            {
                corner.Offset(-w.Left, -w.Top);
                using (var buffer = BufferedGraphicsManager.Current.Allocate(dc, corner)) // Copied by GDI: GDI+ took 3 ms
                {
                    var g = buffer.Graphics;
                    g.Clear(SystemColors.Control);
                    // Framed plus, as in Management Studio
                    var side = Math.Max(7, Math.Min(corner.Width, corner.Height) * 9 / 17) | 1;
                    var box = new Rectangle(corner.X + (corner.Width - side) / 2, corner.Y + (corner.Height - side) / 2, side - 1, side - 1);
                    g.FillRectangle(SystemBrushes.Window, box);
                    g.DrawRectangle(SystemPens.ControlDarkDark, box);
                    int cx = box.X + box.Width / 2, cy = box.Y + box.Height / 2, arm = Math.Max(2, side / 2 - 2);
                    g.DrawLine(SystemPens.ControlDarkDark, cx - arm, cy, cx + arm, cy);
                    g.DrawLine(SystemPens.ControlDarkDark, cx, cy - arm, cx, cy + arm);
                    buffer.Render();
                }
            }
            finally { NativeMethods.ReleaseDC(Handle, dc); }
        }

        private static Point ScreenPoint(IntPtr lParam)
        {
            var v = unchecked((int)lParam.ToInt64());
            return new Point((short)(v & 0xFFFF), (short)((v >> 16) & 0xFFFF));
        }

        // The press on the corner goes on as a drag of the frame
        private void OpenNavigator()
        {
            HideTip();
            Focus();
            _navigator?.Close();
            if (_content == null || _content.Width <= 0 || _content.Height <= 0) return;
            Size max = new Size(LogicalToDeviceUnits(550), LogicalToDeviceUnits(350)), whole;
            var min = LogicalToDeviceUnits(160);
            var t = ThumbnailScale(max, min, out var longPlan);
            whole = new Size((int)Math.Ceiling(_content.Width * t), (int)Math.Ceiling(_content.Height * t));
            var longScale = longPlan ? DiagramNavigator.LongScale(whole, Screen.FromControl(this).WorkingArea, ClientSize) : 1;
            var picture = RenderThumbnail(max, min, out var scale, longScale);
            if (picture == null) return;
            _navigator = new DiagramNavigator(this, picture, scale);
            _navigator.FormClosed += (s, e) => { if (ReferenceEquals(s, _navigator)) _navigator = null; };
            _navigator.Open(MousePosition, (MouseButtons & MouseButtons.Left) != 0);
        }

        // Selects an operator or StatementNode, unfolding what hides it
        // scroll: brings it into view with a flash; no tooltip until the mouse moves
        public void Highlight(int statementIndex, int nodeId, bool scroll, ShareKind flash = ShareKind.Cost)
        {
            var before = Find(_selectedStatement, _selectedNode);
            _selectedStatement = statementIndex;
            _selectedNode = nodeId;
            var b = BlockOf(statementIndex);
            var op = b?.Statement.Operator(nodeId);
            var refolded = false;
            if (op != null)
            {
                for (var a = op; a != null && b.Collapsed.Count > 0; a = a.Parent) refolded |= b.Collapsed.Remove(a.NodeId);
                refolded |= b.Hidden.Remove(op.NodeId);
                if (refolded) Refold(new[] { b });
            }
            // A click repaints only the two nodes the frame moves between
            if (scroll || refolded) Invalidate();
            else
            {
                if (before.Node != null) InvalidateCanvas(before.Block, IconFrame(before.Node));
                var now = Find(statementIndex, nodeId);
                if (now.Node != null) InvalidateCanvas(now.Block, IconFrame(now.Node));
            }
            if (!scroll) return;
            HideTip();
            _tipQuietAt = MousePosition;
            var hit = Find(statementIndex, nodeId);
            if (hit.Node == null) return;
            var r = NodeFrame(hit.Node);
            var x = DiagramContent.Padding + r.Left;
            var y = hit.Block.CanvasTop + r.Top;
            EnsureVisible(x, y, r.Width, r.Height);
            Flash(statementIndex, nodeId, flash);
        }

        #endregion

        #region Flash

        // Shows the operator after a scroll, in a share's bar colour

        private const double FlashMs = 1000;
        private int _flashStatement = -1, _flashNode;
        private Color _flashColour;
        private readonly Stopwatch _flashClock = new Stopwatch();
        private Timer _flashTimer;

        private void Flash(int statementIndex, int nodeId, ShareKind kind)
        {
            if (!DiagramColors.ShareBars.TryGetValue(kind, out var colour)) return;
            InvalidateFlash(); // Repaints the node of the previous flash
            _flashStatement = statementIndex;
            _flashNode = nodeId;
            _flashColour = colour;
            _flashClock.Restart();
            if (_flashTimer == null)
            {
                _flashTimer = new Timer { Interval = 15 };
                _flashTimer.Tick += (s, e) =>
                {
                    if (_flashClock.Elapsed.TotalMilliseconds >= FlashMs) { _flashTimer.Stop(); InvalidateFlash(); _flashStatement = -1; return; }
                    InvalidateFlash();
                };
            }
            _flashTimer.Start();
            InvalidateFlash();
        }

        // Null when there is no flash
        private Color? FlashColour
        {
            get
            {
                if (_flashStatement < 0 || _thumbScale > 0) return null;
                var left = 1 - _flashClock.Elapsed.TotalMilliseconds / FlashMs;
                return left <= 0 ? (Color?)null : Color.FromArgb((int)Math.Round(255 * left), _flashColour);
            }
        }

        private void InvalidateFlash()
        {
            if (_flashStatement < 0) return;
            var hit = Find(_flashStatement, _flashNode);
            if (hit.Node != null) InvalidateCanvas(hit.Block, NodeFrame(hit.Node));
        }

        #endregion

        #region Repainting and scrolling

        // With room for the pen and antialiasing
        private void InvalidateCanvas(DiagramContent.Block b, RectangleF r)
        {
            var dev = ToClient(b, r);
            var air = 3 + (int)Math.Ceiling(S);
            dev.Inflate(air, air);
            Invalidate(dev);
        }

        // The node's own glyph and its copies on the arrows
        private void InvalidateToggle(DiagramContent.Block b, DiagramNode n)
        {
            if (b == null || n == null) return;
            if (n.HasToggle) InvalidateCanvas(b, ToggleRect(n));
            foreach (var a in b.Layout.Arrows)
            {
                if (a.Toggle != null && ReferenceEquals(a.Child, n)) InvalidateCanvas(b, ToggleRect(a));
            }
            var hidden = HiddenRectOf(b, n);
            if (hidden != null) InvalidateCanvas(b, hidden.Value);
        }

        // Puts the block at the top of the window
        public void ScrollToStatement(int statementIndex)
        {
            var b = BlockOf(statementIndex);
            if (b == null) return;
            AutoScrollPosition = new Point(-AutoScrollPosition.X, (int)(b.Top * S));
        }

        private void EnsureVisible(double x, double y, double w, double h)
        {
            var view = new RectangleF(-AutoScrollPosition.X / (float)S, -AutoScrollPosition.Y / (float)S, ClientSize.Width / (float)S, ClientSize.Height / (float)S);
            if (x >= view.Left && y >= view.Top && x + w <= view.Right && y + h <= view.Bottom) return;
            // Centred
            AutoScrollPosition = new Point((int)((x + w / 2) * S - ClientSize.Width / 2.0), (int)((y + h / 2) * S - ClientSize.Height / 2.0));
        }

        #endregion

        #region Finding a node

        private struct Hit
        {
            public DiagramContent.Block Block;
            public DiagramNode Node;
            // On a collapse glyph
            public bool Toggle;
            // On the "+" of a hidden operator, Node is its node
            public bool Hidden;
        }

        private DiagramContent.Block BlockOf(int statementIndex) => _content?.Blocks.FirstOrDefault(b => b.Statement.Index == statementIndex);

        private Hit Find(int statementIndex, int nodeId)
        {
            var b = BlockOf(statementIndex);
            return new Hit { Block = b, Node = b == null ? null : NodeOf(b, nodeId) };
        }

        // The selected operator or the stub that hides it
        private DiagramNode SelectedIn(DiagramContent.Block b) => b.Statement.Index != _selectedStatement ? null : NodeOf(b, _selectedNode);

        private static DiagramNode NodeOf(DiagramContent.Block b, int nodeId) =>
            nodeId == StatementNode ? b.Layout.Nodes.FirstOrDefault(n => n.IsStatement)
            : b.Layout.VisibleNodeOf(b.Statement.Operator(nodeId));

        #endregion

        #region Folding

        private void Toggle(DiagramContent.Block b, DiagramNode n)
        {
            if (n.Operator == null || !n.HasToggle) return;
            if (n.IsStub) b.Collapsed.Remove(n.Operator.NodeId); else b.Collapsed.Add(n.Operator.NodeId);
            Refold(new[] { b });
        }

        // A click on the "+" of a hidden operator
        private void ShowHidden(DiagramContent.Block b, DiagramNode n)
        {
            b.Hidden.Remove(n.Operator.NodeId);
            Refold(new[] { b });
        }

        // "Collapse all": joins keep their leaf inputs
        public void CollapseAllJoins() => FoldAll(b => DiagramLayout.JoinSkeleton(b.Statement));

        // Folds to the critical paths and hides the minor operators on them
        public void CompactPlan()
        {
            if (_content == null) return;
            var parts = DiagramLayout.HeatWeights(_content.Blocks.Select(b => b.Statement).ToList());
            FoldAll(b => DiagramLayout.CriticalSkeleton(b.Statement, parts[b.Statement]), b => DiagramLayout.CompactHidden(b.Statement));
        }

        // Statements already folded so keep their layout
        private void FoldAll(Func<DiagramContent.Block, HashSet<int>> skeleton, Func<DiagramContent.Block, HashSet<int>> hidden = null)
        {
            if (_content == null) return;
            var changed = new List<DiagramContent.Block>();
            foreach (var b in _content.Blocks)
            {
                HashSet<int> folds = skeleton(b), hide = hidden?.Invoke(b) ?? b.Hidden;
                if (folds.SetEquals(b.Collapsed) && hide.SetEquals(b.Hidden)) continue;
                b.Collapsed = folds;
                b.Hidden = hide;
                changed.Add(b);
            }
            Refold(changed);
        }

        // Shows the hidden operators too
        public void ExpandAll()
        {
            if (_content == null) return;
            var changed = _content.Blocks.Where(b => b.Collapsed.Count > 0 || b.Hidden.Count > 0).ToList();
            foreach (var b in changed) { b.Collapsed.Clear(); b.Hidden.Clear(); }
            Refold(changed);
        }

        // Lays out only the changed blocks
        private void Refold(IEnumerable<DiagramContent.Block> changed)
        {
            HideTip();
            foreach (var b in changed) _content.Relayout(b, _measurer);
            _arrowShapes.Clear();
            _markFrames.Clear();
            _content.Restack();
            UpdateScrollSize();
            Invalidate();
        }

        // Two pixels higher, to clear the selection frame
        private static double LabelTop(DiagramNode n) => n.Top - DiagramLayout.CostLabelHeight - 2;

        private static RectangleF ToggleBox(double x, double y) => new RectangleF((float)x, (float)y, (float)DiagramLayout.ToggleSize, (float)DiagramLayout.ToggleSize);

        // Collapse glyph right of the icon, level with the cost label
        private static RectangleF ToggleRect(DiagramNode n) => ToggleBox(n.IconRight + 10, LabelTop(n));

        // Its copy on the arrow of a child in a lower row
        private static RectangleF ToggleRect(DiagramArrow a) => ToggleBox(a.Toggle.Value.X, a.Toggle.Value.Y);

        // "+" of hidden operator k
        private static RectangleF HiddenRect(DiagramArrow a, int k)
        {
            var at = a.HiddenGlyph(k);
            return ToggleBox(at.X, at.Y);
        }

        // Null when the node is not hidden
        private static RectangleF? HiddenRectOf(DiagramContent.Block b, DiagramNode n)
        {
            foreach (var a in b.Layout.Arrows)
                for (var k = 0; a.Hidden != null && k < a.Hidden.Count; k++)
                    if (ReferenceEquals(a.Hidden[k], n)) return HiddenRect(a, k);
            return null;
        }

        #endregion

        #region Mouse

        private PointF ToLogical(Point client) => new PointF((float)((client.X - AutoScrollPosition.X) / S), (float)((client.Y - AutoScrollPosition.Y) / S));

        // From a block's canvas to client pixels
        private Rectangle ToClient(DiagramContent.Block b, RectangleF r)
        {
            r.Offset((float)DiagramContent.Padding, (float)b.CanvasTop);
            return ToClient(r);
        }

        // From the content to client pixels
        private Rectangle ToClient(RectangleF r) =>
            Rectangle.Round(new RectangleF((float)(r.Left * S + AutoScrollPosition.X), (float)(r.Top * S + AutoScrollPosition.Y), (float)(r.Width * S), (float)(r.Height * S)));

        // The figure of a statement's header under a point, a (PlanStatement, StatementFigureKind, RectangleF); null for none
        private object FigureAt(Point client)
        {
            if (_content == null) return null;
            var p = ToLogical(client);
            foreach (var b in _content.Blocks)
            {
                var top = b.Top + DiagramContent.HeaderTop;
                if (p.Y < top || p.Y >= top + DiagramContent.FigureLine) continue;
                foreach (var (f, left, width) in FiguresOf(b))
                    if (p.X >= left && p.X < left + width)
                        return (b.Statement, f.Kind, new RectangleF((float)left, (float)top, (float)width, (float)DiagramContent.FigureLine));
            }
            return null;
        }

        // Glyphs first, then nodes, then arrows; an arrow counts as its child
        private Hit HitTest(Point client)
        {
            var p = ToLogical(client);
            if (_content == null) return default(Hit);
            foreach (var b in _content.Blocks)
            {
                if (p.Y < b.CanvasTop - 30 || p.Y > b.Bottom) continue;
                double x = p.X - DiagramContent.Padding, y = p.Y - b.CanvasTop;
                foreach (var n in b.Layout.Nodes)
                    if (n.HasToggle && ToggleRect(n).Contains((float)x, (float)y)) return new Hit { Block = b, Node = n, Toggle = true };
                foreach (var a in b.Layout.Arrows)
                {
                    if (a.Toggle != null && ToggleRect(a).Contains((float)x, (float)y)) return new Hit { Block = b, Node = a.Child, Toggle = true };
                    for (var k = 0; a.Hidden != null && k < a.Hidden.Count; k++)
                        if (HiddenRect(a, k).Contains((float)x, (float)y)) return new Hit { Block = b, Node = a.Hidden[k], Toggle = true, Hidden = true };
                }
                foreach (var n in b.Layout.Nodes)
                    if (x >= n.Left && x <= n.Left + n.Width && y >= n.Top - (n.IsStatement ? 0 : DiagramLayout.CostLabelHeight) && y <= n.Top + n.Height)
                        return new Hit { Block = b, Node = n };
                for (var i = b.Layout.Arrows.Count - 1; i >= 0; i--) // Topmost first
                {
                    var a = b.Layout.Arrows[i];
                    var reach = Math.Max(4, a.StrokeWidth / 2.0 + 2);
                    var pts = a.Points; // No allocations: runs on every mouse move
                    for (var s = 0; s < pts.Count; s++)
                        if (Distance(x, y, pts[s], s + 1 < pts.Count ? pts[s + 1] : new DiagramPoint(a.TipX, a.TipY)) <= reach) return new Hit { Block = b, Node = a.Child };
                }
            }
            return default(Hit);
        }

        private static double Distance(double x, double y, DiagramPoint a, DiagramPoint b)
        {
            double dx = b.X - a.X, dy = b.Y - a.Y, len = dx * dx + dy * dy;
            var t = len == 0 ? 0 : Math.Max(0, Math.Min(1, ((x - a.X) * dx + (y - a.Y) * dy) / len));
            double px = a.X + t * dx - x, py = a.Y + t * dy - y;
            return Math.Sqrt(px * px + py * py);
        }

        private Point _panFrom;
        private Point _panScroll;
        private bool _panning;

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            if (e.Button == MouseButtons.Right) { HideTip(); MenuRequested?.Invoke(PointToScreen(e.Location)); return; }
            if (e.Button != MouseButtons.Left) return;
            HideTip();
            var hit = HitTest(e.Location);
            if (hit.Hidden) { ShowHidden(hit.Block, hit.Node); return; }
            if (hit.Toggle) { Toggle(hit.Block, hit.Node); return; }
            if (hit.Node != null && e.Clicks == 2 && hit.Node.HasToggle) { Toggle(hit.Block, hit.Node); return; } // Double click
            if (hit.Node != null && !hit.Node.IsStub)
            {
                var nodeId = hit.Node.IsStatement ? StatementNode : hit.Node.Operator.NodeId;
                Highlight(hit.Block.Statement.Index, nodeId, scroll: false);
                NodeClicked?.Invoke(hit.Block.Statement.Index, nodeId);
                return;
            }
            if (hit.Node != null) return; // Stub: nothing to select
            _panning = true; // Empty canvas: drag to pan
            _panFrom = e.Location;
            _panScroll = ScrollAt;
            Cursor = Cursors.SizeAll;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_panning)
            {
                AutoScrollPosition = new Point(_panScroll.X - (e.X - _panFrom.X), _panScroll.Y - (e.Y - _panFrom.Y)); // Repaints only the uncovered strip
                return;
            }
            var hit = HitTest(e.Location);
            Cursor = hit.Node != null && (hit.Toggle || !hit.Node.IsStatement) ? Cursors.Hand : Cursors.Default;
            var hot = hit.Toggle ? hit.Node : null;
            if (!ReferenceEquals(hot, _hotToggle)) SetHotToggle(hit.Block, hot);
            // No tooltip after a jump until the mouse moves
            if (_tipQuietAt == MousePosition) return;
            _tipQuietAt = null;
            var target = hit.Node ?? FigureAt(e.Location);
            if (target == null)
            {
                _showTimer.Stop();
                _pendingTip = null;
                if (TipShown) _hideTimer.Start();
                return;
            }
            _hideTimer.Stop();
            if (target.Equals(_tipFor) && TipShown) return;
            if (!target.Equals(_pendingTip)) { _pendingTip = target; _pendingTipBlock = hit.Block; _showTimer.Stop(); _showTimer.Start(); }
        }

        // Repaints the old and the new highlighted glyph
        private void SetHotToggle(DiagramContent.Block b, DiagramNode n)
        {
            InvalidateToggle(_hotToggleBlock, _hotToggle);
            _hotToggle = n;
            _hotToggleBlock = b;
            InvalidateToggle(b, n);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _showTimer.Stop();
            _pendingTip = null;
            if (_hotToggle != null) SetHotToggle(null, null);
            if (TipShown) _hideTimer.Start();
        }

        #endregion

        #region Tooltip

        private void ShowTip(DiagramContent.Block b, object target)
        {
            if (IsDisposed || !Visible) return;
            if (target is ValueTuple<PlanStatement, StatementFigureKind, RectangleF> figure)
            {
                // What it is made of, as over its cell in the Statements grid; nothing to tell of the compile time
                var parts = DiagramData.FigureTip(figure.Item1, figure.Item2);
                if (parts == null) { HideTip(); return; }
                Tip.ShowContent(parts, RectangleToScreen(ToClient(figure.Item3)), MousePosition, this);
                _tipFor = target;
                return;
            }
            var n = (DiagramNode)target;
            // Hidden operator: its "+"
            var screen = RectangleToScreen(ToClient(b, HiddenRectOf(b, n) ?? NodeFrame(n)));
            Tip.ShowFor(n, screen, MousePosition, this, TooltipOf?.Invoke(n));
            _tipFor = n;
        }

        private bool TipShown => _tip != null && _tip.Visible;

        private DiagramTooltipWindow Tip
        {
            get
            {
                if (_tip == null || _tip.IsDisposed) // Disposed with its owner, e.g. a floating panel
                {
                    _tip = new DiagramTooltipWindow();
                    _tip.ClickedInside += () => HideTip();
                    _tip.MouseLeft += () => { if (!ClientRectangle.Contains(PointToClient(MousePosition))) _hideTimer.Start(); };
                }
                return _tip;
            }
        }

        // For the Diagram panel's header: the tooltip goes under or above keepClear
        // Stays while the pointer is there or in the tooltip
        public void ShowTipFor(int statementIndex, int nodeId, Rectangle keepClear)
        {
            var hit = Find(statementIndex, nodeId);
            if (IsDisposed || hit.Node == null) return;
            HideTip();
            // As wide as the screen, so there is no room beside it
            var screen = Screen.FromPoint(MousePosition).Bounds;
            Tip.ShowFor(hit.Node, new Rectangle(screen.Left, keepClear.Top, screen.Width, keepClear.Height), MousePosition, this, TooltipOf?.Invoke(hit.Node));
            _tipFor = hit.Node;
            _tipOutside = keepClear;
            _hideTimer.Start(); // Ticks on while the pointer is over keepClear
        }

        private void HideTip()
        {
            _showTimer.Stop();
            _hideTimer.Stop();
            _pendingTip = null;
            _tipFor = null;
            _tipOutside = Rectangle.Empty;
            if (TipShown) _tip.Hide();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            if (TipShown && !_tip.Bounds.Contains(MousePosition)) HideTip();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_panning) { _panning = false; Cursor = Cursors.Default; }
        }

        // Next 10 % step, as the status bar's slider
        public static double ZoomStep(double zoom, bool zoomIn)
        {
            var tenths = zoom * 10;
            var near = Math.Round(tenths);
            var step = Math.Abs(tenths - near) < 1e-6 ? near + (zoomIn ? 1 : -1) : zoomIn ? Math.Ceiling(tenths) : Math.Floor(tenths);
            return step / 10;
        }

        #endregion

        #region Keyboard and wheel

        // Keys glide: a press moves the goal, each frame covers a share of what is left
        internal const int KeyStep = 40; // Diagram pixels per arrow key
        private const double GlideTime = 0.06; // Seconds for the rest of the way to shrink to 1/e
        private Timer _glideTimer;
        private double _glideX, _glideY, _goalX, _goalY; // Scroll pixels
        private Point _glideSet; // Last position set by the glide; another one means the user scrolled
        private long _glideAt; // Stopwatch time of the last frame

        protected override bool IsInputKey(Keys keyData)
        {
            switch (keyData)
            {
                case Keys.Left: case Keys.Right: case Keys.Up: case Keys.Down:
                case Keys.PageUp: case Keys.PageDown: case Keys.Home: case Keys.End:
                case Keys.Control | Keys.Left: case Keys.Control | Keys.Right: case Keys.Control | Keys.Up: case Keys.Control | Keys.Down:
                case Keys.Control | Keys.Home: case Keys.Control | Keys.End:
                    return true;
            }
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Handled || !IsInputKey(e.KeyData)) return;
            var at = ScrollAt;
            if (_glideTimer == null || !_glideTimer.Enabled || at != _glideSet)
            {
                _glideX = _goalX = at.X;
                _glideY = _goalY = at.Y;
            }
            var line = KeyStep * S;
            // A page leaves one line in sight
            var page = Math.Max(line, ClientSize.Height - line);
            var pageWide = Math.Max(line, ClientSize.Width - line);
            switch (e.KeyData)
            {
                case Keys.Left: _goalX -= line; break;
                case Keys.Right: _goalX += line; break;
                case Keys.Up: _goalY -= line; break;
                case Keys.Down: _goalY += line; break;
                case Keys.PageUp: case Keys.Control | Keys.Up: _goalY -= page; break;
                case Keys.PageDown: case Keys.Control | Keys.Down: _goalY += page; break;
                case Keys.Control | Keys.Left: _goalX -= pageWide; break;
                case Keys.Control | Keys.Right: _goalX += pageWide; break;
                case Keys.Home: _goalX = 0; break;
                case Keys.End: _goalX = double.MaxValue; break;
                case Keys.Control | Keys.Home: _goalX = _goalY = 0; break;
                case Keys.Control | Keys.End: _goalX = _goalY = double.MaxValue; break;
            }
            // Else the glide runs on unseen past the edge; End has no other limit
            _goalX = Math.Max(0, Math.Min(Math.Max(0, DisplayRectangle.Width - ClientSize.Width), _goalX));
            _goalY = Math.Max(0, Math.Min(Math.Max(0, DisplayRectangle.Height - ClientSize.Height), _goalY));
            e.Handled = true;
            HideTip();
            if (_glideTimer == null)
            {
                _glideTimer = new Timer { Interval = 10 }; // In fact ~16 ms, the system timer's tick
                _glideTimer.Tick += (s, a) => Glide();
            }
            if (_glideTimer.Enabled) return;
            _glideSet = at;
            _glideAt = Stopwatch.GetTimestamp();
            _glideTimer.Start();
        }

        // By elapsed time: a late tick moves further, not slower
        private void Glide()
        {
            var at = ScrollAt;
            if (at != _glideSet) { _glideTimer.Stop(); return; } // Scrolled by something else
            var now = Stopwatch.GetTimestamp();
            var dt = Math.Min(0.05, (now - _glideAt) / (double)Stopwatch.Frequency); // At most 50 ms, so a pause does not end in a jump
            _glideAt = now;
            var k = 1 - Math.Exp(-dt / GlideTime);
            _glideX += (_goalX - _glideX) * k;
            _glideY += (_goalY - _glideY) * k;
            if (Math.Abs(_goalX - _glideX) < 0.5 && Math.Abs(_goalY - _glideY) < 0.5)
            {
                _glideX = _goalX;
                _glideY = _goalY;
                _glideTimer.Stop();
            }
            var to = new Point((int)Math.Round(_glideX), (int)Math.Round(_glideY));
            if (to == at) return;
            AutoScrollPosition = to;
            _glideSet = ScrollAt;
            Update(); // Paints now, not merged with the next frame
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            HideTip();
            if ((ModifierKeys & Keys.Control) != 0)
            {
                ZoomFactor = ZoomStep(_zoom, e.Delta > 0);
                ZoomChanged?.Invoke();
                return;
            }
            // Shift scrolls sideways; only the uncovered strip is repainted
            if ((ModifierKeys & Keys.Shift) != 0)
            {
                AutoScrollPosition = new Point(-AutoScrollPosition.X - e.Delta, -AutoScrollPosition.Y);
                return;
            }
            base.OnMouseWheel(e);
        }

        protected override void OnScroll(ScrollEventArgs se)
        {
            base.OnScroll(se);
            HideTip();
        }

        #endregion
    }
}
