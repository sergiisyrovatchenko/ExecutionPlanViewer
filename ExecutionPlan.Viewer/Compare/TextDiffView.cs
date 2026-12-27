using ExecutionPlan.Core.Compare;
using ExecutionPlan.Core.Text;
using System;
using System.Drawing;
using System.Windows.Forms;

namespace ExecutionPlan.Viewer
{
    // Text of a pair side by side as a code compare tool (TextDiff), A left, B right, with line numbers and the
    // statement text's colours. A row that differs is tinted, pink on A's side, blue on B's, the differing tokens
    // deeper; a grey filler across from a removed or added line
    // Both sides scroll together, down and across; the line numbers stay
    public sealed class TextDiffView : Control
    {
        #region Fields and setup

        private const int Divider = 8, GutterPad = 6, TextPad = 4;

        private static readonly Color Back = Color.White, GutterText = Color.FromArgb(140, 140, 140), Filler = Color.FromArgb(242, 242, 242),
            Line = Color.FromArgb(220, 220, 220), RowA = Color.FromArgb(255, 230, 234), TokenA = Color.FromArgb(255, 186, 198),
            RowB = Color.FromArgb(222, 236, 252), TokenB = Color.FromArgb(166, 206, 248);

        private TextDiff _diff;
        private TokenKind[] _kindsA, _kindsB;
        private readonly VScrollBar _down = new VScrollBar { Visible = false };
        private readonly HScrollBar _acrossA = new HScrollBar { Visible = false }, _acrossB = new HScrollBar { Visible = false };
        private int _lineHeight, _charWidth, _longest; // _longest: the longest line of either side, in characters

        public TextDiffView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Back;
            Font = SyntaxHighlighter.CodeFont;
            _down.ValueChanged += (s, e) => Invalidate();
            // A side's bar moves the other's
            _acrossA.ValueChanged += (s, e) => { _acrossB.Value = _acrossA.Value; Invalidate(); };
            _acrossB.ValueChanged += (s, e) => { _acrossA.Value = _acrossB.Value; Invalidate(); };
            Controls.AddRange(new Control[] { _down, _acrossA, _acrossB });
        }

        #endregion

        #region The texts shown

        public TextDiff Diff
        {
            get => _diff;
            set
            {
                _diff = value;
                _kindsA = value == null ? null : Kinds(value.A);
                _kindsB = value == null ? null : Kinds(value.B);
                _down.Value = _acrossA.Value = 0;
                Relayout();
            }
        }

        // The syntax colour of every character
        private static TokenKind[] Kinds(string text)
        {
            var kinds = new TokenKind[text.Length];
            SqlSyntax.ScanSql(text, (start, length, kind) => { for (var i = start; i < start + length; i++) kinds[i] = kind; });
            return kinds;
        }

        #endregion

        #region Layout

        private int GutterWidth => _diff == null ? 0 : TextRenderer.MeasureText(Math.Max(_diff.LineCountA, _diff.LineCountB).ToString(), Font, Size.Empty, TextFormatFlags.NoPadding).Width + 2 * GutterPad;
        // The text's room: the client but the bars shown
        private int ViewWidth => ClientSize.Width - (_down.Visible ? _down.Width : 0);
        private int ViewHeight => ClientSize.Height - (_acrossA.Visible ? _acrossA.Height : 0);
        private int SideWidth => Math.Max(1, (ViewWidth - Divider) / 2);

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Relayout();
        }

        protected override void OnFontChanged(EventArgs e)
        {
            base.OnFontChanged(e);
            Relayout();
        }

        // A row is a line high. Each scroll bar shown narrows the room for the other, hence twice
        private void Relayout()
        {
            var size = TextRenderer.MeasureText("MMMMMMMMMM", Font, Size.Empty, TextFormatFlags.NoPadding);
            _charWidth = Math.Max(1, size.Width / 10);
            _lineHeight = size.Height + 1;
            _longest = 0;
            for (var i = 0; _diff != null && i < Math.Max(_diff.LineCountA, _diff.LineCountB); i++)
                _longest = Math.Max(_longest, Math.Max(i < _diff.LineCountA ? _diff.LineA(i).Length : 0, i < _diff.LineCountB ? _diff.LineB(i).Length : 0));
            var height = ((_diff?.Rows.Count ?? 0) + 1) * _lineHeight; // A spare row under the last
            var width = _longest * _charWidth + 2 * TextPad;
            for (var pass = 0; pass < 2; pass++)
            {
                _down.Visible = height > ViewHeight;
                _acrossA.Visible = _acrossB.Visible = width > SideWidth - GutterWidth;
            }
            var side = SideWidth;
            _down.SetBounds(ClientSize.Width - _down.Width, 0, _down.Width, ViewHeight);
            _acrossA.SetBounds(0, ViewHeight, side, _acrossA.Height);
            _acrossB.SetBounds(side + Divider, ViewHeight, side, _acrossB.Height);
            Fit(_down, height, Math.Max(1, ViewHeight), _lineHeight);
            Fit(_acrossA, width, Math.Max(1, side - GutterWidth), _charWidth);
            Fit(_acrossB, width, Math.Max(1, side - GutterWidth), _charWidth);
            Invalidate();
        }

        // A bar over content of a size seen a page at a time, its value kept within
        private static void Fit(ScrollBar bar, int content, int page, int step)
        {
            bar.Maximum = Math.Max(0, content - 1);
            bar.LargeChange = page;
            bar.SmallChange = step;
            bar.Value = Math.Max(0, Math.Min(bar.Value, content - page));
        }

        #endregion

        #region Drawing

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Back);
            if (_diff == null) return;
            var scroll = _down.Visible ? _down.Value : 0;
            var gutter = GutterWidth;
            var side = SideWidth;
            // The rows on screen
            for (var i = Math.Max(0, (scroll + e.ClipRectangle.Top) / _lineHeight); i < _diff.Rows.Count && i * _lineHeight - scroll < e.ClipRectangle.Bottom; i++)
            {
                var row = _diff.Rows[i];
                var top = i * _lineHeight - scroll;
                DrawSide(g, new Rectangle(0, top, side, _lineHeight), gutter, row.LineA, row.Kind, true);
                DrawSide(g, new Rectangle(side + Divider, top, side, _lineHeight), gutter, row.LineB, row.Kind, false);
            }
            using (var pen = new Pen(Line))
            {
                g.DrawLine(pen, side + Divider / 2, 0, side + Divider / 2, ClientSize.Height);
                g.DrawLine(pen, gutter - 1, 0, gutter - 1, ViewHeight);
                g.DrawLine(pen, side + Divider + gutter - 1, 0, side + Divider + gutter - 1, ViewHeight);
            }
        }

        private void DrawSide(Graphics g, Rectangle bounds, int gutter, int line, DiffRowKind kind, bool sideA)
        {
            var text = new Rectangle(bounds.X + gutter, bounds.Y, bounds.Width - gutter, bounds.Height);
            if (line < 0)
            {
                using (var b = new SolidBrush(Filler)) g.FillRectangle(b, text);
                return;
            }
            if (kind != DiffRowKind.Same)
                using (var b = new SolidBrush(sideA ? RowA : RowB)) g.FillRectangle(b, text);
            var flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
            TextRenderer.DrawText(g, (line + 1).ToString(), Font, new Rectangle(bounds.X, bounds.Y, gutter - GutterPad, _lineHeight), GutterText, flags | TextFormatFlags.Right);

            var source = sideA ? _diff.A : _diff.B;
            var starts = sideA ? _diff.LineStartsA : _diff.LineStartsB;
            var changed = sideA ? _diff.ChangedA : _diff.ChangedB;
            var kinds = sideA ? _kindsA : _kindsB;
            var start = starts[line];
            var length = (sideA ? _diff.LineA(line) : _diff.LineB(line)).Length;
            var x0 = text.X + TextPad - (_acrossA.Visible ? _acrossA.Value : 0);
            // Runs of one colour and one change state, cut at the side's text
            var clip = g.Clip;
            g.SetClip(text, System.Drawing.Drawing2D.CombineMode.Intersect);
            for (var at = 0; at < length;)
            {
                var c = start + at;
                var run = 1;
                while (at + run < length && kinds[c + run] == kinds[c] && changed[c + run] == changed[c]) run++;
                var x = x0 + at * _charWidth;
                if (x < text.Right && x + run * _charWidth > text.X)
                {
                    if (changed[c])
                        using (var b = new SolidBrush(sideA ? TokenA : TokenB)) g.FillRectangle(b, x, bounds.Y, run * _charWidth, _lineHeight);
                    TextRenderer.DrawText(g, source.Substring(c, run), Font, new Point(x, bounds.Y), SyntaxHighlighter.ColorOf(kinds[c]), flags | TextFormatFlags.PreserveGraphicsClipping);
                }
                at += run;
            }
            g.Clip = clip;
        }

        #endregion

        #region Mouse

        // The wheel scrolls down, three lines a notch; with Shift, across
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            var bar = (ModifierKeys & Keys.Shift) != 0 ? (ScrollBar)_acrossA : _down;
            if (!bar.Visible) return;
            var top = bar.Maximum - bar.LargeChange + 1;
            bar.Value = Math.Max(0, Math.Min(top, bar.Value - e.Delta / 120 * 3 * bar.SmallChange));
        }

        #endregion
    }
}
