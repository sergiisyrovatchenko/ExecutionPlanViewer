using ExecutionPlan.Core;
using ExecutionPlan.Core.Diagram;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ExecutionPlan.Render
{
    // The whole plan small with a frame over the view, as in SSMS; a long plan is cut into bands
    // Letting the frame go closes it; opened by a click it stays until a drag, Esc, the wheel or a click elsewhere
    internal sealed class DiagramNavigator : Form, IMessageFilter
    {
        #region Setup

        private const int Border = 1, MoveSlop = 3;
        private const int BandGap = 7;
        private const double WrapGain = 1.5; // Bands only when they show this many times more
        private const double MaxScale = 0.8, MinScale = 0.4; // Picture scale of a long plan
        private const double FitShare = 0.55; // Shown whole: at most this part of the diagram window's area
        private const double RoomShare = 0.55; // Otherwise this part of its width and height
        private static readonly Color FrameColor = Theme.NavigatorFrame.ToColor(); // No fill: hotspots show through
        private const double SizedAgainst = 25; // Spot sizes are relative to the hottest share, at least this %

        private readonly DiagramView _view;
        private readonly Bitmap _picture;
        private readonly double _scale; // Picture pixels per scroll pixel
        private readonly bool _rows; // Bands one under another (wide picture), else side by side
        private readonly int[] _cuts; // Band starts along the picture, then its end
        private readonly Size _shown; // All bands laid out
        private readonly Size _panel; // The diagram's window, the limit when wrapped
        private Form _owner;
        private bool _dragging, _moved;
        private bool _opening; // The opening press is still held; released without a move, it stays open
        private Point _pressAt;
        private PointF _grab; // Pointer offset from the frame's centre, picture pixels
        private Point _pan; // Scroll position of the bands

        public DiagramNavigator(DiagramView view, Bitmap picture, double scale)
        {
            _view = view;
            _picture = picture;
            _scale = scale;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = SystemColors.ControlDark;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            SetStyle(ControlStyles.Selectable, false); // Focus would deactivate the owner and close it
            var screen = Screen.FromControl(view).WorkingArea;
            _rows = picture.Width >= picture.Height;
            _panel = view.ClientSize;
            _cuts = Cuts(screen);
            _shown = Flip(new Size(Enumerable.Range(0, Bands).Max(k => _cuts[k + 1] - _cuts[k]), Bands * Stride - BandGap));
            var room = Room(screen, Bands > 1);
            ClientSize = new Size(Math.Min(_shown.Width, room.Width) + 2 * Border, Math.Min(_shown.Height, room.Height) + 2 * Border);
            KeepFrameInView(centre: true);
        }

        #endregion

        #region Bands

        private int Bands => _cuts.Length - 1;
        private int Stride => Flip(_picture.Size).Height + BandGap; // From one band to the next

        // X along the bands, Y across; the same call turns it back
        private PointF Flip(PointF p) => _rows ? p : new PointF(p.Y, p.X);
        private Size Flip(Size s) => _rows ? s : new Size(s.Height, s.Width);
        private Rectangle Flip(Rectangle r) => _rows ? r : new Rectangle(r.Y, r.X, r.Height, r.Width);
        private RectangleF Flip(RectangleF r) => _rows ? r : new RectangleF(r.Y, r.X, r.Height, r.Width);

        // Size limit: 9/10 of the screen; wrapped, the diagram's window or RoomShare of it
        private Size Room(Rectangle screen, bool wrapped) =>
            !wrapped ? new Size(screen.Width * 9 / 10, screen.Height * 9 / 10)
            : FitsWhole(_picture.Size, _panel) ? _panel : new Size((int)(_panel.Width * RoomShare), (int)(_panel.Height * RoomShare));

        // The largest scale whose bands fit the diagram's window; 1 when no bands are needed
        internal static double LongScale(Size whole, Rectangle screen, Size panel)
        {
            if (whole.Width <= screen.Width * 9 / 10 && whole.Height <= screen.Height * 9 / 10) return 1;
            for (var s = MaxScale; s >= MinScale - 1e-9; s -= 0.05)
                if (FitsWhole(new Size((int)Math.Ceiling(whole.Width * s), (int)Math.Ceiling(whole.Height * s)), panel)) return s;
            return MinScale;
        }

        // Tries every number of bands against the window and FitShare of its area
        private static bool FitsWhole(Size picture, Size panel)
        {
            var rows = picture.Width >= picture.Height;
            int length = rows ? picture.Width : picture.Height, thick = rows ? picture.Height : picture.Width;
            int along = rows ? panel.Width : panel.Height, across = rows ? panel.Height : panel.Width;
            for (var n = 1; n <= 200; n++)
            {
                double band = Math.Ceiling(length / (double)n) * 1.08, total = n * (thick + BandGap) - BandGap; // A cut moves up to 8 %
                if (total > across) return false;
                if (band <= along && band * total <= FitShare * panel.Width * panel.Height) return true;
            }
            return false;
        }

        // As many bands as show the most, each cut where the least is drawn
        private int[] Cuts(Rectangle screen)
        {
            var size = Flip(_picture.Size);
            Size whole = Flip(Room(screen, false)), wrapped = Flip(Room(screen, true));
            double Part(int n, Size room) =>
                Math.Min(1, (double)room.Width * n / size.Width) * Math.Min(1, (double)room.Height / (n * (size.Height + BandGap) - BandGap));
            int bands = 1;
            var most = Part(1, whole) * WrapGain;
            for (var n = 2; n <= 200 && (n - 1) * (size.Height + BandGap) < wrapped.Height; n++)
                if (Part(n, wrapped) > most) { bands = n; most = Part(n, wrapped); }
            // Still too large: bands as long as the window, scrolled only across
            if (bands > 1 && most < 1) bands = Math.Min(200, Math.Max(bands, (size.Width + wrapped.Width - 1) / wrapped.Width));
            var cuts = new int[bands + 1];
            cuts[bands] = size.Width;
            if (bands == 1) return cuts;
            var ink = Ink();
            double even = (double)size.Width / bands, reach = even * 0.08;
            for (var k = 1; k < bands; k++)
            {
                var at = (int)(k * even);
                for (var x = Math.Max(cuts[k - 1] + 1, (int)(k * even - reach)); x <= Math.Min(size.Width - 1, (int)(k * even + reach)); x++)
                    if (ink[x] < ink[at]) at = x;
                cuts[k] = at;
            }
            return cuts;
        }

        // Drawn pixels across the picture at each point along it
        private int[] Ink()
        {
            var ink = new int[Flip(_picture.Size).Width];
            var data = _picture.LockBits(new Rectangle(Point.Empty, _picture.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            try
            {
                var row = new int[_picture.Width];
                var back = DiagramColors.Back.ToArgb();
                for (var y = 0; y < _picture.Height; y++)
                {
                    Marshal.Copy(data.Scan0 + y * data.Stride, row, 0, row.Length);
                    for (var x = 0; x < row.Length; x++) if (row[x] != back) ink[_rows ? x : y]++;
                }
            }
            finally { _picture.UnlockBits(data); }
            return ink;
        }

        private int BandOf(float along)
        {
            var k = 1;
            while (k < Bands && along >= _cuts[k]) k++;
            return k - 1;
        }

        // From the shown bands to the picture, kept inside the band
        private PointF InPicture(PointF shown)
        {
            var q = Flip(shown);
            var k = Math.Max(0, Math.Min(Bands - 1, (int)Math.Floor(q.Y / Stride)));
            var along = q.X;
            if (k > 0) along = Math.Max(0, along);
            if (k < Bands - 1) along = Math.Min(_cuts[k + 1] - _cuts[k], along);
            return Flip(new PointF(along + _cuts[k], q.Y - k * Stride));
        }

        // The part of a rectangle shown in band k, or empty
        private RectangleF Piece(int k, RectangleF along)
        {
            float from = k == 0 ? along.Left : Math.Max(along.Left, _cuts[k]), to = k == Bands - 1 ? along.Right : Math.Min(along.Right, _cuts[k + 1]);
            return to <= from ? RectangleF.Empty : Flip(new RectangleF(from - _cuts[k], along.Top + k * Stride, to - from, along.Height));
        }

        #endregion

        #region Frame

        private Size Viewport => new Size(ClientSize.Width - 2 * Border, ClientSize.Height - 2 * Border);

        // Keeps the frame's central piece in view; centre: in the middle
        private void KeepFrameInView(bool centre)
        {
            var f = Frame();
            var p = Piece(BandOf(Flip(Centre(f)).X), Flip(f));
            var vp = Viewport;
            int Pan(int pan, float lo, float hi, int size, int shown)
            {
                if (centre) pan = (int)((lo + hi - size) / 2);
                else if (hi - lo > size || lo < pan) pan = (int)lo;
                else if (hi > pan + size) pan = (int)Math.Ceiling(hi - size);
                return Math.Max(0, Math.Min(shown - size, pan));
            }
            _pan = new Point(Pan(_pan.X, p.Left, p.Right, vp.Width, _shown.Width), Pan(_pan.Y, p.Top, p.Bottom, vp.Height, _shown.Height));
        }

        protected override bool ShowWithoutActivation => true;

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0021 /* WM_MOUSEACTIVATE */) { m.Result = (IntPtr)3 /* MA_NOACTIVATE */; return; }
            base.WndProc(ref m);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x08000000 | 0x00000080; // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW: no focus, not in Alt+Tab
                cp.ClassStyle |= 0x00020000; // CS_DROPSHADOW
                return cp;
            }
        }

        // The frame opens centred on the pointer; dragging: the button is still down
        public void Open(Point pointer, bool dragging)
        {
            var centre = ToClient(ToShown(Centre(Frame())));
            var area = Screen.FromPoint(pointer).WorkingArea;
            var x = Math.Max(area.Left, Math.Min(area.Right - Width, pointer.X - (int)centre.X));
            var y = Math.Max(area.Top, Math.Min(area.Bottom - Height, pointer.Y - (int)centre.Y));
            Location = new Point(x, y);
            _owner = _view.FindForm();
            if (_owner != null) _owner.Deactivate += OnOwnerDeactivate;
            Application.AddMessageFilter(this);
            Show(_owner);
            if (dragging) { _opening = true; StartDrag(PointToClient(pointer), jump: false); }
        }

        // The diagram's view in picture pixels
        private RectangleF Frame()
        {
            var v = _view.ViewInScroll;
            var r = new RectangleF((float)(v.X * _scale), (float)(v.Y * _scale), (float)(v.Width * _scale), (float)(v.Height * _scale));
            // The window may be larger than the diagram
            r.Intersect(new RectangleF(PointF.Empty, _picture.Size));
            if (r.Width < 4) r.Inflate((4 - r.Width) / 2, 0);
            if (r.Height < 4) r.Inflate(0, (4 - r.Height) / 2);
            return r;
        }

        // A piece per band the frame reaches, in client pixels
        private List<RectangleF> FramePieces()
        {
            var f = Flip(Frame());
            var pieces = new List<RectangleF>();
            for (var k = 0; k < Bands; k++)
            {
                var p = Piece(k, f);
                if (p.IsEmpty) continue;
                p.Offset(Border - _pan.X, Border - _pan.Y);
                pieces.Add(p);
            }
            return pieces;
        }

        private static PointF Centre(RectangleF r) => new PointF(r.X + r.Width / 2, r.Y + r.Height / 2);
        private PointF ToShown(PointF picture) { var q = Flip(picture); var k = BandOf(q.X); return Flip(new PointF(q.X - _cuts[k], q.Y + k * Stride)); }
        private PointF ToClient(PointF shown) => new PointF(shown.X + Border - _pan.X, shown.Y + Border - _pan.Y);
        private PointF FromClient(Point at) => new PointF(at.X - Border + _pan.X, at.Y - Border + _pan.Y);

        // jump: a press outside the frame moves it there first
        private void StartDrag(Point at, bool jump)
        {
            var centre = Centre(Frame());
            var p = InPicture(FromClient(at));
            jump = jump && !FramePieces().Any(f => f.Contains(at));
            _grab = jump ? PointF.Empty : new PointF(p.X - centre.X, p.Y - centre.Y);
            _dragging = true;
            _moved = false;
            _pressAt = at;
            Capture = true;
            if (jump) MoveFrameTo(at);
        }

        // Scrolls the diagram so that the frame follows the pointer
        private void MoveFrameTo(Point at)
        {
            var v = _view.ViewInScroll;
            var p = InPicture(FromClient(at));
            var cx = (p.X - _grab.X) / _scale;
            var cy = (p.Y - _grab.Y) / _scale;
            _view.ScrollTo(new Point((int)Math.Round(cx - v.Width / 2.0), (int)Math.Round(cy - v.Height / 2.0)));
            KeepFrameInView(centre: false);
            Invalidate();
            Update();
        }

        #endregion

        #region Mouse

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && !_dragging) StartDrag(e.Location, jump: true);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!_dragging) return;
            if (!_moved && Math.Abs(e.X - _pressAt.X) <= MoveSlop && Math.Abs(e.Y - _pressAt.Y) <= MoveSlop) return;
            _moved = true;
            MoveFrameTo(e.Location);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (!_dragging || e.Button != MouseButtons.Left) return;
            _dragging = false;
            Capture = false;
            // Opened by a click: stays
            var stay = _opening && !_moved;
            _opening = false;
            if (!stay) Close();
        }

        private void CloseSoon()
        {
            if (IsHandleCreated && !IsDisposed) BeginInvoke((Action)(() => { if (!IsDisposed) Close(); }));
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (_dragging && !Capture) Close(); // Capture lost: Alt+Tab, a system dialog
        }

        #endregion

        #region Painting and closing

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var vp = new Rectangle(Border, Border, Viewport.Width, Viewport.Height);
            g.SetClip(vp);
            var thick = Flip(_picture.Size).Height;
            if (Bands > 1)
                using (var back = new SolidBrush(DiagramColors.Back)) g.FillRectangle(back, vp);
            using (var rule = new Pen(DiagramColors.TipRule))
                for (var k = 0; k < Bands; k++)
                {
                    var length = _cuts[k + 1] - _cuts[k];
                    var shown = Flip(new Rectangle(0, k * Stride, length, thick));
                    shown.Offset(Border - _pan.X, Border - _pan.Y);
                    if (shown.IntersectsWith(e.ClipRectangle))
                        g.DrawImage(_picture, shown, Flip(new Rectangle(_cuts[k], 0, length, thick)), GraphicsUnit.Pixel);
                    if (k == 0) continue;
                    var across = k * Stride - BandGap / 2 - 1; // Line in the gap before the band
                    g.DrawLine(rule, ToClient(Flip(new PointF(0, across))), ToClient(Flip(new PointF(Flip(_shown).Width, across))));
                }
            using (var pen = new Pen(FrameColor, 2))
                foreach (var f in FramePieces()) g.DrawRectangle(pen, f.X + 1, f.Y + 1, Math.Max(1, f.Width - 2), Math.Max(1, f.Height - 2));
        }

        // A click elsewhere, Esc or the wheel closes it; the click still reaches its target
        public bool PreFilterMessage(ref Message m)
        {
            switch (m.Msg)
            {
                case 0x0201: case 0x0204: case 0x0207: // WM_LBUTTONDOWN, WM_RBUTTONDOWN, WM_MBUTTONDOWN
                case 0x00A1: case 0x00A4: case 0x00A7: // Same on the non-client area
                    if (m.HWnd != Handle) CloseSoon();
                    return false;
                case 0x020A: case 0x020E: // WM_MOUSEWHEEL, WM_MOUSEHWHEEL
                    CloseSoon();
                    return false;
                case 0x0100: // WM_KEYDOWN
                    if ((Keys)(int)m.WParam == Keys.Escape) { Close(); return true; }
                    return false;
            }
            return false;
        }

        private void OnOwnerDeactivate(object sender, EventArgs e) => CloseSoon();

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            Application.RemoveMessageFilter(this);
            if (_owner != null) _owner.Deactivate -= OnOwnerDeactivate;
            base.OnFormClosed(e); // A modeless form is disposed after this
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _picture.Dispose();
            base.Dispose(disposing);
        }

        #endregion

        #region Hotspots

        // Circles in bar colours, area by share, the hottest drawn last; radii in picture pixels
        internal static void DrawHotspots(Graphics g, DiagramContent content, double scale, float maxRadius, float minRadius)
        {
            var parts = DiagramLayout.HeatWeights(content.Blocks.Select(b => b.Statement).ToList());
            var spots = new List<(DiagramContent.Block Block, DiagramLayout.Hotspot Spot, Color Colour)>();
            foreach (var b in content.Blocks)
                foreach (var s in DiagramLayout.Hotspots(b.Layout, parts[b.Statement]))
                    if (DiagramColors.ShareBars.TryGetValue(s.Kind, out var colour)) spots.Add((b, s, colour));
            if (spots.Count == 0) return;
            var hottest = Math.Max(SizedAgainst, spots.Max(s => s.Spot.Share));
            g.SmoothingMode = SmoothingMode.AntiAlias;
            foreach (var (b, s, colour) in spots.OrderBy(x => x.Spot.Share))
            {
                var r = Math.Max(minRadius, (float)(maxRadius * Math.Sqrt(s.Share / hottest)));
                float cx = (float)((DiagramContent.Padding + s.X) * scale), cy = (float)((b.CanvasTop + s.Y) * scale);
                var box = new RectangleF(cx - r, cy - r, 2 * r, 2 * r);
                using (var fill = new SolidBrush(Color.FromArgb(230, colour))) g.FillEllipse(fill, box);
                using (var pen = new Pen(Shade(colour, 0.65), 1.5f)) g.DrawEllipse(pen, box);
            }
        }

        private static Color Shade(Color c, double f) => Color.FromArgb((int)(c.R * f), (int)(c.G * f), (int)(c.B * f));

        #endregion
    }
}
