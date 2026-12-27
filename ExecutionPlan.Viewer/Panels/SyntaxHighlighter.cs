using ExecutionPlan.Core.Text;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using ExecutionPlan.Core;
using ExecutionPlan.Render;

namespace ExecutionPlan.Viewer
{
    // RichTextBox side of the syntax highlighting: loads the RTF (SyntaxRtf) into the boxes, keeps caret and scroll
    // position, turns token kinds into Colors for the XML tree and makes the tooltips' markup. Tokenizers and palette
    // are ExecutionPlan.Core.Text's (SqlSyntax, SyntaxPalette)
    public static class SyntaxHighlighter
    {
        #region Colours

        // The font of the code boxes (statement text, missing indexes, compared texts, an error's details): the theme's
        internal static readonly Font CodeFont = Theme.CodeFont.ToFont(Theme.CodeSize);
        private static readonly SyntaxPalette Palette = SyntaxPalette.SsmsLight;
        private static readonly Color[] Colors = BuildColors(Palette);

        private static Color[] BuildColors(SyntaxPalette palette)
        {
            var colors = new Color[palette.Count];
            for (var i = 0; i < colors.Length; i++)
            {
                var rgb = palette[(TokenKind)i];
                colors[i] = Color.FromArgb(SyntaxPalette.Red(rgb), SyntaxPalette.Green(rgb), SyntaxPalette.Blue(rgb));
            }
            return colors;
        }

        // The colour of a token kind in the viewer's palette
        public static Color ColorOf(TokenKind kind) => Colors[(int)kind];

        #endregion

        #region Public API

        // Shows the text coloured; plain for None, or when its RTF would exceed SyntaxRtf.FitsHighlightLimit (6 MB of
        // ASCII, less in another script)
        public static void SetText(RichTextBox box, string text, SyntaxLanguage language)
        {
            text = text ?? "";
            if (language == SyntaxLanguage.None || !SyntaxRtf.FitsHighlightLimit(text))
            {
                box.Clear();
                box.Font = CodeFont;
                box.ForeColor = ColorOf(TokenKind.Default);
                box.Text = text;
                return;
            }
            LoadRtf(box, text, language);
        }

        // The text coloured, in the viewer's font and palette, into the box as an RTF stream (SyntaxRtf.ToRtfStream)
        private static void LoadRtf(RichTextBox box, string text, SyntaxLanguage language)
        {
            using (var rtf = SyntaxRtf.ToRtfStream(text, language, CodeFont.Name, CodeFont.SizeInPoints, Palette))
                box.LoadFile(rtf, RichTextBoxStreamType.RichText);
        }

        // Colours an editable box again, keeping caret, scroll position and undo: EM_SETTEXTEX with ST_KEEPUNDO (LoadFile
        // would empty it) while the undo is suspended, so the same text in colour is no step and Ctrl+Z takes back the typing
        public static void Rehighlight(RichTextBox box, SyntaxLanguage language)
        {
            var text = box.Text;
            if (!SyntaxRtf.FitsHighlightLimit(text)) return; // As SetText: past the limit plain, not coloured anew after every pause in typing
            var selStart = box.SelectionStart;
            var selLength = box.SelectionLength;
            var scroll = GetScrollPos(box);

            NativeControl.WithoutRedraw(box, () =>
            {
                WithoutUndo(box, () =>
                {
                    SetRtf(box, SyntaxRtf.ToRtf(text, language, CodeFont.Name, CodeFont.SizeInPoints, Palette));
                    // RichEdit drops the RTF's last \par: a line break at the very end would go, and Enter there come back
                    if (box.TextLength < text.Length && text.EndsWith("\n", StringComparison.Ordinal)) box.AppendText("\n");
                });
                box.Select(Math.Min(selStart, box.TextLength), selLength);
                SetScrollPos(box, scroll);
            });
        }

        private static void SetRtf(RichTextBox box, string rtf)
        {
            var options = new NativeMethods.SETTEXTEX { flags = NativeMethods.ST_KEEPUNDO };
            var bytes = Marshal.StringToHGlobalAnsi(rtf); // RTF is ASCII
            try { NativeMethods.SendMessage(box.Handle, NativeMethods.EM_SETTEXTEX, ref options, bytes); }
            finally { Marshal.FreeHGlobal(bytes); }
        }

        // A change of the box that is no step of its undo
        internal static void WithoutUndo(RichTextBox box, Action change)
        {
            var document = TextDocument(box);
            Undo(document, NativeMethods.tomSuspend);
            try { change(); }
            finally { Undo(document, NativeMethods.tomResume); }
        }

        // The box's Text Object Model document (ITextDocument), late bound: only its Undo is used
        private static object TextDocument(RichTextBox box)
        {
            NativeMethods.SendMessage(box.Handle, NativeMethods.EM_GETOLEINTERFACE, IntPtr.Zero, out var ole);
            return ole;
        }

        private static void Undo(object document, int count) =>
            document?.GetType().InvokeMember("Undo", System.Reflection.BindingFlags.InvokeMethod, null, document, new object[] { count });

        // Attaches debounced live highlighting to an editable RichTextBox
        public static void AttachLiveHighlighting(RichTextBox box, SyntaxLanguage language, int delayMs = 350)
        {
            var timer = new Timer { Interval = delayMs };
            var busy = false;
            timer.Tick += (s, e) =>
            {
                timer.Stop();
                if (busy || box.IsDisposed) return;
                busy = true;
                try { Rehighlight(box, language); }
                finally { busy = false; }
            };
            box.TextChanged += (s, e) =>
            {
                if (busy) return;
                timer.Stop();
                timer.Start();
            };
            box.Disposed += (s, e) => timer.Dispose();
        }

        #endregion

        #region Tooltip markup

        // T-SQL as DevExpress tooltip markup (AllowHtmlText) in the statement text's font and palette at Theme.TipSize.
        // At most TipLines lines, then "…": a tooltip taller than the screen shows no more, and thousands of lines
        // would take long to lay out on every hover
        // A line wider than Theme.TipTextWidth is cut with an ellipsis (TipColumns), so one long line does not widen
        // the tooltip. Cut while coloured, so a comment or string cut off keeps the colours after it right
        // Markup characters are escaped (< as &lt;, & doubled: &amp; shows nothing there); a tab becomes spaces to the
        // next stop of four, the markup draws it as one space
        private const int TipLines = 75;

        public static string ToTooltipMarkup(string text)
        {
            text = (text ?? "").Replace("\r\n", "\n").Replace('\r', '\n');
            var cut = text.Length;
            for (int i = 0, lines = 1; i < text.Length; i++)
                if (text[i] == '\n' && ++lines > TipLines) { cut = i; break; }
            var shown = cut < text.Length ? text.Substring(0, cut) : text;
            var hidden = CutLines(shown, TipColumns);

            var sb = new StringBuilder(shown.Length * 2 + 64);
            sb.Append("<font='").Append(CodeFont.Name).Append("' size=").Append(Theme.TipSize.Points.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)).Append('>');
            var column = 0;
            var open = false;
            var current = Color.Empty;
            SqlSyntax.ScanSql(shown, (start, length, kind) =>
            {
                var c = ColorOf(kind);
                if (!open || c != current) // One colour tag per run of tokens of a colour, not per token
                {
                    if (open) sb.Append("</color>");
                    sb.Append("<color=").Append(c.R).Append(',').Append(c.G).Append(',').Append(c.B).Append('>');
                    open = true;
                    current = c;
                }
                for (var i = start; i < start + length; i++)
                {
                    var ch = shown[i];
                    if (hidden != null && hidden[i])
                    {
                        if (i == 0 || !hidden[i - 1]) sb.Append('…');
                        continue; // Never a line break: CutLines leaves them
                    }
                    switch (ch)
                    {
                        case '<': sb.Append("&lt;"); break;
                        case '>': sb.Append("&gt;"); break;
                        case '&': sb.Append("&&"); break;
                        case '\t': var n = 4 - column % 4; sb.Append(' ', n); column += n; continue;
                        case '\n': sb.Append('\n'); column = 0; continue;
                        default: sb.Append(ch); break;
                    }
                    column++;
                }
            });
            if (open) sb.Append("</color>");
            if (cut < text.Length) sb.Append("\n…");
            return sb.Append("</font>").ToString();
        }

        // Characters left out of lines wider than columns (a tab to the next stop of four), so the rest and an ellipsis
        // fit; null when every line fits
        private static bool[] CutLines(string text, int columns)
        {
            bool[] hidden = null;
            for (var start = 0; start < text.Length;)
            {
                var end = text.IndexOf('\n', start);
                if (end < 0) end = text.Length;
                int column = 0, cutAt = -1;
                for (var i = start; i < end; i++)
                {
                    var ch = text[i];
                    var w = ch == '\t' ? 4 - column % 4 : 1;
                    if (cutAt < 0 && column + w > columns - 1) cutAt = i;
                    column += w;
                }
                if (column > columns)
                {
                    hidden = hidden ?? new bool[text.Length];
                    for (var i = cutAt; i < end; i++) hidden[i] = true;
                }
                start = end + 1;
            }
            return hidden;
        }

        // Columns of the code font (fixed-width) in Theme.TipTextWidth at the screen's dpi; measured once
        private static int TipColumns => _tipColumns > 0 ? _tipColumns : (_tipColumns = MeasureTipColumns());
        private static int _tipColumns;

        private static int MeasureTipColumns()
        {
            using (var font = new Font(CodeFont.Name, Theme.TipSize.Points))
            using (var g = Graphics.FromHwnd(IntPtr.Zero))
            {
                var sample = new string('0', 100);
                var w = TextRenderer.MeasureText(g, sample, font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding).Width / 100f;
                return Math.Max(40, (int)(Theme.TipTextWidth.Px * g.DpiX / 96f / Math.Max(1f, w)));
            }
        }

        #endregion

        #region Token API (for owner-drawn controls)

        public struct Token
        {
            public string Text;
            public Color Color;
        }

        // Splits one line of XML into coloured tokens (same rules as the RTF output)
        public static List<Token> TokenizeXml(string text)
        {
            var runs = SqlSyntax.TokenizeXml(text);
            var result = new List<Token>(runs.Count);
            foreach (var r in runs) result.Add(new Token { Text = r.Text, Color = ColorOf(r.Kind) });
            return result;
        }

        #endregion

        #region Scroll position helpers

        private static Point GetScrollPos(RichTextBox box)
        {
            var pt = new NativeMethods.POINT();
            NativeMethods.SendMessage(box.Handle, NativeMethods.EM_GETSCROLLPOS, IntPtr.Zero, ref pt);
            return new Point(pt.X, pt.Y);
        }

        private static void SetScrollPos(RichTextBox box, Point p)
        {
            var pt = new NativeMethods.POINT { X = p.X, Y = p.Y };
            NativeMethods.SendMessage(box.Handle, NativeMethods.EM_SETSCROLLPOS, IntPtr.Zero, ref pt);
        }

        private static class NativeMethods
        {
            public const int WM_USER = 0x0400;
            public const int EM_GETSCROLLPOS = WM_USER + 221;
            public const int EM_SETSCROLLPOS = WM_USER + 222;
            public const int EM_GETOLEINTERFACE = WM_USER + 60;
            public const int EM_SETTEXTEX = WM_USER + 97, ST_KEEPUNDO = 1;
            public const int tomSuspend = -9999995, tomResume = -9999994;

            [StructLayout(LayoutKind.Sequential)]
            public struct POINT { public int X; public int Y; }

            [StructLayout(LayoutKind.Sequential)]
            public struct SETTEXTEX { public int flags; public int codepage; }

            [DllImport("user32.dll", CharSet = CharSet.Auto)]
            public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, ref POINT lParam);

            [DllImport("user32.dll")]
            public static extern IntPtr SendMessage(IntPtr hWnd, int msg, ref SETTEXTEX wParam, IntPtr lParam);

            [DllImport("user32.dll")]
            public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, [MarshalAs(UnmanagedType.IUnknown)] out object lParam);
        }

        #endregion
    }
}
