using ExecutionPlan.Core;
using ExecutionPlan.Core.Diagram;
using ExecutionPlan.Core.Text;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using System.Windows.Forms.VisualStyles;

namespace ExecutionPlan.Render
{
    // The diagram's tooltip: a window beside the node, never over it, that never takes the focus
    // Taller than the screen it scrolls; a click inside closes it
    public sealed class DiagramTooltipWindow : Form
    {
        #region Fields

        // Sizes in 96-dpi pixels
        private const float MinWidth = 240, MaxWidth = 900, PadX = 6, PadY = 4, KeyMin = 190, KeyGap = 14, Gap = 14, Edge = 6, RightAir = 12;
        // Warnings
        private const float BulletIndent = 12;
        private const string Bullet = "•";
        // Share: gap, percent, gap, bar; the full bar is 100 %
        private const float ShareGap = 16, ShareBar = 90;
        // Header icon
        private const float IconSize = (float)DiagramLayout.IconSize, IconGap = 8;
        // Scroll bar
        private const float ThumbMin = 24, ThumbInset = 2;
        private static readonly float BarWidth = Theme.TipBarWidth.Px, TextWidth = Theme.TipTextWidth.Px;
        private static readonly Color BarTrack = Theme.TipBarTrack.ToColor(), BarThumb = Theme.TipBarThumb.ToColor(),
            BarThumbHot = Theme.TipBarThumbHot.ToColor(), BarThumbDrag = Theme.TipBarThumbDrag.ToColor();
        private static readonly Color Back = DiagramColors.TipBack, Rule = DiagramColors.TipRule, DescColor = DiagramColors.TipDesc,
            KeyColor = DiagramColors.TipKey, WarnColor = DiagramColors.TipWarn, Ink = DiagramColors.Text;
        // MarkColor is for the values a warning rests on
        private static readonly Color MarkColor = Theme.TipMarkText.ToColor(), BulletColor = Theme.TipBullet.ToColor();
        private static readonly string Face = Theme.Font.Name;
        // T-SQL, as in the statement text panel
        private static readonly string CodeFace = Theme.CodeFont.Name;
        private static readonly float TextPx = Theme.TipSize.Px, HeaderPx = Theme.TipHeaderSize.Px;

        private DWriteFont _text, _bold, _header, _code;
        private readonly DWriteText.Batch _batch = new DWriteText.Batch();
        private float _fontScale = -1;

        // A text, picture, check box, bar or rule, in device pixels
        private struct Piece
        {
            public string Text;
            public Image Image;
            public DWriteFont Font;
            public Color Color;
            public Rectangle Box;
            public float Baseline, LineHeight;
            // Null for plain text
            public IReadOnlyList<DWriteText.Batch.ColourRun> Runs;
            // Drawn as a check box
            public bool? Check;
            // Colour of a share's bar; Box is its full length, 100 %
            public Color? Bar;
            public double Share;
        }

        private readonly List<Piece> _pieces = new List<Piece>();
        private int _contentHeight, _scroll;
        // Middle of the rows TooltipPairs.FocusFrom..FocusTo; -1 without them
        private int _focusMiddle = -1;
        private float _scale = 1;
        // Scroll bar width; 0 when the content fits
        private int _bar;
        private bool _thumbHot;
        private int _dragFrom = -1, _dragScroll;
        private DiagramTooltip _tip;
        private string _label, _iconKey;
        private IReadOnlyList<string> _warnings = Array.Empty<string>();

        // The owner closes the tooltip
        public event Action ClickedInside;
        public event Action MouseLeft;

        #endregion

        #region Setup

        public DiagramTooltipWindow()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = Back;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }

        protected override bool ShowWithoutActivation => true;

        private const int SWP_NOSIZE = 0x0001, SWP_NOMOVE = 0x0002, SWP_NOACTIVATE = 0x0010;
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, int flags);

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x08000000 | 0x00000080; // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW: no focus, not in Alt+Tab
                return cp;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { _leave?.Dispose(); DisposeFonts(); _batch.Dispose(); }
            base.Dispose(disposing);
        }

        private void DisposeFonts()
        {
            _text?.Dispose(); _bold?.Dispose(); _header?.Dispose(); _code?.Dispose();
            _text = _bold = _header = _code = null;
        }

        // Fonts at the monitor's scale
        private void EnsureFonts()
        {
            if (Math.Abs(_fontScale - _scale) < 1e-6 && _text != null) return;
            DisposeFonts();
            _text = new DWriteFont(Face, TextPx * _scale, 400);
            _bold = new DWriteFont(Face, TextPx * _scale, 700);
            _header = new DWriteFont(Face, HeaderPx * _scale, 700);
            _code = new DWriteFont(CodeFace, TextPx * _scale, 400);
            _fontScale = _scale;
        }

        #endregion

        #region Showing

        // Beside keepClear, in screen pixels; tip replaces the node's own (compare tab)
        public void ShowFor(DiagramNode node, Rectangle keepClear, Point mouse, Control owner, DiagramTooltip tip = null)
        {
            var content = tip ?? node.Tooltip;
            Show(content, content.Header ?? node.Label, node.IconKey, node.Warnings, keepClear, mouse, owner);
        }

        // An operator's outside the diagram, as its node shows it
        public void ShowFor(PlanOperator op, Rectangle keepClear, Point mouse, Control owner) =>
            Show(DiagramData.Tooltip(op), OperatorCatalog.Label(op), OperatorCatalog.IconKey(op), DiagramLayout.WarningTexts(op.Warnings), keepClear, mouse, owner);

        // For a figure in a grid: no icon, no warnings
        public void ShowContent(DiagramTooltip content, Rectangle keepClear, Point mouse, Control owner) =>
            Show(content, content.Header, null, null, keepClear, mouse, owner);

        // Of a text shown alone, the rest is cut: statements run to hundreds of KB
        private const int TextLines = 75, TextChars = 8000;

        // For a text cut in a grid: a statement's (sql, coloured) or a long value
        public void ShowText(string text, bool sql, Rectangle keepClear, Point mouse, Control owner)
        {
            text = text.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\t", "    ");
            var end = Math.Min(text.Length, TextChars);
            for (int i = 0, lines = 1; i < end; i++)
                if (text[i] == '\n' && ++lines > TextLines) end = i;
            if (end < text.Length) text = text.Substring(0, end) + (text[end] == '\n' ? "\n…" : "…");
            var content = new DiagramTooltip();
            content.Sections.Add(new TooltipSection(null, new[] { text }, null, sql));
            ShowContent(content, keepClear, mouse, owner);
        }

        // Above a status bar's label, below one in the upper half of the screen. Hides itself once the pointer is off both: a bar
        // does not tell when it leaves
        public void ShowOver(DiagramTooltip content, Rectangle label, Control owner)
        {
            if (Visible && _over == label) return;
            _over = label;
            var screen = Screen.FromPoint(MousePosition).Bounds;
            var above = label.Top - screen.Top > screen.Bottom - label.Bottom;
            // Kept clear to the edges of the screen: no room beside the label nor on its other side
            ShowContent(content, Rectangle.FromLTRB(screen.Left, above ? label.Top : screen.Top, screen.Right, above ? screen.Bottom : label.Bottom), MousePosition, owner);
            if (_leave == null)
            {
                _leave = new Timer { Interval = 100 };
                _leave.Tick += (s, e) =>
                {
                    var reach = Bounds;
                    reach.Inflate((int)(Gap * _scale), (int)(Gap * _scale)); // The way from the label
                    if (Visible && (_over.Contains(MousePosition) || reach.Contains(MousePosition))) return;
                    _leave.Stop();
                    Hide();
                };
            }
            _leave.Start();
        }

        private Rectangle _over;
        private Timer _leave;

        private void Show(DiagramTooltip content, string label, string iconKey, IReadOnlyList<string> warnings, Rectangle keepClear, Point mouse, Control owner)
        {
            _tip = content;
            _label = label;
            _iconKey = iconKey;
            _warnings = warnings ?? Array.Empty<string>();
            ShowNear(keepClear, mouse, owner);
        }

        private void ShowNear(Rectangle keepClear, Point mouse, Control owner)
        {
            _scroll = 0;
            _thumbHot = false;
            _dragFrom = -1;
            // The owner keeps it above its form. A new one does not raise it (a floated panel), and SSMS's windows are not
            // forms: shown over an active one it would stay behind
            var form = owner?.FindForm();
            if (form == null || !ReferenceEquals(Owner, form))
            {
                Owner = form;
                if (IsHandleCreated) SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE);
            }
            var screen = Screen.FromPoint(mouse).WorkingArea;
            _scale = (owner?.DeviceDpi ?? 96) / 96f;
            EnsureFonts();
            var margin = Edge * _scale;
            var gap = Gap * _scale;

            // Natural width first, then the side with room for it
            var maxH = screen.Height - 2 * margin;
            var barPx = (int)Math.Ceiling(BarWidth * _scale);
            float LayOutWithBar(int maxWidth, bool allowNarrow)
            {
                var lw = LayOut(maxWidth, allowNarrow);
                _bar = _contentHeight > maxH ? barPx : 0;
                return lw + _bar;
            }
            float w = LayOutWithBar((int)(MaxWidth * _scale), false);
            float h = Math.Min(_contentHeight, maxH);
            float roomRight = screen.Right - margin - (keepClear.Right + gap), roomLeft = keepClear.Left - gap - margin - screen.Left;
            float left, top;
            if (w <= roomRight) left = keepClear.Right + gap;
            else if (w <= roomLeft) left = keepClear.Left - gap - w;
            else
            {
                float roomBelow = screen.Bottom - margin - (keepClear.Bottom + gap), roomAbove = keepClear.Top - gap - margin - screen.Top;
                if (h <= roomBelow || h <= roomAbove)
                {
                    left = Math.Max(screen.Left + margin, Math.Min(mouse.X - w / 2, screen.Right - w - margin));
                    top = h <= roomBelow ? keepClear.Bottom + gap : keepClear.Top - gap - h;
                    Place(left, top, w, h);
                    return;
                }
                // No side has room: narrowed to the wider one
                var narrow = Math.Max(200 * _scale, Math.Max(roomRight, roomLeft));
                w = LayOutWithBar((int)narrow - barPx, true);
                h = Math.Min(_contentHeight, maxH);
                left = roomRight >= roomLeft ? keepClear.Right + gap : Math.Max(screen.Left + margin, keepClear.Left - gap - w);
            }
            // Actual (else Estimated) rows level with the node, else under the pointer
            if (_focusMiddle >= 0) top = (keepClear.Top + keepClear.Bottom) / 2f - _focusMiddle;
            else
            {
                top = mouse.Y + gap;
                if (top + h > screen.Bottom - margin) top = mouse.Y - h - gap;
            }
            top = Math.Max(screen.Top + margin, Math.Min(top, screen.Bottom - h - margin));
            Place(left, top, w, h);
        }

        private void Place(float left, float top, float w, float h)
        {
            Bounds = new Rectangle((int)Math.Round(left), (int)Math.Round(top), (int)Math.Ceiling(w), (int)Math.Ceiling(h));
            if (!Visible) Show();
            Invalidate();
        }

        #endregion

        #region Layout

        // Returns the width taken, in device pixels
        private int LayOut(int maxWidth, bool allowNarrow)
        {
            var k = _scale;
            var tip = _tip;
            // Repeated warnings once, with a count
            var warnings = _warnings.GroupBy(w => w, StringComparer.Ordinal).Select(w => new { Text = w.Count() == 1 ? w.Key : w.Key + " ×" + w.Count(), w.Key }).ToList();
            int Px(float v) => (int)Math.Round(v * k);
            int Natural(string s, DWriteFont f) => (int)Math.Ceiling(DWriteText.Width(s, f));

            var headIndent = Px(IconSize) + Px(IconGap); // Header and description are right of the icon
            var header = _iconKey != null || !string.IsNullOrEmpty(_label) || !string.IsNullOrEmpty(tip.Description);
            // Without a header: narrow, figures right aligned
            var compact = !header;
            int KeyColumn(IEnumerable<KeyValuePair<string, string>> pairs) => Math.Max(compact ? 0 : Px(KeyMin), pairs.Select(p => Natural(p.Key + ":", _text)).DefaultIfEmpty(0).Max()) + Px(KeyGap);
            // Name and tables set the width; expressions and columns widen it up to TextWidth, then wrap. The description
            // and the warnings wrap within it
            var natural = header ? headIndent + Natural(_label, _header) : 0;
            var running = 0;
            // One key column for all tables
            var allPairs = tip.AllPairs().ToList();
            var keyColumn = KeyColumn(allPairs);
            var tables = new[] { tip.Props }.Concat(tip.Sections.Select(s => s.Pairs as TooltipPairs)).Where(t => t != null).ToList();
            var shared = tables.SelectMany(t => t.Shares.Select(s => new { Value = t[s.Key].Value ?? "", Percent = PercentText(s.Value) })).ToList();
            // Columns of the rows with a share: value, percent, bar
            var shareValue = shared.Select(s => Natural(s.Value, _text)).DefaultIfEmpty(0).Max();
            var sharePercent = shared.Select(s => Natural(s.Percent, _text)).DefaultIfEmpty(0).Max();
            var valueWidth = tables.SelectMany(t => t.Where((p, i) => !t.Shares.ContainsKey(i))).Select(p => Natural(p.Value ?? "", _text)).DefaultIfEmpty(0).Max();
            if (shared.Count > 0) valueWidth = Math.Max(valueWidth, shareValue + Px(ShareGap) + sharePercent + Px(ShareGap) + Px(ShareBar));
            if (allPairs.Count > 0) natural = Math.Max(natural, keyColumn + valueWidth);
            foreach (var s in tip.Sections)
            {
                if (s.Pairs == null) foreach (var l in s.Lines) running = Math.Max(running, Natural(l, s.Code ? _code : _text));
            }
            natural = Math.Max(natural, Math.Min(running, Px(TextWidth)));
            var width = Math.Min(maxWidth, Math.Max(allowNarrow ? 0 : Px(MinWidth), natural + 2 * Px(PadX) + (compact ? 0 : Px(RightAir)) + 2));
            var cw = width - 2 * Px(PadX) - 2;
            var x = 1 + Px(PadX);

            // Pieces, top to bottom
            _pieces.Clear();
            _focusMiddle = -1;
            var y = 1 + Px(PadY);
            // As CSS line-height: normal, the baseline on a whole pixel
            int LineH(DWriteFont f) => (int)(Math.Round(f.Ascent) + Math.Round(f.Descent) + Math.Round(f.LineGap));
            float FirstBaseline(DWriteFont f, int top) => (float)(top + Math.Floor((LineH(f) - Math.Round(f.Ascent) - Math.Round(f.Descent)) / 2) + Math.Round(f.Ascent));
            Piece Box(string s, DWriteFont f, Color c, int left, int top, int w, out int h)
            {
                var lines = Math.Max(1, DWriteText.WrappedLines(s, f, w));
                h = lines * LineH(f);
                return new Piece { Text = s, Font = f, Color = c, Box = new Rectangle(left, top, w, h), Baseline = FirstBaseline(f, top), LineHeight = LineH(f) };
            }
            void Text(string s, DWriteFont f, Color c, int left, int w, float padTop = 0, float padBottom = 0, bool code = false)
            {
                if (string.IsNullOrEmpty(s)) return;
                var piece = Box(s, f, c, left, y + Px(padTop), w, out var h);
                if (code) piece.Runs = SqlRuns(s);
                _pieces.Add(piece);
                y += Px(padTop) + h + Px(padBottom);
            }
            void RuleLine() => _pieces.Add(new Piece { Box = new Rectangle(x, y, cw, Math.Max(1, Px(1))) });
            void Pairs(IReadOnlyList<KeyValuePair<string, string>> pairs)
            {
                if (pairs == null || pairs.Count == 0) return;
                // Values get 40 % of the width, or less if that is enough
                var kc = Math.Min(keyColumn, Math.Max((int)(cw * 0.6f), cw - valueWidth));
                var breaks = (pairs as TooltipPairs)?.Breaks;
                var shares = (pairs as TooltipPairs)?.Shares;
                var focusFrom = (pairs as TooltipPairs)?.FocusFrom ?? -1;
                var focusTo = (pairs as TooltipPairs)?.FocusTo ?? -1;
                var focusTop = -1;
                y += Px(2);
                for (var i = 0; i < pairs.Count; i++)
                {
                    var p = pairs[i];
                    // Line between groups
                    if (breaks != null && breaks.Contains(i)) { y += Px(2); RuleLine(); y += Px(3); }
                    if (i == focusTo && focusTop >= 0) _focusMiddle = (focusTop + y) / 2;
                    var top = y + Px(1);
                    if (i == focusFrom) focusTop = top;
                    var marked = tip.Marked.Contains(p.Key) && !string.IsNullOrEmpty(p.Value);
                    _pieces.Add(Box(p.Key + ":", _text, marked ? MarkColor : KeyColor, x, top, kc - Px(KeyGap), out var hk));
                    var ink = marked ? MarkColor : Ink;
                    int hv;
                    if (shares != null && shares.TryGetValue(i, out var share))
                    {
                        // Value, percent and bar, each in its column
                        int Right(string s, int column) => compact ? column - Math.Min(column, Natural(s, _text)) : 0;
                        _pieces.Add(Box(p.Value ?? "", _text, ink, x + kc + Right(p.Value ?? "", shareValue), top, shareValue - Right(p.Value ?? "", shareValue), out hv));
                        var percentAt = x + kc + shareValue + Px(ShareGap);
                        var percent = PercentText(share);
                        if (percent.Length > 0) _pieces.Add(Box(percent, _text, ink, percentAt + Right(percent, sharePercent), top, sharePercent - Right(percent, sharePercent), out _));
                        if (DiagramColors.ShareBars.TryGetValue(share.Value, out var colour))
                            _pieces.Add(new Piece { Bar = colour, Share = share.Key, Box = new Rectangle(percentAt + sharePercent + Px(ShareGap), top + Px(3), Px(ShareBar), Math.Max(3, LineH(_text) - Px(6))) });
                    }
                    else
                    {
                        var value = Box(p.Value ?? "", _text, ink, x + kc, top, cw - kc, out hv);
                        var flag = Figures.Flag(p.Value);
                        if (flag.HasValue) value = new Piece { Check = flag, Box = value.Box };
                        _pieces.Add(value);
                    }
                    y = top + Math.Max(hk, hv) + Px(1);
                }
                if (focusTo == pairs.Count && focusTop >= 0) _focusMiddle = (focusTop + y) / 2;
                y += Px(2);
            }
            void SectionTitle(string title, bool warn = false)
            {
                // No line above the very first section
                if (_pieces.Count > 0) { y += Px(3); RuleLine(); }
                Text(title + ":", _bold, warn ? WarnColor : Ink, x, cw, padTop: 2, padBottom: 3);
            }

            // Icon, name and description, then a line
            if (header)
            {
                var headTop = y;
                if (_iconKey != null) _pieces.Add(new Piece { Image = DiagramPictures.IconOf(_iconKey), Box = new Rectangle(x, headTop + Px(1), Px(IconSize), Px(IconSize)) });
                Text(_label, _header, Ink, x + headIndent, cw - headIndent, padBottom: 1);
                Text(tip.Description, _text, DescColor, x + headIndent, cw - headIndent, padBottom: 2);
                y = Math.Max(y, headTop + Px(1) + Px(IconSize) + Px(3));
                y += Px(2);
                RuleLine();
            }
            y += Px(3);
            Pairs(tip.Props);
            void Section(TooltipSection s)
            {
                if (s.Title != null) SectionTitle(s.Title);
                if (s.Pairs != null) Pairs(s.Pairs);
                else foreach (var l in s.Lines)
                {
                    if (s.Code && l.IndexOf('\n') >= 0) CodeBlock(l);
                    else Text(l, s.Code ? _code : _text, Ink, x, cw, padTop: 1, padBottom: 1, code: s.Code); // Wraps: a predicate, a column list
                }
            }
            // Lines are cut with an ellipsis, not wrapped
            // Coloured as a whole: a comment over several lines keeps its colour
            void CodeBlock(string code)
            {
                code = code.Replace("\r\n", "\n");
                var lines = code.Split('\n');
                var runs = SqlRuns(code);
                var text = new StringBuilder();
                var kept = new List<DWriteText.Batch.ColourRun>();
                var from = 0; // Start of the line in code
                for (var i = 0; i < lines.Length; i++)
                {
                    var line = lines[i];
                    var keep = Fit(line, cw - 1, out var cut);
                    var at = text.Length;
                    text.Append(line, 0, keep);
                    foreach (var r in runs)
                    {
                        int start = Math.Max(r.Start, from), end = Math.Min(r.Start + r.Length, from + keep);
                        if (end > start) kept.Add(new DWriteText.Batch.ColourRun { Start = at + start - from, Length = end - start, Colour = r.Colour });
                    }
                    if (cut) text.Append('…');
                    if (i < lines.Length - 1) text.Append('\n');
                    from += line.Length + 1;
                }
                var piece = Box(text.ToString(), _code, Ink, x, y + Px(1), cw, out var h);
                piece.Runs = kept;
                _pieces.Add(piece);
                y += Px(1) + h + Px(1);
            }
            // How many characters fit w pixels, with room for the ellipsis
            int Fit(string line, int w, out bool cut)
            {
                cut = DWriteText.Width(line, _code) > w;
                if (!cut) return line.Length;
                int lo = 0, hi = line.Length;
                while (lo < hi)
                {
                    var mid = (lo + hi + 1) / 2;
                    if (DWriteText.Width(line.Substring(0, mid) + "…", _code) <= w) lo = mid; else hi = mid - 1;
                }
                while (lo > 0 && char.IsWhiteSpace(line[lo - 1])) lo--;
                return lo;
            }
            // Warnings go after the figures, before the expressions and columns
            var before = Math.Min(tip.WarningsAt, tip.Sections.Count);
            for (var i = 0; i < before; i++) Section(tip.Sections[i]);
            if (warnings.Count > 0)
            {
                SectionTitle("Warnings", true);
                foreach (var l in warnings)
                {
                    _pieces.Add(Box(Bullet, _text, BulletColor, x, y + Px(1), Px(BulletIndent), out _));
                    var start = _pieces.Count;
                    Text(l.Text, _text, Ink, x + Px(BulletIndent), cw - Px(BulletIndent), padTop: 1, padBottom: 1);
                    // The figures marked in the tables are red here too
                    var figures = tip.MarkedFigures(l.Key);
                    if (_pieces.Count > start && figures.Count > 0)
                    {
                        var piece = _pieces[start];
                        piece.Runs = figures.Select(f => new DWriteText.Batch.ColourRun { Start = f.Key, Length = f.Value, Colour = MarkColor }).ToList();
                        _pieces[start] = piece;
                    }
                }
            }
            for (var i = before; i < tip.Sections.Count; i++) Section(tip.Sections[i]);
            _contentHeight = y + Px(PadY) + 1;
            return width;
        }

        #endregion

        #region Painting

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Back);
            using (var rule = new SolidBrush(Rule))
                foreach (var p in _pieces)
                {
                    var box = new Rectangle(p.Box.X, p.Box.Y - _scroll, p.Box.Width, p.Box.Height);
                    if (box.Bottom < 0 || box.Top > ClientSize.Height) continue;
                    if (p.Image != null) g.DrawImage(DiagramPictures.ScaledIcon(p.Image, box.Size), box);
                    else if (p.Check.HasValue) DrawCheck(g, box, p.Check.Value);
                    else if (p.Bar.HasValue)
                    {
                        // Full length outlined, the share filled from the left
                        var length = (int)Math.Round((box.Width - 1) * Math.Max(0, Math.Min(100, p.Share)) / 100);
                        if (length > 0)
                        {
                            using (var fill = new SolidBrush(p.Bar.Value)) g.FillRectangle(fill, box.X, box.Y, length, box.Height - 1);
                            using (var pen = new Pen(DiagramColors.ShareBarOutline(p.Bar.Value))) g.DrawRectangle(pen, box.X, box.Y, length, box.Height - 1);
                        }
                        using (var pen = new Pen(Rule)) g.DrawRectangle(pen, box.X + length, box.Y, box.Width - 1 - length, box.Height - 1);
                    }
                    else if (p.Text == null) g.FillRectangle(rule, box);
                    else _batch.AddWrapped(p.Text, p.Font, p.Color, box.X, p.Baseline - _scroll, box.Width, p.LineHeight, p.Runs);
                }
            _batch.Flush(g, ClientRectangle, ClientRectangle);
            if (HasBar)
            {
                using (var track = new SolidBrush(BarTrack)) g.FillRectangle(track, Track);
                var thumb = Thumb;
                var inset = (int)Math.Round(ThumbInset * _scale);
                thumb.Inflate(-inset, 0);
                using (var brush = new SolidBrush(_dragFrom >= 0 ? BarThumbDrag : _thumbHot ? BarThumbHot : BarThumb)) g.FillRectangle(brush, thumb);
            }
            using (var pen = new Pen(DiagramColors.TipBorder)) g.DrawRectangle(pen, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
        }

        // The system's check box at the start of the line
        private static void DrawCheck(Graphics g, Rectangle line, bool on)
        {
            var state = on ? CheckBoxState.CheckedNormal : CheckBoxState.UncheckedNormal;
            var size = CheckBoxRenderer.GetGlyphSize(g, state);
            CheckBoxRenderer.DrawCheckBox(g, new Point(line.X, line.Y + (line.Height - size.Height) / 2), state);
        }

        // Plain words get no run and keep the tooltip's colour
        private static IReadOnlyList<DWriteText.Batch.ColourRun> SqlRuns(string line)
        {
            var runs = new List<DWriteText.Batch.ColourRun>();
            SqlSyntax.ScanSql(line, (start, length, kind) =>
            {
                if (kind == TokenKind.Default) return;
                var colour = DiagramColors.Sql[(int)kind];
                var last = runs.Count - 1;
                if (last >= 0 && runs[last].Colour == colour && runs[last].Start + runs[last].Length == start)
                    runs[last] = new DWriteText.Batch.ColourRun { Start = runs[last].Start, Length = runs[last].Length + length, Colour = colour };
                else runs.Add(new DWriteText.Batch.ColourRun { Start = start, Length = length, Colour = colour });
            });
            return runs;
        }

        // Memory has only the bar
        private static string PercentText(KeyValuePair<double, ShareKind> share) => share.Value == ShareKind.Memory ? "" : Figures.Percent(share.Key);

        #endregion

        #region Scrolling and mouse

        private bool HasBar => _bar > 0 && MaxScroll > 0;
        private int MaxScroll => Math.Max(0, _contentHeight - ClientSize.Height);

        // Right edge, inside the border
        private Rectangle Track => new Rectangle(ClientSize.Width - 1 - _bar, 1, _bar, Math.Max(0, ClientSize.Height - 2));

        // As tall as the visible share of the content
        private Rectangle Thumb
        {
            get
            {
                var track = Track;
                var h = Math.Min(track.Height, Math.Max((int)(ThumbMin * _scale), (int)((long)track.Height * ClientSize.Height / Math.Max(1, _contentHeight))));
                var top = track.Top + (MaxScroll == 0 ? 0 : (int)((long)(track.Height - h) * _scroll / MaxScroll));
                return new Rectangle(track.Left, top, track.Width, h);
            }
        }

        private void ScrollTo(int scroll)
        {
            scroll = Math.Max(0, Math.Min(MaxScroll, scroll));
            if (scroll == _scroll) return;
            _scroll = scroll;
            Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (MaxScroll <= 0) return;
            ScrollTo(_scroll - (int)(e.Delta / 120f * 45 * _scale));
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (HasBar && Track.Contains(e.Location))
            {
                // Does not close the tooltip: the thumb drags, the track pages
                if (e.Button != MouseButtons.Left) return;
                var thumb = Thumb;
                if (thumb.Contains(e.Location)) { _dragFrom = e.Y; _dragScroll = _scroll; Invalidate(); }
                else ScrollTo(_scroll + (e.Y < thumb.Top ? -1 : 1) * Math.Max(1, ClientSize.Height - (int)(45 * _scale)));
                return;
            }
            ClickedInside?.Invoke();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_dragFrom >= 0)
            {
                // The thumb's travel is the whole scroll range
                var travel = Track.Height - Thumb.Height;
                if (travel > 0) ScrollTo(_dragScroll + (int)((long)(e.Y - _dragFrom) * MaxScroll / travel));
                return;
            }
            var hot = HasBar && Thumb.Contains(e.Location);
            if (hot != _thumbHot) { _thumbHot = hot; Invalidate(); }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_dragFrom < 0) return;
            _dragFrom = -1;
            _thumbHot = HasBar && Thumb.Contains(e.Location);
            Invalidate();
            // Released outside: raises the leave held back by the drag
            if (!ClientRectangle.Contains(e.Location)) MouseLeft?.Invoke();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_dragFrom >= 0) return; // Dragged past the edge: stays until the button is released
            if (_thumbHot) { _thumbHot = false; Invalidate(); }
            MouseLeft?.Invoke();
        }

        #endregion
    }
}
