using DevExpress.LookAndFeel;
using DevExpress.Utils;
using DevExpress.Utils.Drawing;
using DevExpress.Utils.Svg;
using ExecutionPlan.Core;
using ExecutionPlan.Core.Compare;
using ExecutionPlan.Core.Diagram;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace ExecutionPlan.Viewer
{
    // Map of two batches: statements of A in a column on the left, of B on the right, in batch order. A box: name (A3),
    // figures with icons in fixed places (FiguresOf) and as much text as fits; an arrow beside a figure of B tells it
    // against A's (green less, red more)
    // A curve joins counterparts: green when B takes less, red when more, grey under 1 % of the largest figure; dashed for
    // a moved statement. Removed and added ones have no curve and a dashed box; the selected pair is in the accent colour
    // A click selects the pair (PairClicked), a double click opens the statement (StatementOpened), a right click asks
    // for the menu (MenuRequested), a drag onto the other column asks to pair the two (LinkRequested). The tooltip is
    // the statement's text in colour
    public sealed class StatementAlignmentView : ScrollableControl, IToolTipControlClient
    {
        #region Fields and setup

        private const int Edge = 10, BoxHeight = 40, Gap = 6, Gutter = 80, Icon = 16, IconGap = 3, FigureGap = 10, Arrow = 7, ArrowGap = 3;

        private static readonly Color Back = Color.White, Box = Color.FromArgb(248, 248, 248), Border = Color.FromArgb(190, 190, 190),
            Ink = Color.FromArgb(30, 30, 30), Same = Color.FromArgb(170, 170, 170),
            Accent = Color.FromArgb(28, 124, 214);
        internal static readonly Color Less = Color.FromArgb(76, 160, 60), More = Color.FromArgb(214, 70, 60);

        private readonly Font _font = new Font("Segoe UI", 8.25f), _bold = new Font("Segoe UI", 12f, FontStyle.Bold);
        private readonly Dictionary<string, Image> _icons = new Dictionary<string, Image>();
        private PlanComparison _comparison;
        private StatementPair _selected;
        private double _largest;
        private int[] _figureWidths = new int[0]; // Each figure's room: its icon, the widest of its values and an arrow
        private int _labelWidth; // The widest name's

        // A box clicked: its pair
        public event Action<StatementPair> PairClicked;
        // A box double-clicked: its statement
        public event Action<PlanStatement> StatementOpened;
        // A box of A and one of B to pair: the dragged one's pair to join them in when dropped with Ctrl, else null
        public event Action<PlanStatement, PlanStatement, StatementPair> LinkRequested;
        // A box right-clicked: its statement, whether of A, where on the screen
        public event Action<PlanStatement, bool, Point> MenuRequested;

        private (PlanStatement Statement, bool SideA) _pressed; // The box the left button went down on
        private Point _pressedAt;
        private bool _dragging; // The pressed box is being dragged: a curve from it to the pointer
        private Point _pointer; // In client coordinates
        private PlanStatement _dropOn; // The box of the other column under the pointer

        public StatementAlignmentView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            AutoScroll = true;
            BackColor = Back;
            GridTooltips.Shared.AddClientControl(this);
        }

        #endregion

        #region Tooltip

        bool IToolTipControlClient.ShowToolTips => true;

        // The statement under the pointer: its text, coloured
        ToolTipControlInfo IToolTipControlClient.GetObjectInfo(Point point)
        {
            var hit = StatementAt(point);
            if (hit.Statement == null) return null;
            var super = new SuperToolTip { AllowHtmlText = DefaultBoolean.True, MaxWidth = Screen.FromControl(this).WorkingArea.Width * 4 / 5 };
            super.Items.Add(StatementTip(hit.SideA, hit.Statement));
            return new ToolTipControlInfo(hit.Statement, "") { SuperTip = super, ToolTipType = ToolTipType.SuperTip };
        }

        // A statement's text as tooltip markup under its name ("B3"), coloured as in the statement text panel
        private static string StatementTip(bool ofA, PlanStatement st) =>
            "<b>" + StatementPair.Name(ofA, st) + "</b>\n" + SyntaxHighlighter.ToTooltipMarkup((st.StatementText ?? "").Trim());

        private (PlanStatement Statement, bool SideA) StatementAt(Point client)
        {
            if (_comparison == null) return (null, false);
            var p = new Point(client.X - AutoScrollPosition.X, client.Y - AutoScrollPosition.Y);
            foreach (var pair in _comparison.Pairs)
            {
                foreach (var s in pair.A) if (BoxOf(s, true).Contains(p)) return (s, true);
                foreach (var s in pair.B) if (BoxOf(s, false).Contains(p)) return (s, false);
            }
            return (null, false);
        }

        #endregion

        #region The comparison and the selected pair

        public PlanComparison Comparison
        {
            get => _comparison;
            set
            {
                _comparison = value;
                _selected = null;
                _largest = value == null ? 0 : value.Pairs.SelectMany(p => new[] { p.ValueA ?? 0, p.ValueB ?? 0 }).DefaultIfEmpty(0).Max();
                var names = value == null ? new string[0]
                    : value.A.Statements.Select(st => StatementPair.Name(true, st)).Concat(value.B.Statements.Select(st => StatementPair.Name(false, st))).ToArray();
                _labelWidth = Widest(names, _bold, TextFormatFlags.NoPadding);
                var figures = value == null ? new string[0][] : value.A.Statements.Concat(value.B.Statements).Select(st => FiguresOf(st, value.ByDuration)).ToArray();
                _figureWidths = Enumerable.Range(0, FigureIcons(value?.ByDuration ?? false).Length)
                    .Select(i => Icon + IconGap + Widest(figures.Select(f => f[i]), _font, TextFormatFlags.Default) + ArrowGap + Arrow)
                    .ToArray();
                var rows = value == null ? 0 : Math.Max(value.A.Statements.Count, value.B.Statements.Count);
                AutoScrollMinSize = new Size(0, 2 * Edge + rows * (BoxHeight + Gap));
                Invalidate();
            }
        }

        // Widest of the texts, measured from the longest down while a shorter one could still be wider: a few measures
        // for thousands of statements, not one per statement and figure
        private static int Widest(IEnumerable<string> texts, Font font, TextFormatFlags flags)
        {
            var perChar = TextRenderer.MeasureText("W", font, Size.Empty, flags).Width * 1.25; // No character of a name or a figure is wider
            var widest = 0;
            foreach (var text in texts.Where(t => !string.IsNullOrEmpty(t)).Distinct().OrderByDescending(t => t.Length))
            {
                if (text.Length * perChar < widest) break;
                widest = Math.Max(widest, TextRenderer.MeasureText(text, font, Size.Empty, flags).Width);
            }
            return widest;
        }

        public StatementPair SelectedPair
        {
            get => _selected;
            set
            {
                if (_selected == value) return;
                _selected = value;
                Invalidate();
                var a = value?.A.FirstOrDefault() ?? value?.B.FirstOrDefault();
                if (a != null) ScrollIntoView(BoxOf(a, value.A.Count > 0));
            }
        }

        #endregion

        #region Figures

        // Icons of the figures, as the Overview's columns: compile time, duration, CPU and logical reads of an actual
        // plan; compile time and cost of an estimated one
        public static string[] FigureIcons(bool actual) =>
            actual ? new[] { Icons.Compile, Icons.Duration, Icons.Cpu, Icons.Reads } : new[] { Icons.Compile, Icons.Cost };

        // A statement's figures as the Overview writes them, in FigureIcons' order; null for one it does not have
        public static string[] FiguresOf(PlanStatement st, bool actual) => ValuesOf(st, actual).Select((v, i) => Written(i, v, actual)).ToArray();

        private static double?[] ValuesOf(PlanStatement st, bool actual) =>
            actual
                ? new double?[] { st.CompileTimeMs, st.DurationMs, st.CpuMs, st.TotalLogicalReads }
                : new double?[] { st.CompileTimeMs, st.Root != null ? st.SubtreeCost : (double?)null };

        private static string Written(int figure, double? value, bool actual) =>
            !(value is double v) ? null : actual && figure == 3 ? Figures.Count((long)v) : !actual && figure == 1 ? Figures.Cost(v) : Figures.Duration(v);

        // B's figure against A's, each side summed: -1 less, 1 more, 0 when they read the same or a side has none
        private static int Trend(StatementPair pair, int figure, bool actual)
        {
            double? Sum(IEnumerable<PlanStatement> side)
            {
                var values = side.Select(st => ValuesOf(st, actual)[figure]).Where(v => v.HasValue).ToList();
                return values.Count == 0 ? (double?)null : values.Sum(v => v.Value);
            }
            var a = Sum(pair.A);
            var b = Sum(pair.B);
            if (a == null || b == null || Written(figure, a, actual) == Written(figure, b, actual)) return 0;
            return b < a ? -1 : 1;
        }

        private Image IconImage(string name)
        {
            if (!_icons.TryGetValue(name, out var image)) _icons[name] = image = RenderIcon(name, Icon);
            return image;
        }

        // Icon in the skin's colours as a picture of our own: the one Render returns belongs to its SvgBitmap and is
        // disposed when the collector takes that
        internal static Image RenderIcon(string name, int size)
        {
            var rendered = SvgBitmap.Create(Icons.Get(name)).Render(new Size(size, size),
                SvgPaletteHelper.GetSvgPalette(UserLookAndFeel.Default, ObjectState.Normal), DefaultBoolean.Default, DefaultBoolean.False);
            return new Bitmap(rendered);
        }

        #endregion

        #region Layout

        private int BoxWidth => Math.Max(60, (ClientSize.Width - 2 * Edge - Gutter) / 2);

        // The box of a statement in its column, in content coordinates
        private Rectangle BoxOf(PlanStatement st, bool sideA) =>
            new Rectangle(sideA ? Edge : Edge + BoxWidth + Gutter, Edge + st.Index * (BoxHeight + Gap), BoxWidth, BoxHeight);

        private void ScrollIntoView(Rectangle box)
        {
            var top = -AutoScrollPosition.Y;
            if (box.Top - Edge < top) AutoScrollPosition = new Point(0, box.Top - Edge);
            else if (box.Bottom + Edge > top + ClientSize.Height) AutoScrollPosition = new Point(0, box.Bottom + Edge - ClientSize.Height);
        }

        private StatementPair PairAt(Point client)
        {
            if (_comparison == null) return null;
            var p = new Point(client.X - AutoScrollPosition.X, client.Y - AutoScrollPosition.Y);
            foreach (var pair in _comparison.Pairs)
                if (pair.A.Any(s => BoxOf(s, true).Contains(p)) || pair.B.Any(s => BoxOf(s, false).Contains(p))) return pair;
            return null;
        }

        #endregion

        #region Mouse

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (_dragging) return; // A drop, not a click
            var pair = PairAt(e.Location);
            if (pair == null) return;
            if (e.Button == MouseButtons.Right)
            {
                var hit = StatementAt(e.Location);
                MenuRequested?.Invoke(hit.Statement, hit.SideA, PointToScreen(e.Location));
                return;
            }
            if (e.Button != MouseButtons.Left) return;
            SelectedPair = pair;
            PairClicked?.Invoke(pair);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            _pressed = StatementAt(e.Location);
            _pressedAt = e.Location;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            var from = _pressed;
            var to = _dragging ? _dropOn : null;
            _pressed = (null, false);
            _dropOn = null;
            if (_dragging) Invalidate();
            _dragging = false;
            if (to == null) return;
            var a = from.SideA ? from.Statement : to;
            var b = from.SideA ? to : from.Statement;
            var join = PairOf(from.Statement, from.SideA);
            var already = from.SideA ? join.B.Contains(to) : join.A.Contains(to);
            var ctrl = (ModifierKeys & Keys.Control) != 0;
            if (already && (ctrl || join.A.Count + join.B.Count == 2)) return; // Paired so already
            LinkRequested?.Invoke(a, b, ctrl ? join : null);
        }

        private StatementPair PairOf(PlanStatement st, bool sideA) => _comparison.Pairs.First(p => (sideA ? p.A : p.B).Contains(st));


        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button != MouseButtons.Left) return;
            var hit = StatementAt(e.Location);
            if (hit.Statement != null) StatementOpened?.Invoke(hit.Statement);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_pressed.Statement != null && (e.Button & MouseButtons.Left) != 0
                && (_dragging || Math.Abs(e.X - _pressedAt.X) > SystemInformation.DragSize.Width / 2 || Math.Abs(e.Y - _pressedAt.Y) > SystemInformation.DragSize.Height / 2))
            {
                _dragging = true;
                _pointer = e.Location;
                var hit = StatementAt(e.Location);
                _dropOn = hit.Statement != null && hit.SideA != _pressed.SideA ? hit.Statement : null;
                Cursor = _dropOn != null ? Cursors.Hand : Cursors.No;
                Invalidate();
                return;
            }
            Cursor = PairAt(e.Location) != null ? Cursors.Hand : Cursors.Default;
        }

        #endregion

        #region Drawing

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Back);
            if (_comparison == null) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TranslateTransform(AutoScrollPosition.X, AutoScrollPosition.Y);
            // Only what the area to paint shows: a map of a thousand statements a side drew its 2000 boxes and texts on every scroll (0.4 s)
            var clip = e.ClipRectangle;
            clip.Offset(-AutoScrollPosition.X, -AutoScrollPosition.Y);
            // The curves under the boxes, the selected one last
            foreach (var pair in _comparison.Pairs.OrderBy(p => p == _selected))
                foreach (var a in pair.A)
                    foreach (var b in pair.B)
                    {
                        Rectangle boxA = BoxOf(a, true), boxB = BoxOf(b, false);
                        var span = Rectangle.FromLTRB(boxA.Right, Math.Min(boxA.Top, boxB.Top), boxB.Left, Math.Max(boxA.Bottom, boxB.Bottom));
                        span.Inflate(3, 3); // The selected curve's pen
                        if (span.IntersectsWith(clip)) DrawCurve(g, boxA, boxB, pair);
                    }
            foreach (var pair in _comparison.Pairs)
            {
                foreach (var a in pair.A) DrawBoxIn(clip, g, BoxOf(a, true), true, a, pair);
                foreach (var b in pair.B) DrawBoxIn(clip, g, BoxOf(b, false), false, b, pair);
            }
            if (_dragging) DrawDrag(g);
        }

        // The box dragged: a curve from it to the pointer, to the middle of the box it would be dropped on, framed
        private void DrawDrag(Graphics g)
        {
            var from = BoxOf(_pressed.Statement, _pressed.SideA);
            var on = _dropOn == null ? Rectangle.Empty : BoxOf(_dropOn, !_pressed.SideA);
            float x1 = _pressed.SideA ? from.Right : from.Left, y1 = from.Top + from.Height / 2f;
            float x2 = _pointer.X - AutoScrollPosition.X, y2 = _pointer.Y - AutoScrollPosition.Y;
            if (_dropOn != null) { x2 = _pressed.SideA ? on.Left : on.Right; y2 = on.Top + on.Height / 2f; }
            var mid = (x1 + x2) / 2;
            using (var pen = new Pen(Accent, 2.5f) { DashStyle = DashStyle.Dash })
            {
                g.DrawBezier(pen, x1, y1, mid, y1, mid, y2, x2, y2);
                if (_dropOn != null) g.DrawRectangle(pen, on);
            }
        }

        private Color ChangeColour(StatementPair pair)
        {
            if (pair.A.Count == 0 || pair.B.Count == 0 || !(pair.Delta is double d) || _largest <= 0 || Math.Abs(d) < _largest * 0.01) return Same;
            return d < 0 ? Less : More;
        }

        private void DrawCurve(Graphics g, Rectangle a, Rectangle b, StatementPair pair)
        {
            var selected = pair == _selected;
            var colour = selected ? Accent : ChangeColour(pair);
            using (var pen = new Pen(colour, selected ? 2.5f : 1.5f))
            {
                if (pair.Moved && !selected) pen.DashStyle = DashStyle.Dash;
                float x1 = a.Right, y1 = a.Top + a.Height / 2f, x2 = b.Left, y2 = b.Top + b.Height / 2f, mid = (x1 + x2) / 2;
                g.DrawBezier(pen, x1, y1, mid, y1, mid, y2, x2, y2);
            }
        }

        private void DrawBoxIn(Rectangle clip, Graphics g, Rectangle box, bool ofA, PlanStatement st, StatementPair pair)
        {
            var frame = box;
            frame.Inflate(2, 2); // The selected box's frame
            if (frame.IntersectsWith(clip)) DrawBox(g, box, ofA, st, pair);
        }

        private void DrawBox(Graphics g, Rectangle box, bool ofA, PlanStatement st, StatementPair pair)
        {
            var selected = pair == _selected;
            var unmatched = pair.Match == StatementMatch.OnlyA || pair.Match == StatementMatch.OnlyB;
            using (var fill = new SolidBrush(Box)) g.FillRectangle(fill, box);
            using (var pen = new Pen(selected ? Accent : Border, selected ? 2f : 1f))
            {
                if (unmatched) pen.DashStyle = DashStyle.Dash;
                g.DrawRectangle(pen, box);
            }
            // The name on the left; beside it the figures over the text
            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.PreserveGraphicsTranslateTransform;
            TextRenderer.DrawText(g, StatementPair.Name(ofA, st), _bold, new Rectangle(box.X + 8, box.Y, _labelWidth + 2, box.Height), selected ? Accent : Ink, flags | TextFormatFlags.NoPadding);
            var left = box.X + 8 + _labelWidth + 12;
            var line = (box.Height - 4) / 2;
            var icons = FigureIcons(_comparison.ByDuration);
            var values = FiguresOf(st, _comparison.ByDuration);
            var x = left;
            for (var i = 0; i < icons.Length; i++)
            {
                if (x + _figureWidths[i] > box.Right - 6) break; // A narrow box: the figures that do not fit whole are left out
                if (values[i] != null)
                {
                    g.DrawImage(IconImage(icons[i]), new Rectangle(x, box.Y + 2 + (line - Icon) / 2, Icon, Icon));
                    var text = new Rectangle(x + Icon + IconGap, box.Y + 2, _figureWidths[i] - Icon - IconGap, line);
                    TextRenderer.DrawText(g, values[i], _font, text, Ink, flags);
                    var trend = !ofA ? Trend(pair, i, _comparison.ByDuration) : 0;
                    if (trend != 0)
                        DrawArrow(g, text.X + TextRenderer.MeasureText(g, values[i], _font).Width + ArrowGap, text.Y + line / 2, trend > 0);
                }
                x += _figureWidths[i] + FigureGap;
            }
            var textRect = new Rectangle(left, box.Y + 2 + line, Math.Max(0, box.Right - 6 - left), line);
            TextRenderer.DrawText(g, DiagramData.StatementLine(st.StatementText, 400), _font, textRect, Ink, flags | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }

        // An arrow from x, centred on middle: up in red (more), down in green (less)
        private static void DrawArrow(Graphics g, int x, int middle, bool up)
        {
            float cx = x + Arrow / 2f, tip = up ? middle - 5 : middle + 5, tail = up ? middle + 5 : middle - 5, head = up ? tip + 4 : tip - 4;
            using (var pen = new Pen(up ? More : Less, 1.6f))
            {
                g.DrawLine(pen, cx, tail, cx, tip);
                g.DrawLine(pen, cx - Arrow / 2f + 0.5f, head, cx, tip);
                g.DrawLine(pen, cx + Arrow / 2f - 0.5f, head, cx, tip);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                GridTooltips.Shared.RemoveClientControl(this);
                _font.Dispose();
                _bold.Dispose();
                foreach (var image in _icons.Values) image.Dispose();
            }
            base.Dispose(disposing);
        }

        #endregion
    }
}
