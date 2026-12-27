using ExecutionPlan.Render;
using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ExecutionPlan.Viewer
{
    // Code boxes: a RichTextBox on RichEdit 5.0 (msftedit.dll, part of Windows) instead of .NET Framework's RichEdit
    // 2.0 / 3.0, whose RTF load time grows with the square of the colour runs: 300,000 characters of coloured T-SQL
    // took 1.5 s, 5.0 takes 0.07 s (a million: 0.24 s). Without the DLL it stays 2.0
    // Selection is 2.0's classic one, by characters in the system's highlight colours:
    // - RichEdit starts with auto word selection on (a drag snaps to whole words), and RichTextBox sends
    // AutoWordSelection = false (its default) only on a change
    // - 5.0 lays a translucent selection over the text in a pass of its own, and words already selected flicker during a drag
    public class CodeTextBox : RichTextBox
    {
        private static readonly bool RichEdit50 = LoadLibrary("msftedit.dll") != IntPtr.Zero;
        private const int EM_SETOPTIONS = 0x44D, ECOOP_AND = 3, ECO_AUTOWORDSELECTION = 1;
        private const int EM_SETEDITSTYLEEX = 0x400 + 275, SES_EX_NOACETATESELECTION = 0x00100000;
        private const int EM_REPLACESEL = 0xC2, EM_UNDO = 0xC7, EM_REDO = 0x400 + 84, WM_PASTE = 0x302, EM_PASTESPECIAL = 0x400 + 64;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr LoadLibrary(string fileName);

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

        // The whole text replaced as one step of the undo (setting Text empties the undo)
        public void ReplaceText(string text)
        {
            SelectAll();
            ReplaceSelection(text);
        }

        // The selection replaced as one step of the undo
        public void ReplaceSelection(string text) => SendMessage(Handle, EM_REPLACESEL, (IntPtr)1, text ?? "");

        private const int LongSelection = 1000;

        // The text in one colour before another takes the place of a long selection, no step of the undo: RichEdit's time for
        // that grows with the square of the colour runs (200 KB of T-SQL: 7 s, so 0.04 s). The colours come back with TextChanged
        private void TakeColoursOff()
        {
            int start = SelectionStart, length = SelectionLength;
            if (ReadOnly || length < LongSelection) return;
            NativeControl.WithoutRedraw(this, () => SyntaxHighlighter.WithoutUndo(this, () =>
            {
                SelectAll(); // Not the selection alone: one from the start of the text stays slow
                SelectionColor = ForeColor;
                Select(start, length);
            }));
        }

        // RichEdit's own formatting keys (alignment, line spacing, sub- and superscript): they do nothing here, code is
        // plain text. The window's Ctrl+E and Ctrl+R come before the box sees them
        private static readonly Keys[] FormatKeys = { Keys.L, Keys.E, Keys.R, Keys.J, Keys.D1, Keys.D2, Keys.D5, Keys.Oemplus };

        // Undo and redo: RichEdit selects what a step put back (after ReplaceText the whole text); the caret stays where it was instead
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Handled || !e.Control || e.Alt) return;
            if (e.Modifiers == Keys.Control && (e.KeyCode == Keys.Z || e.KeyCode == Keys.Y))
            {
                if (e.KeyCode == Keys.Z) Undo(); else Redo();
            }
            else if (Array.IndexOf(FormatKeys, e.KeyCode) < 0) return;
            e.Handled = e.SuppressKeyPress = true;
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == EM_REPLACESEL || m.Msg == WM_PASTE || m.Msg == EM_PASTESPECIAL) TakeColoursOff();
            if (m.Msg != EM_UNDO && m.Msg != EM_REDO) { base.WndProc(ref m); return; }
            var caret = SelectionStart;
            base.WndProc(ref m);
            if (TextLength > 0 && SelectionLength == TextLength) Select(Math.Min(caret, TextLength), 0);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (!AutoWordSelection) SendMessage(Handle, EM_SETOPTIONS, (IntPtr)ECOOP_AND, (IntPtr)~ECO_AUTOWORDSELECTION);
            if (RichEdit50) SendMessage(Handle, EM_SETEDITSTYLEEX, (IntPtr)SES_EX_NOACETATESELECTION, (IntPtr)SES_EX_NOACETATESELECTION);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                if (RichEdit50) cp.ClassName = "RICHEDIT50W";
                return cp;
            }
        }
    }
}
