using DevExpress.Utils;
using ExecutionPlan.Core;
using ExecutionPlan.Core.Deadlocks;
using ExecutionPlan.Render;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace ExecutionPlan.Viewer
{
    // A deadlock drawn: sessions and locks around a circle, the victim on top, one common lock in the middle
    // Solid arrow from a lock to its holder, dashed from a session to the lock it waits for, with step and mode; above
    // them the steps, a click shows one and what happens at it
    public sealed class DeadlockGraphView : ScrollableControl, IToolTipControlClient
    {
        #region Fields and setup

        private static readonly Color Back = Color.White, Box = Color.FromArgb(248, 248, 248), VictimBox = Theme.BarDuration.ToColor(), Border = Color.FromArgb(190, 190, 190),
            Ink = Color.FromArgb(30, 30, 30), Accent = Color.FromArgb(28, 124, 214),
            Holds = Theme.DeadlockHold.ToColor(), Waits = Theme.DeadlockWait.ToColor(), Victim = Theme.DeadlockVictim.ToColor(), Muted = Theme.MutedText.ToColor();

        private readonly Font _font = Theme.UiFont.ToFont(Theme.UiSize), _bold = Theme.UiFont.ToFont(Theme.UiSize, FontStyle.Bold);
        private readonly Dictionary<object, Rectangle> _boxes = new Dictionary<object, Rectangle>(); // In content coordinates
        private DeadlockGraph _graph;
        private DeadlockSession _selected;
        private int _step;

        // A session's box clicked
        public event Action<DeadlockSession> SessionClicked;
        // A step's number clicked
        public event Action<int> StepClicked;

        public DeadlockGraphView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            AutoScroll = true;
            BackColor = Back;
            GridTooltips.Shared.AddClientControl(this);
        }

        #endregion

        #region What is shown

        public DeadlockGraph Graph
        {
            get => _graph;
            set
            {
                _graph = value;
                _selected = null;
                _step = 0;
                Arrange();
                Invalidate();
            }
        }

        // The step shown, 1 to StepCount: what comes later is faded; 0 shows everything
        public int Step
        {
            get => _step;
            set { _step = value; Invalidate(); }
        }

        public DeadlockSession Selected
        {
            get => _selected;
            set { _selected = value; Invalidate(); }
        }

        #endregion

        #region Layout

        private int Px(double at96) => (int)Math.Round(at96 * DeviceDpi / 96);

        private int StripHeight => Px(36);

        // The statement on one line
        private static string StatementLine(DeadlockSession s) => System.Text.RegularExpressions.Regex.Replace(s.Statement, @"\s+", " ");

        // As the grid's Wait column writes it
        private static string Waited(DeadlockSession s) => Figures.Duration(s.WaitMs) ?? "";

        private int Measure(string text, Font font) => TextRenderer.MeasureText(text, font, Size.Empty, TextFlags | TextFormatFlags.NoPadding).Width;

        // How much log it wrote, as the grid's Log used
        private static string Logged(DeadlockSession s) => s.LogUsed is long bytes ? Figures.Bytes(bytes) : "";

        // A figure in a top corner, the icon two spaces before it: the wait on the left, the log on the right
        private int FigureWidth(string text) => text.Length == 0 ? 0 : Px(16) + TwoSpaces + Measure(text, _font);
        private int TwoSpaces => Measure("a  a", _font) - Measure("aa", _font); // Spaces alone measure as nothing
        private int CornersWidth(DeadlockSession s) => Math.Max(FigureWidth(Waited(s)), FigureWidth(Logged(s)));

        // A box as wide as its text, within bounds: a session's name centred clear of its wait on either side
        private int WidthOf(object node)
        {
            var text = node is DeadlockSession s
                ? Math.Max(Measure(s.Name, _bold) + 2 * (CornersWidth(s) + Px(8)), Math.Max(Measure(s.Procedure, _font), Measure(StatementLine(s), _font)))
                : Math.Max(Measure(((DeadlockLock)node).Kind, _font), Measure(((DeadlockLock)node).Name, _bold));
            return Math.Min(Px(320), Math.Max(Px(100), text + Px(16)));
        }

        // A session's name, its procedure, its statement; a batch has no procedure line. A lock's kind and name
        private static int LinesOf(object node) => node is DeadlockSession s ? (s.Procedure.Length > 0 ? 3 : 2) : 2;

        // Around a ring as large as the panel lets it be, never so small that two boxes meet: then the panel scrolls
        private void Arrange()
        {
            _boxes.Clear();
            if (_graph == null || _graph.Ring.Count == 0) { AutoScrollMinSize = Size.Empty; return; }
            var widths = _graph.Ring.ToDictionary(n => n, WidthOf);
            var width = widths.Values.Max(); // The room between the boxes: the widest one's
            var line = _font.Height;
            var session = new Size(width, _graph.Sessions.Select(LinesOf).DefaultIfEmpty(2).Max() * line + Px(12)); // The tallest one's

            var centred = _graph.Locks.Count == 1 && _graph.Ring.Count > 1 ? _graph.Locks[0] : null; // A lock alone: on the ring
            var ring = _graph.Ring.Where(n => n != centred).ToList();
            var turn = 2 * Math.PI / Math.Max(2, ring.Count);
            var gap = session.Height + Px(40); // From a box to the next one below it, centre to centre: room for an arrow's label
            // Down: two boxes on either side in a row, rows evenly apart (an ellipse left its middle ones twice as far)
            var rows = Math.Max(1, ring.Count / 2); // Steps from the top row to the bottom one
            var minRow = 0.85 * (centred != null ? 2 * (gap + Px(20)) / rows : gap);
            // Across: boxes on either side clear of each other, each at its own width; with more than six on the ring the top one clear of its neighbours too
            var aside = ring.Select((n, i) => Math.Abs(Math.Sin(i * turn))).ToList();
            var minX = ring.Count <= 6
                ? Math.Max(width * 0.5, ring.Select((n, i) => aside[i] > 0.1 ? (widths[n] + Px(40)) / (2 * aside[i]) : 0).Max())
                : (width + Px(20)) / Math.Sin(turn);
            double HalfWidth(double radius) => ring.Select((n, i) => aside[i] * radius + widths[n] / 2.0).Concat(centred == null ? new double[0] : new[] { widths[centred] / 2.0 }).Max();
            int edge = Px(16), top = StripHeight;
            // As wide as the steps above too
            var least = new Size(Math.Max((int)Math.Ceiling(2 * HalfWidth(minX)) + 2 * edge, StepBox(_graph.StepCount).Right + edge),
                top + (int)(rows * minRow) + session.Height + 2 * edge);
            if (AutoScrollMinSize != least) AutoScrollMinSize = least;
            double spareX = Math.Max(0, ClientSize.Width - least.Width) / 2.0, spareY = Math.Max(0, ClientSize.Height - least.Height);
            // A sixth closer than the room would let them be; across never so close that two boxes meet
            double rx = Math.Max(minX, 0.85 * (minX + Math.Min(spareX / Math.Max(0.5, aside.Max()), width * 0.5))), step = minRow + Math.Min(spareY / rows, minRow * 0.5);
            double cx = least.Width / 2.0 + spareX, firstRow = top + edge + session.Height / 2.0 + (spareY - rows * (step - minRow)) / 2;
            void Place(object node, double x, double y)
            {
                var size = new Size(widths[node], LinesOf(node) * line + Px(12));
                _boxes[node] = new Rectangle((int)(x - size.Width / 2.0), (int)(y - size.Height / 2.0), size.Width, size.Height);
            }
            for (var i = 0; i < ring.Count; i++) Place(ring[i], cx + rx * Math.Sin(i * turn), firstRow + Math.Min(i, ring.Count - i) * step);
            if (centred != null) Place(centred, cx, firstRow + rows * step / 2);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Arrange();
        }

        private Rectangle StepBox(int step) => new Rectangle(Px(12) + (step - 1) * Px(26), (StripHeight - Px(20)) / 2, Px(20), Px(20));

        #endregion

        #region Mouse

        private Point ToContent(Point client) => new Point(client.X - AutoScrollPosition.X, client.Y - AutoScrollPosition.Y);

        private object NodeAt(Point client) => _boxes.Where(b => b.Value.Contains(ToContent(client))).Select(b => b.Key).FirstOrDefault();

        private int StepAt(Point client) =>
            _graph == null ? 0 : Enumerable.Range(1, _graph.StepCount).FirstOrDefault(s => StepBox(s).Contains(ToContent(client)));

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Cursor = NodeAt(e.Location) is DeadlockSession || StepAt(e.Location) > 0 ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;
            var step = StepAt(e.Location);
            if (step > 0) StepClicked?.Invoke(step);
            else if (NodeAt(e.Location) is DeadlockSession session)
            {
                Selected = session;
                SessionClicked?.Invoke(session);
            }
        }

        #endregion

        #region Tooltip

        bool IToolTipControlClient.ShowToolTips => true;

        // A session's statement, coloured; the whole name of a lock's object and what its waiter calls it
        ToolTipControlInfo IToolTipControlClient.GetObjectInfo(Point point)
        {
            switch (NodeAt(point))
            {
                case DeadlockSession s when s.Statement.Length > 0: return GridTooltips.Markup(s, SyntaxHighlighter.ToTooltipMarkup(s.Statement), this);
                case DeadlockLock l: return new ToolTipControlInfo(l, string.Join("\n", new[] { l.ObjectName, l.Resource }.Where(t => t.Length > 0).DefaultIfEmpty(l.Name)));
                default: return null;
            }
        }

        #endregion

        #region Drawing

        private bool Reached(DeadlockLink link) => _step == 0 || link.Step <= _step;

        private bool Reached(object node) => _step == 0 || _graph.Links.Any(l => (l.Session == node || l.Lock == node) && Reached(l));

        // What is not reached yet: a quarter of its colour on the white
        private static Color Shade(Color colour, bool reached) =>
            reached ? colour : Color.FromArgb(255 - (255 - colour.R) / 4, 255 - (255 - colour.G) / 4, 255 - (255 - colour.B) / 4);

        private const TextFormatFlags TextFlags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.PreserveGraphicsTranslateTransform;

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Back);
            if (_graph == null) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TranslateTransform(AutoScrollPosition.X, AutoScrollPosition.Y);
            DrawSteps(g);
            foreach (var link in _graph.Links.OrderBy(Reached)) DrawArrow(g, link); // The reached ones over the faded
            foreach (var box in _boxes)
                if (box.Key is DeadlockSession s) DrawSession(g, box.Value, s);
                else DrawLock(g, box.Value, (DeadlockLock)box.Key);
            foreach (var link in _graph.Links.OrderBy(Reached)) DrawLabel(g, link);
        }

        private void DrawSteps(Graphics g)
        {
            for (var step = 1; step <= _graph.StepCount; step++)
                DrawNumber(g, StepBox(step), step, step == _graph.StepCount ? Victim : _graph.Links[step - 1].IsWait ? Waits : Holds, step == _step, _step == 0 || step <= _step);
            if (_step == 0) return; // The whole graph: no step to tell
            var left = StepBox(_graph.StepCount).Right + Px(10);
            TextRenderer.DrawText(g, _graph.StepText(_step), _bold, new Rectangle(left, 0, Math.Max(ClientSize.Width, AutoScrollMinSize.Width) - left, StripHeight),
                Ink, TextFlags | TextFormatFlags.EndEllipsis);
        }

        private void DrawNumber(Graphics g, Rectangle box, int step, Color colour, bool current, bool reached)
        {
            using (var fill = new SolidBrush(current ? colour : Back)) g.FillEllipse(fill, box);
            using (var pen = new Pen(Shade(colour, reached), Px(1.5))) g.DrawEllipse(pen, box);
            DrawCentred(g, step.ToString(), current ? _bold : _font, box, current ? Back : Shade(Ink, reached));
        }

        // The glyphs' own bounds in the middle of the box: a line's ascent and descent put a digit off centre
        private void DrawCentred(Graphics g, string text, Font font, Rectangle box, Color colour)
        {
            using (var path = new GraphicsPath())
            using (var move = new Matrix())
            using (var brush = new SolidBrush(colour))
            {
                path.AddString(text, font.FontFamily, (int)font.Style, font.SizeInPoints * DeviceDpi / 72, Point.Empty, StringFormat.GenericTypographic);
                var glyphs = path.GetBounds();
                move.Translate(box.X + (box.Width - glyphs.Width) / 2 - glyphs.X, box.Y + (box.Height - glyphs.Height) / 2 - glyphs.Y);
                path.Transform(move);
                g.FillPath(brush, path);
            }
        }

        private void DrawSession(Graphics g, Rectangle box, DeadlockSession s)
        {
            var on = Reached(s);
            var victimNow = s.IsVictim && _step == _graph.StepCount;
            // The victim filled as the grid fills its cell
            DrawBox(g, box, s == _selected ? Accent : s.IsVictim ? Victim : Border, s == _selected || victimNow ? 2.5 : 1, on, Px(3), s.IsVictim ? VictimBox : Box);
            DrawLine(g, box, 0, s.Name, _bold, Shade(Ink, on));
            var corner = LineOf(box, 0);
            DrawFigure(g, ref _waitIcon, Icons.Duration, Waited(s), corner.X, corner, on);
            DrawFigure(g, ref _logIcon, Icons.Writes, Logged(s), corner.Right - FigureWidth(Logged(s)), corner, on);
            if (s.Procedure.Length > 0) DrawLine(g, box, 1, s.Procedure, _font, Shade(Ink, on));
            DrawLine(g, box, LinesOf(s) - 1, StatementLine(s), _font, Shade(Ink, on));
        }

        private Image _waitIcon, _logIcon;

        // The icon, two spaces, the figure, from x on; the icon centred on the text's line, faded with it
        private void DrawFigure(Graphics g, ref Image icon, string name, string text, int x, Rectangle line, bool on)
        {
            if (text.Length == 0) return;
            var size = Px(16);
            if (icon == null) icon = StatementAlignmentView.RenderIcon(name, size);
            var at = new Rectangle(x, line.Y + (line.Height - size) / 2, size, size);
            if (on) g.DrawImage(icon, at);
            else using (var faded = new System.Drawing.Imaging.ImageAttributes())
            {
                faded.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix { Matrix33 = 0.25f });
                g.DrawImage(icon, at, 0, 0, icon.Width, icon.Height, GraphicsUnit.Pixel, faded);
            }
            var rest = new Rectangle(at.Right + TwoSpaces, line.Y, line.Right - at.Right, line.Height);
            TextRenderer.DrawText(g, text, _font, rest, Shade(Muted, on), TextFlags | TextFormatFlags.NoPadding);
        }

        private void DrawLock(Graphics g, Rectangle box, DeadlockLock l)
        {
            var on = Reached(l);
            DrawBox(g, box, Border, 1, on, Px(12), Box);
            DrawLine(g, box, 0, l.Kind, _font, Shade(Muted, on));
            DrawLine(g, box, 1, l.Name, _bold, Shade(Ink, on));
        }

        private void DrawBox(Graphics g, Rectangle box, Color border, double width, bool on, int radius, Color back)
        {
            using (var path = ThemeDrawing.RoundedRect(box, radius))
            using (var fill = new SolidBrush(Shade(back, on)))
            using (var pen = new Pen(Shade(border, on), (float)(width * DeviceDpi / 96)))
            {
                g.FillPath(fill, path);
                g.DrawPath(pen, path);
            }
        }

        private Rectangle LineOf(Rectangle box, int line) => new Rectangle(box.X + Px(8), box.Y + Px(6) + line * _font.Height, box.Width - Px(16), _font.Height);

        private void DrawLine(Graphics g, Rectangle box, int line, string text, Font font, Color colour) =>
            TextRenderer.DrawText(g, text, font, LineOf(box, line), colour, TextFlags | TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);

        // From box to box, a little off their borders; a session that holds a lock and waits for it has its two arrows
        // side by side
        private (PointF From, PointF To) LineOf(DeadlockLink link)
        {
            Rectangle from = _boxes[link.IsWait ? (object)link.Session : link.Lock], to = _boxes[link.IsWait ? (object)link.Lock : link.Session];
            PointF a = Centre(from), b = Centre(to);
            float dx = b.X - a.X, dy = b.Y - a.Y, length = (float)Math.Sqrt(dx * dx + dy * dy);
            if (length > 0 && _graph.Links.Any(l => l != link && l.Session == link.Session && l.Lock == link.Lock))
            {
                var aside = Px(26) / length;
                a = new PointF(a.X - dy * aside, a.Y + dx * aside);
                b = new PointF(b.X - dy * aside, b.Y + dx * aside);
            }
            PointF start = Edge(from, a, b), end = Edge(to, b, a);
            float x = end.X - start.X, y = end.Y - start.Y, span = (float)Math.Sqrt(x * x + y * y), gap = Px(4);
            if (span <= 4 * gap) return (start, end);
            x *= gap / span;
            y *= gap / span;
            return (new PointF(start.X + x, start.Y + y), new PointF(end.X - x, end.Y - y));
        }

        private static PointF Centre(Rectangle box) => new PointF(box.X + box.Width / 2f, box.Y + box.Height / 2f);

        // Where the line from a point inside the box leaves it
        private static PointF Edge(Rectangle box, PointF from, PointF to)
        {
            float dx = to.X - from.X, dy = to.Y - from.Y;
            var x = dx == 0 ? float.MaxValue : ((dx > 0 ? box.Right : box.Left) - from.X) / dx;
            var y = dy == 0 ? float.MaxValue : ((dy > 0 ? box.Bottom : box.Top) - from.Y) / dy;
            var part = Math.Max(0, Math.Min(1, Math.Min(x, y)));
            return new PointF(from.X + dx * part, from.Y + dy * part);
        }

        private void DrawArrow(Graphics g, DeadlockLink link)
        {
            var line = LineOf(link);
            using (var pen = new Pen(Shade(link.IsWait ? Waits : Holds, Reached(link)), Px(link.Step == _step ? 3 : 1.75)))
            using (var head = new AdjustableArrowCap(Px(4), Px(5)))
            {
                if (link.IsWait) pen.DashStyle = DashStyle.Dash;
                pen.CustomEndCap = head;
                g.DrawLine(pen, line.From, line.To);
            }
        }

        // Step in the middle of the arrow, mode beside it centred on the circle, away from the arrow's neighbour;
        // beside a slanted arrow moved off it, down where it rises away from the circle
        private void DrawLabel(Graphics g, DeadlockLink link)
        {
            var line = LineOf(link);
            var size = Px(20);
            var number = new Rectangle((int)((line.From.X + line.To.X - size) / 2), (int)((line.From.Y + line.To.Y - size) / 2), size, size);
            var on = Reached(link);
            var mode = TextRenderer.MeasureText(g, link.Mode, _bold, Size.Empty, TextFlags | TextFormatFlags.NoPadding);
            var left = number.X + size / 2 < Centre(_boxes[link.Lock]).X && _graph.Links.Any(l => l != link && l.Session == link.Session && l.Lock == link.Lock);
            var text = new Rectangle(left ? number.X - Px(5) - mode.Width : number.Right + Px(5), number.Y, mode.Width, size);
            float dx = line.To.X - line.From.X, dy = line.To.Y - line.From.Y;
            if (Math.Abs(dx) > 1)
            {
                // The arrow's height over the text's width, from the circle's centre (y down)
                float centre = number.X + size / 2f, slope = dy / dx, near = slope * (text.Left - centre), far = slope * (text.Right - centre);
                float half = mode.Height / 2f, clear = Px(3);
                if (slope * (text.Left + text.Width / 2f - centre) <= 0) text.Y += (int)Math.Ceiling(Math.Max(0, Math.Max(near, far) + clear + half));
                else text.Y -= (int)Math.Ceiling(Math.Max(0, half + clear - Math.Min(near, far)));
            }
            DrawCentred(g, link.Mode, _bold, text, Shade(Ink, on));
            DrawNumber(g, number, link.Step, link.IsWait ? Waits : Holds, link.Step == _step, on);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                GridTooltips.Shared.RemoveClientControl(this);
                _font.Dispose();
                _bold.Dispose();
                _waitIcon?.Dispose();
                _logIcon?.Dispose();
            }
            base.Dispose(disposing);
        }

        #endregion
    }
}
