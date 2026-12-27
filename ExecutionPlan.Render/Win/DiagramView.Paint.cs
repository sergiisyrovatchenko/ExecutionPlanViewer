using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using ExecutionPlan.Core;
using ExecutionPlan.Core.Diagram;

namespace ExecutionPlan.Render
{
    // Paints what is in view: blocks, nodes, arrows, texts
    public sealed partial class DiagramView
    {
        #region Painting

        // Update region at WM_PAINT; null when it is one rectangle
        private Rectangle[] _updateRects;

        protected override void WndProc(ref Message m)
        {
            switch (m.Msg)
            {
                case 0x0084 /* WM_NCHITTEST */:
                    base.WndProc(ref m);
                    if (CornerOnScreen().Contains(ScreenPoint(m.LParam))) m.Result = (IntPtr)18 /* HTBORDER: a press comes as WM_NCLBUTTONDOWN */;
                    return;
                case 0x00A1 /* WM_NCLBUTTONDOWN */:
                case 0x00A3 /* WM_NCLBUTTONDBLCLK */:
                    if (CornerOnScreen().Contains(ScreenPoint(m.LParam))) { OpenNavigator(); return; }
                    break;
                case 0x0085 /* WM_NCPAINT */:
                    base.WndProc(ref m);
                    PaintCorner();
                    return;
            }
            if (m.Msg != 0x000F /* WM_PAINT */) base.WndProc(ref m);
            else
            {
                _updateRects = UpdateRects();
                var started = Stopwatch.GetTimestamp();
                try { base.WndProc(ref m); }
                finally { _updateRects = null; }
                if (_content != null) CountFrame((Stopwatch.GetTimestamp() - started) * 1000.0 / Stopwatch.Frequency);
            }
            // Scroll bars paint over the corner button
            if (m.Msg == 0x000F || m.Msg == 0x0114 /* WM_HSCROLL */ || m.Msg == 0x0115 /* WM_VSCROLL */) PaintCorner();
        }

        // Last frame times in ms, newest last, for the status bar
        private readonly Queue<double> _frames = new Queue<double>();
        private const int FramesKept = 30;
        public double[] FrameTimes => _frames.ToArray();
        // Only frames with a diagram
        public long FramesPainted { get; private set; }

        private void CountFrame(double ms)
        {
            if (_frames.Count == FramesKept) _frames.Dequeue();
            _frames.Enqueue(ms);
            FramesPainted++;
            FramePainted?.Invoke();
        }

        // A drag-pan uncovers an L whose bounding box is nearly the whole window
        private Rectangle[] UpdateRects()
        {
            var hrgn = NativeMethods.CreateRectRgn(0, 0, 0, 0);
            try
            {
                if (NativeMethods.GetUpdateRgn(Handle, hrgn, false) != 3 /* COMPLEXREGION */) return null;
                using (var region = Region.FromHrgn(hrgn))
                using (var identity = new Matrix())
                {
                    var scans = region.GetRegionScans(identity);
                    if (scans.Length < 2 || scans.Length > 8) return null; // Many pieces: one pass is cheaper
                    return scans.Select(Rectangle.Round).ToArray();
                }
            }
            finally { NativeMethods.DeleteObject(hrgn); }
        }

        private static class NativeMethods
        {
            [DllImport("gdi32.dll")]
            public static extern IntPtr CreateRectRgn(int left, int top, int right, int bottom);

            [DllImport("gdi32.dll")]
            public static extern bool DeleteObject(IntPtr obj);

            [DllImport("user32.dll")]
            public static extern int GetUpdateRgn(IntPtr hwnd, IntPtr hrgn, bool erase);

            [StructLayout(LayoutKind.Sequential)]
            public struct RECT { public int Left, Top, Right, Bottom; }

            [DllImport("user32.dll")]
            public static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);

            [DllImport("user32.dll")]
            public static extern IntPtr GetWindowDC(IntPtr hwnd);

            [DllImport("user32.dll")]
            private static extern int GetSystemMetricsForDpi(int index, int dpi);

            // At the monitor's scale; Windows before 10 1607 takes the fallback
            public static int Metric(int index, int dpi, int fallback)
            {
                try { var v = GetSystemMetricsForDpi(index, dpi); return v > 0 ? v : fallback; }
                catch (EntryPointNotFoundException) { return fallback; }
            }

            [DllImport("user32.dll")]
            public static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var parts = _updateRects;
            if (parts == null) { PaintArea(e.Graphics, e.ClipRectangle); return; }
            foreach (var part in parts)
            {
                var r = Rectangle.Intersect(part, e.ClipRectangle);
                if (r.Width <= 0 || r.Height <= 0) continue;
                var state = e.Graphics.Save();
                e.Graphics.SetClip(r);
                PaintArea(e.Graphics, r);
                e.Graphics.Restore(state);
            }
        }

        // The caller clips the Graphics to clip, in client pixels
        internal void PaintArea(Graphics g, Rectangle clip)
        {
            g.Clear(BackColor);
            if (_content == null) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TranslateTransform(Origin.X, Origin.Y);
            g.ScaleTransform((float)S, (float)S);
            _ox = _oy = 0;
            _paintArea = _thumbScale > 0 ? clip : Rectangle.Intersect(clip, ClientRectangle);
            var vis = new RectangleF((float)((clip.X - Origin.X) / S), (float)((clip.Y - Origin.Y) / S), (float)(clip.Width / S), (float)(clip.Height / S));
            var mode = EffectiveCostMode;
            foreach (var b in _content.Blocks)
            {
                if (b.Top > vis.Bottom || b.Bottom < vis.Top) continue;
                // Header: figures, then text lines
                var y = b.Top + DiagramContent.HeaderTop;
                DrawFigures(g, b, y);
                y += b.FiguresHeight;
                for (var i = 0; i < b.Header.Count; i++)
                {
                    var x = DiagramContent.Padding + DiagramContent.HeaderLeft;
                    DrawText(b.Header[i].Key, DiagramFonts.Header, b.Header[i].Value, x, y, DiagramContent.HeaderLine);
                    y += DiagramContent.HeaderLine + 1;
                }
                // Canvas: nodes, then arrows over them
                var state = g.Save();
                g.TranslateTransform((float)DiagramContent.Padding, (float)b.CanvasTop);
                _ox = DiagramContent.Padding;
                _oy = b.CanvasTop;
                var cv = new RectangleF(vis.X - (float)DiagramContent.Padding, vis.Y - (float)b.CanvasTop, vis.Width, vis.Height);
                var selected = SelectedIn(b);
                var flash = b.Statement.Index == _flashStatement ? NodeOf(b, _flashNode) : null;
                var flashColour = flash == null ? null : FlashColour;
                // A node draws a little past its box: skipped, it would leave an old edge after a scroll
                foreach (var n in b.Layout.Nodes)
                    if (n.BoxBottom + NodeOverhang >= cv.Top && n.BoxTop - NodeOverhang <= cv.Bottom && n.Left - n.Wide <= cv.Right && n.Left + n.Wide + 120 >= cv.Left)
                        DrawNode(g, b, n, mode, ReferenceEquals(n, selected), ReferenceEquals(n, flash) ? flashColour : null);
                // Borders first, so none cuts through a merging arrow
                _visibleArrows.Clear();
                foreach (var a in b.Layout.Arrows)
                    if (ArrowBounds(a).IntersectsWith(cv)) _visibleArrows.Add(a);
                foreach (var a in _visibleArrows) DrawArrowBorder(g, a);
                foreach (var a in _visibleArrows) DrawArrow(g, a);
                foreach (var a in _visibleArrows) DrawArrowLabels(a);
                if (!Tiny(DiagramLayout.ToggleSize))
                    foreach (var a in _visibleArrows) // Over the arrows
                    {
                        if (a.Toggle != null) DrawToggle(g, a.Child, ToggleRect(a), a.Child.IsStub);
                        for (var k = 0; a.Hidden != null && k < a.Hidden.Count; k++) DrawToggle(g, a.Hidden[k], HiddenRect(a, k), true);
                    }
                DrawSpans(g); // Over the arrows too
                g.Restore(state);
                _ox = _oy = 0;
            }
            // One Direct2D session for all texts: each costs ~2.5 ms for a window
            // Last is safe only because the layout keeps the arrows clear of the texts
            _text.Flush(g, _paintArea, _thumbScale > 0 ? _paintArea : ClientRectangle);
        }

        // How far a node draws past its box
        private const float NodeOverhang = 6;

        // With the labels, or a scroll would leave them half drawn
        private static RectangleF ArrowBounds(DiagramArrow a)
        {
            double l = a.TipX, r = a.EndX, t = Math.Min(Math.Min(a.TipY, a.EndY) - 20, a.RowsLabelBaseline - 16), btm = Math.Max(a.TipY, a.EndY) + 20;
            return new RectangleF((float)(l - 80), (float)t, (float)(r - l + 80), (float)(btm - t));
        }

        #endregion

        #region Text

        // Text by DirectWrite at the final size: scaled GDI+ text was blurred, GDI text too heavy

        // Halves always up: Math.Round's to-even would shift the seam of a scrolled strip
        private int DevX(double x) => Snap((_ox + x) * S) + Origin.X;
        private int DevY(double y) => Snap((_oy + y) * S) + Origin.Y;
        private static int Snap(double v) => (int)Math.Floor(v + 0.5);
        // 1/64 px steps are exact in float: the same subpixel position at every scroll
        private float DevXf(double x) => TextX((_ox + x) * S);
        private float TextX(double canvasDeviceX) => (float)(Math.Round(canvasDeviceX * 64) / 64 + Origin.X);

        // At the current scale: 11 px at 150 % is a 16.5 px font
        private DWriteFont DeviceFont(FontSpec font)
        {
            if (Math.Abs(_deviceScale - S) > 1e-9)
            {
                _text.ForgetLayouts(); // Made with these fonts
                foreach (var f in _deviceFonts.Values) f.Dispose();
                _deviceFonts.Clear();
                _deviceWidths.Clear();
                _deviceScale = S;
            }
            if (!_deviceFonts.TryGetValue(font, out var dev))
                _deviceFonts[font] = dev = new DWriteFont(font.Face, (float)(font.Px * S), font.Weight);
            return dev;
        }

        private float DeviceWidth(string text, DWriteFont dev)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            if (!_deviceWidths.TryGetValue(dev, out var cache)) _deviceWidths[dev] = cache = new Dictionary<string, float>(StringComparer.Ordinal);
            if (!cache.TryGetValue(text, out var w)) cache[text] = w = _text.Width(text, dev); // Keeps the layout for drawing
            return w;
        }

        // As the browser places it: glyphs centred in the line, the baseline on a whole pixel
        private float Baseline(DWriteFont dev, double top, double lineH)
        {
            var asc = Math.Round(dev.Ascent);
            var glyphs = asc + Math.Round(dev.Descent);
            return (float)(DevY(top) + Math.Floor((lineH * S - glyphs) / 2) + asc);
        }

        // Queued until the end of PaintArea; diagram pixels
        private void DrawText(string text, FontSpec font, Color colour, double x, double top, double lineH)
        {
            if (string.IsNullOrEmpty(text) || IsDust(font)) return;
            var dev = DeviceFont(font);
            _text.Add(text, dev, colour, DevXf(x), Baseline(dev, top, lineH));
        }

        // The header's first line: icons and values
        private void DrawFigures(Graphics g, DiagramContent.Block b, double top)
        {
            if (_thumbScale > 0) return;
            var px = (int)Math.Round(DiagramContent.FigureIcon * S);
            var iconTop = top + (DiagramContent.FigureLine - DiagramContent.FigureIcon) / 2;
            foreach (var (f, x, _) in FiguresOf(b))
            {
                if (px > 0) DrawImage(g, SvgIcon.Picture(f.Kind.ToString(), px), new RectangleF((float)x, (float)iconTop, (float)DiagramContent.FigureIcon, (float)DiagramContent.FigureIcon), false);
                DrawText(f.Text, DiagramFonts.Header, DiagramColors.Header, x + DiagramContent.FigureIcon + DiagramContent.FigureIconGap, top, DiagramContent.FigureLine);
            }
        }

        // The header's figures with their places, icon and value, in the content's pixels
        private IEnumerable<(StatementFigure Figure, double Left, double Width)> FiguresOf(DiagramContent.Block b)
        {
            var x = DiagramContent.Padding + DiagramContent.HeaderLeft;
            foreach (var f in b.Figures)
            {
                var width = DiagramContent.FigureIcon + DiagramContent.FigureIconGap + W(f.Text, DiagramFonts.Header);
                yield return (f, x, width);
                x += width + DiagramContent.FigureGap;
            }
        }

        private void DrawCentred(string text, FontSpec font, Color colour, double cx, double top, double lineH)
        {
            if (string.IsNullOrEmpty(text) || IsDust(font)) return;
            DrawText(text, font, colour, cx - W(text, font) / 2, top, lineH);
        }

        // Text width in diagram pixels
        // Dust is measured at 100 %: a thumbnail's fonts would evict the screen's
        private double W(string text, FontSpec font) => IsDust(font) ? _measurer.Width(text, font) : DeviceWidth(text, DeviceFont(font)) / S;

        #endregion

        #region Nodes

        // Smaller text is grey dust, not drawn: at 10 % it cost a large plan ~9 MB a frame
        private const double DustPx = 2;

        private bool IsDust(FontSpec font) => _thumbScale > 0 || font.Px * S < DustPx;

        private static Color Fade(Color c, bool notRun) => notRun ? Color.FromArgb((int)Math.Round(c.A * DiagramColors.NotRunOpacity), c) : c;

        private void DrawNode(Graphics g, DiagramContent.Block b, DiagramNode n, string mode, bool selected, Color? flash)
        {
            var op = n.Operator;
            var notRun = n.NotRun;
            var thumbnail = _thumbScale > 0;
            if (!thumbnail && _markOf?.Invoke(n) is Color mark) // Under everything, the flash too
            {
                var frame = MarkFrame(b, n);
                FillRounded(g, mark, frame, 5);
                DrawRounded(g, PenOf(Color.FromArgb(Math.Min(255, mark.A * 2), DiagramColors.ShareBarOutline(mark)), 1), frame, 5);
            }
            if (!thumbnail && flash.HasValue) FillRounded(g, flash.Value, NodeFrame(n), 6);
            if (!thumbnail && selected) DrawRounded(g, PenOf(DiagramColors.Frame, 2), IconFrame(n), 4);

            // A thumbnail draws only the icon: the rest would be specks
            var iconRect = new RectangleF((float)n.IconLeft, (float)n.IconTop, (float)DiagramLayout.IconSize, (float)DiagramLayout.IconSize);
            if (n.IsStub)
            {
                DrawRounded(g, PenOf(Fade(DiagramColors.Stub, notRun), 1, dashed: true), new RectangleF(iconRect.X + 0.5f, iconRect.Y + 0.5f, iconRect.Width - 1, iconRect.Height - 1), 6);
                DrawCentred("…", DiagramFonts.Ellipsis, Fade(DiagramColors.Stub, notRun), iconRect.X + iconRect.Width / 2, iconRect.Y + 4, 21);
            }
            else DrawImage(g, DiagramPictures.IconOf(n.IconKey), iconRect, notRun);
            if (thumbnail) return;
            if (!Tiny(DiagramLayout.ToggleSize))
            {
                if (n.Badge.HasValue) DrawImage(g, DiagramPictures.OverlayOf(n.Badge.Value), new RectangleF(iconRect.X - 5, iconRect.Y + 17, 18, 18), notRun);
                if (n.Parallel) DrawImage(g, DiagramPictures.OverlayOf(DiagramIcons.Overlay.Parallelism), new RectangleF(iconRect.X + 20, iconRect.Y + 18, 16, 16), notRun);
                if (n.Batch) DrawImage(g, DiagramPictures.OverlayOf(DiagramIcons.Overlay.Batch), new RectangleF(iconRect.X + 20, iconRect.Y - 2, 14, 14), notRun);
                if (n.HasToggle) DrawToggle(g, n, ToggleRect(n), n.IsStub);
            }

            // Share above an operator, estimated cost above the statement
            if (op != null)
            {
                var pct = _cumulativeCosts ? n.TotalPct(mode) : n.SharePct(mode);
                var text = pct.HasValue ? PercentText(pct.Value) : "–";
                var w = W(text, DiagramFonts.NodeBold) + 8;
                var x = n.CenterX - w / 2;
                var top = LabelTop(n) - 1;
                var part = _cumulativeCosts ? n.TotalShade(mode) : n.ShareShade(mode);
                var shade = Tint(DiagramCostMode.Kind(mode), part); // Deeper the closer to the statement's highest share
                if (shade.HasValue) Span(Fade(shade.Value, notRun), SpanBox(DiagramFonts.NodeBold, x, w, top, DiagramLayout.LineHeight, DiagramLayout.LineHeight), 3, part >= FrameFrom);
                DrawText(text, DiagramFonts.NodeBold, Fade(DiagramColors.CostText, notRun), x + 4, top, DiagramLayout.LineHeight);
            }
            else DrawCentred(Figures.Cost(b.Statement.SubtreeCost), DiagramFonts.NodeBold, DiagramColors.CostText, n.CenterX, LabelTop(n), DiagramLayout.LineHeight);

            var ink = Fade(DiagramColors.Text, notRun);
            // Beside the icon: alias, reads under it; either alone in the middle
            var reads = Tint(ShareKind.Reads, n.ReadsShade);
            var beside = n.ReadsBeside ? n.ReadsText : null;
            if (n.Alias != null) DrawText(n.Alias, DiagramFonts.Node, ink, n.IconRight + 7, n.IconCenterY - (beside != null ? 14 : 6.5), 13);
            if (beside != null) DrawSpanLine(beside, n.IconRight + 7 + (reads.HasValue ? 3 : 0), n.IconCenterY - (n.Alias != null ? 0 : 7.5), ink, reads, n.ReadsShade, notRun);

            var nameTop = n.Top + DiagramLayout.NodePad + DiagramLayout.IconSize + DiagramLayout.NameGap;
            DrawCentred(n.Label, DiagramFonts.Node, ink, n.CenterX, nameTop, DiagramLayout.LineHeight);
            if (n.Label2 != null) DrawCentred(n.Label2, DiagramFonts.Node, ink, n.CenterX, nameTop + DiagramLayout.LineHeight, DiagramLayout.LineHeight);

            // Under the node: duration, CPU, reads of an operator with inputs
            var lineTop = n.Top + n.Height;
            if (n.DurationText != null)
            {
                DrawStatLine(n.DurationText, n.CenterX, lineTop, ink, Tint(ShareKind.Duration, n.DurationShade), n.DurationShade, notRun);
                lineTop += DiagramLayout.StatLineHeight;
            }
            if (n.CpuText != null)
            {
                DrawStatLine(n.CpuText, n.CenterX, lineTop, Fade(DiagramColors.Cpu, notRun), Tint(ShareKind.Cpu, n.CpuShade), n.CpuShade, notRun);
                lineTop += DiagramLayout.StatLineHeight;
            }
            if (n.ReadsText != null && !n.ReadsBeside) DrawStatLine(n.ReadsText, n.CenterX, lineTop, ink, reads, n.ReadsShade, notRun);
        }

        // Percent texts, made once instead of in every frame
        private readonly Dictionary<double, string> _percentTexts = new Dictionary<double, string>();

        private string PercentText(double pct)
        {
            var key = Figures.RoundPercent(pct);
            if (!_percentTexts.TryGetValue(key, out var text)) _percentTexts[key] = text = Figures.Percent(pct);
            return text;
        }

        // Under two device pixels
        private bool Tiny(double size) => size * S < 2;

        // "−" folds, "+" unfolds a stub or shows hidden operators
        // The sign is two bars: a font's minus and plus sit below the circle's centre
        private void DrawToggle(Graphics g, DiagramNode n, RectangleF r, bool plus)
        {
            if (_thumbScale > 0) return;
            var hot = ReferenceEquals(n, _hotToggle);
            // On a whole device pixel, to keep the sign sharp
            r.Location = new PointF((float)((DevX(r.X) - Origin.X) / S - _ox), (float)((DevY(r.Y) - Origin.Y) / S - _oy));
            var box = new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1);
            g.FillEllipse(BrushOf(hot ? DiagramColors.ToggleHoverBack : DiagramColors.ToggleBack), box);
            g.DrawEllipse(PenOf(hot ? DiagramColors.ToggleHoverBorder : DiagramColors.ToggleBorder, 1), box);
            float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2, half = ToggleSign / 2f;
            var ink = BrushOf(DiagramColors.ToggleText);
            g.FillRectangle(ink, cx - half, cy - 0.5f, ToggleSign, 1);
            if (plus) g.FillRectangle(ink, cx - 0.5f, cy - half, 1, ToggleSign);
        }

        private const float ToggleSign = 7; // Length of the sign's bars

        // Under the node, centred on cx
        private void DrawStatLine(string text, double cx, double top, Color colour, Color? shade, double? part, bool notRun)
        {
            DrawSpanLine(text, cx - W(text, DiagramFonts.Small) / 2, top, colour, shade, part, notRun);
        }

        // Small text on its background, if any
        private void DrawSpanLine(string text, double left, double top, Color colour, Color? shade, double? part, bool notRun)
        {
            if (shade.HasValue)
            {
                var w = W(text, DiagramFonts.Small);
                Span(Fade(shade.Value, notRun), SpanBox(DiagramFonts.Small, left - 3, w + 6, top, DiagramLayout.StatLineHeight), 3, part >= FrameFrom);
            }
            DrawText(text, DiagramFonts.Small, colour, left, top, DiagramLayout.StatLineHeight);
        }

        // Reused for every rounded shape: else hundreds of native objects per frame
        private readonly GraphicsPath _path = new GraphicsPath();

        // Coloured backgrounds of node texts, drawn over the arrows; deep ones have a border
        private readonly List<(Color Fill, RectangleF Box, float Radius, bool Framed)> _spans = new List<(Color, RectangleF, float, bool)>();
        private const double FrameFrom = 0.1;

        private void Span(Color colour, RectangleF r, float radius, bool framed) => _spans.Add((colour, r, radius, framed));

        // On whole screen pixels, so the border stays crisp at any zoom
        // Resets the transform: the caller restores it
        private void DrawSpans(Graphics g)
        {
            if (_spans.Count == 0) return;
            g.ResetTransform();
            float s0 = (float)S, ox = (float)(_ox * S) + Origin.X, oy = (float)(_oy * S) + Origin.Y; // Same as the transform
            foreach (var s in _spans)
            {
                float l = Snap(s.Box.Left * s0 + ox), t = Snap(s.Box.Top * s0 + oy), r = Snap(s.Box.Right * s0 + ox), b = Snap(s.Box.Bottom * s0 + oy);
                var radius = (float)Math.Round(s.Radius * s0);
                FillRounded(g, s.Fill, new RectangleF(l, t, r - l, b - t), radius);
                if (s.Framed && r - l > 1 && b - t > 1)
                    DrawRounded(g, PenOf(Color.FromArgb(s.Fill.A, DiagramColors.ShareBarOutline(s.Fill)), 1), new RectangleF(l + 0.5f, t + 0.5f, r - l - 1, b - t - 1), radius);
            }
            _spans.Clear();
        }

        private void FillRounded(Graphics g, Color colour, RectangleF r, float radius) => g.FillPath(BrushOf(colour), ThemeDrawing.RoundedRect(r, radius, _path));

        private void DrawRounded(Graphics g, Pen pen, RectangleF r, float radius) => g.DrawPath(pen, ThemeDrawing.RoundedRect(r, radius, _path));

        #endregion

        #region Frames and marks

        // Centred on capitals and digits: by the glyph box they would sit a pixel low
        private RectangleF SpanBox(FontSpec font, double left, double width, double top, double lineH, double? height = null)
        {
            var dev = DeviceFont(font);
            // Two pixels less than the line: frames of two lines stay apart
            var h = height.HasValue ? Math.Round(height.Value * S) : Math.Min(Math.Round(dev.Ascent) + Math.Round(dev.Descent), Math.Floor(lineH * S) - 2);
            var boxTop = Baseline(dev, top, lineH) - Math.Round((h + dev.CapHeight) / 2); // Device pixels
            return new RectangleF((float)left, (float)((boxTop - Origin.Y) / S - _oy), (float)width, (float)(h / S));
        }

        // Selection frame
        private static RectangleF IconFrame(DiagramNode n)
        {
            const float airX = 4, airY = 3;
            return new RectangleF((float)n.IconLeft - airX, (float)n.IconTop - airY, (float)DiagramLayout.IconSize + 2 * airX, (float)DiagramLayout.IconSize + 2 * airY);
        }

        // Everything the node draws: scrolling and the tooltip keep it clear
        private static RectangleF NodeFrame(DiagramNode n)
        {
            var below = DiagramLayout.StatLineHeight * n.StatLines;
            var padX = DiagramLayout.RoundHalfUp(6 + n.Width * 0.05);
            const double padY = 6;
            var top = n.Top - DiagramLayout.CostLabelHeight - padY;
            return new RectangleF((float)(n.Left - padX), (float)top, (float)(n.Width + 2 * padX), (float)(n.Top + n.Height + below + padY - top));
        }

        // Frame of a node's mark (MarkOf), computed once per layout
        private RectangleF MarkFrame(DiagramContent.Block b, DiagramNode n)
        {
            if (!_markFrames.TryGetValue(b.Layout, out var frames)) _markFrames[b.Layout] = frames = MarkFrames(b.Layout.Nodes);
            return frames.TryGetValue(n, out var r) ? r : NodeFrame(n);
        }

        private readonly Dictionary<StatementLayout, Dictionary<DiagramNode, RectangleF>> _markFrames = new Dictionary<StatementLayout, Dictionary<DiagramNode, RectangleF>>();

        private const float MarkGap = 8;

        // Frames nearer than MarkGap are both drawn back by half the shortfall
        // A frame only shrinks, so a later pair never spoils an earlier one
        private static Dictionary<DiagramNode, RectangleF> MarkFrames(IReadOnlyList<DiagramNode> nodes)
        {
            var sorted = nodes.OrderBy(n => NodeFrame(n).Left).ToList();
            var frames = sorted.Select(NodeFrame).ToArray();
            var edges = frames.Select(r => new[] { r.Left, r.Top, r.Right, r.Bottom }).ToArray();
            for (var i = 0; i < frames.Length; i++)
                for (var j = i + 1; j < frames.Length && frames[j].Left < frames[i].Right + MarkGap; j++)
                {
                    RectangleF p = frames[i], q = frames[j];
                    float dx = Math.Max(q.Left - p.Right, p.Left - q.Right), dy = Math.Max(q.Top - p.Bottom, p.Top - q.Bottom);
                    if (Math.Max(dx, dy) >= MarkGap) continue;
                    if (dx >= dy) // Side by side: p is the left one, as sorted
                    {
                        var half = (MarkGap - dx) / 2;
                        edges[i][2] = Math.Min(edges[i][2], p.Right - half);
                        edges[j][0] = Math.Max(edges[j][0], q.Left + half);
                    }
                    else
                    {
                        var half = (MarkGap - dy) / 2;
                        int upper = p.Top <= q.Top ? i : j, lower = upper == i ? j : i;
                        edges[upper][3] = Math.Min(edges[upper][3], frames[upper].Bottom - half);
                        edges[lower][1] = Math.Max(edges[lower][1], frames[lower].Top + half);
                    }
                }
            var result = new Dictionary<DiagramNode, RectangleF>(sorted.Count);
            for (var i = 0; i < sorted.Count; i++) result[sorted[i]] = RectangleF.FromLTRB(edges[i][0], edges[i][1], edges[i][2], edges[i][3]);
            return result;
        }

        #endregion

        #region Arrows

        // Shapes, pens and brushes are kept between frames: hundreds of arrows would leave garbage

        // Of the block being painted
        private readonly List<DiagramArrow> _visibleArrows = new List<DiagramArrow>();
        // Dropped with their layouts
        // Not a weak table: every garbage collection would walk its ten thousand handles
        private readonly Dictionary<DiagramArrow, ArrowShape> _arrowShapes = new Dictionary<DiagramArrow, ArrowShape>();

        // Straight runs moved to whole device pixels, so only the slanted parts are antialiased
        private sealed class ArrowShape
        {
            public PointF[] Points;
            public float TipX, TipY, BaseX;
            public double Scale = double.NaN, X, Y;
        }

        private ArrowShape ShapeOf(DiagramArrow a)
        {
            if (!_arrowShapes.TryGetValue(a, out var shape)) _arrowShapes.Add(a, shape = new ArrowShape { Points = new PointF[a.Points.Count] });
            // Device pixel of a canvas coordinate v is dx + s * v
            double s = S, dx = Origin.X + s * _ox, dy = Origin.Y + s * _oy;
            if (shape.Scale == s && shape.X == dx && shape.Y == dy) return shape;
            var half = a.StrokeWidth * s / 2;
            // Halves always up: a scroll moves the arrow, never reshapes it
            float OnPixel(double v, double d) => (float)((Math.Floor(d + s * v + 0.5) - d) / s);
            float Centre(double v, double d) => (float)((Math.Floor(d + s * v - half + 0.5) + half - d) / s);
            for (var i = 0; i < a.Points.Count; i++) shape.Points[i] = new PointF(OnPixel(a.Points[i].X, dx), Centre(a.Points[i].Y, dy));
            shape.TipX = OnPixel(a.TipX, dx);
            shape.TipY = Centre(a.TipY, dy);
            shape.BaseX = OnPixel(a.ShaftStart, dx);
            shape.Scale = s; shape.X = dx; shape.Y = dy;
            return shape;
        }
        // Pens by colour, width and dash; brushes by colour, at most BrushLimit
        private readonly Dictionary<long, Pen> _pens = new Dictionary<long, Pen>();
        private readonly Dictionary<int, SolidBrush> _brushes = new Dictionary<int, SolidBrush>();
        private const int BrushLimit = 512;

        private Pen PenOf(Color colour, int width, bool dashed = false)
        {
            var key = ((long)colour.ToArgb() << 9) | (dashed ? 0x100u : 0) | (uint)(width & 0xFF);
            if (!_pens.TryGetValue(key, out var pen))
                _pens[key] = pen = new Pen(colour, width) { LineJoin = LineJoin.Round, StartCap = LineCap.Flat, EndCap = LineCap.Flat, DashStyle = dashed ? DashStyle.Dash : DashStyle.Solid };
            return pen;
        }

        private SolidBrush BrushOf(Color colour)
        {
            if (_brushes.TryGetValue(colour.ToArgb(), out var brush)) return brush;
            if (_brushes.Count >= BrushLimit)
            {
                foreach (var b in _brushes.Values) b.Dispose();
                _brushes.Clear();
            }
            return _brushes[colour.ToArgb()] = new SolidBrush(colour);
        }

        // Reused for every arrow head
        private readonly PointF[] _head = new PointF[3];

        private PointF[] Head(float baseX, float top, float bottom, float tipX, float tipY)
        {
            _head[0] = new PointF(baseX, top);
            _head[1] = new PointF(baseX, bottom);
            _head[2] = new PointF(tipX, tipY);
            return _head;
        }

        // Only coloured arrows have it, a pixel wide on each side
        private void DrawArrowBorder(Graphics g, DiagramArrow a)
        {
            if (a.Divergence == 0) return;
            var edge = Fade(DiagramColors.ArrowDivergenceEdge[a.Divergence + 3], a.NotRun);
            var shape = ShapeOf(a);
            g.DrawLines(PenOf(edge, a.StrokeWidth + 2), shape.Points);
            if (a.HeadCovered) return;
            var rim = DiagramLayout.HeadRim(a.StrokeWidth, 1);
            var half = (float)a.HeadHalf;
            var baseX = shape.BaseX;
            var y = shape.TipY;
            g.FillPolygon(BrushOf(edge), Head(baseX, y - half - (float)rim.Corner, y + half + (float)rim.Corner, (float)(shape.TipX - rim.Tip), y));
        }

        // The head is skipped when a sibling's covers it
        private void DrawArrow(Graphics g, DiagramArrow a)
        {
            var colour = Fade(DiagramColors.ArrowDivergence[a.Divergence + 3], a.NotRun);
            var shape = ShapeOf(a);
            g.DrawLines(PenOf(colour, a.StrokeWidth), shape.Points);
            if (a.HeadCovered) return;
            var half = (float)a.HeadHalf;
            var baseX = shape.BaseX;
            var y = shape.TipY;
            g.FillPolygon(BrushOf(colour), Head(baseX, y - half, y + half, shape.TipX, y));
        }

        private void DrawArrowLabels(DiagramArrow a)
        {
            var countFont = a.Skew ? DiagramFonts.SmallBold : DiagramFonts.Small;
            // Residual I/O: rows out above rows read, both red
            Label(a.RowsText, countFont, a.Skew || a.ReadText != null ? DiagramColors.RowLabelSkew : DiagramColors.RowLabel, a.LabelRight, a.RowsLabelBaseline, a.NotRun);
            if (a.ReadText != null) Label(a.ReadText, DiagramFonts.Small, DiagramColors.RowLabelSkew, a.LabelRight, a.ReadLabelBaseline, a.NotRun);
            if (a.DataSizeText != null) Label(a.DataSizeText, DiagramFonts.Small, DiagramColors.RowLabelSub, a.LabelRight, a.SizeLabelBaseline, a.NotRun);
        }

        // Arrow label: right aligned, with a halo above HaloZoom
        private void Label(string text, FontSpec font, Color colour, double right, double baseline, bool notRun)
        {
            if (string.IsNullOrEmpty(text) || IsDust(font)) return;
            var dev = DeviceFont(font);
            _text.Add(text, dev, Fade(colour, notRun), TextX((_ox + right) * S - DeviceWidth(text, dev)), DevY(baseline), halo: _zoom > HaloZoom + 1e-9);
        }

        // No halo at this zoom and below: it takes a quarter of the frame, and 3 px labels are unreadable anyway
        private const double HaloZoom = 0.3;

        #endregion

        #region Pictures and colours

        // On whole device pixels
        private void DrawImage(Graphics g, Image img, RectangleF r, bool faded)
        {
            var dev = new Rectangle(DevX(r.X), DevY(r.Y), (int)Math.Round(r.Width * S), (int)Math.Round(r.Height * S));
            if (dev.Width <= 0 || dev.Height <= 0) return; // Thumbnail of a large plan
            var state = g.Save();
            g.ResetTransform();
            g.PixelOffsetMode = PixelOffsetMode.Half;
            try { g.DrawImage(DiagramPictures.ScaledIcon(img, dev.Size, faded), dev); }
            finally { g.Restore(state); }
        }

        // As deep as the square root of the part, so a middling one still shows
        // 64 steps, to keep few brushes; null under DiagramLayout.ShareMinPct %
        public static Color? Tint(ShareKind kind, double? part)
        {
            if (!DiagramLayout.Tinted(part) || !DiagramColors.ShareBars.TryGetValue(kind, out var colour)) return null;
            var f = Math.Round(Math.Sqrt(Math.Min(1, part.Value)) * 64) / 64;
            var back = DiagramColors.Back;
            int C(int from, int to) => (int)Math.Round(from + (to - from) * f);
            return Color.FromArgb(C(back.R, colour.R), C(back.G, colour.G), C(back.B, colour.B));
        }

        #endregion
    }
}
