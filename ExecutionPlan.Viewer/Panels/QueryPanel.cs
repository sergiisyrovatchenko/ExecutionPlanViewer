using DevExpress.XtraBars;
using DevExpress.XtraBars.Docking;
using DevExpress.XtraEditors;
using ExecutionPlan.Core.Text;
using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace ExecutionPlan.Viewer
{
    // Query panel: the query of the active server plan tab (ServerPlanView.Editor; every such tab's editor is in the
    // panel, the active one's shown), in the server tabs' layout alone (MainForm.ShowLayoutOf)
    // Header, left to right: Connection, Get plan (Stop while the query runs; F5), the plan kind (Ctrl+M switches),
    // Open (Ctrl+O, or a dropped file), Save (Ctrl+S). A plan got leaves the Query in front. Menu: Undo, the text
    // panels' items (MainForm), Comment Out, Uncomment, Format SQL
    // Panel and buttons are the designer's, this class drives them and the plan kind's list over its button (PanelHeaders.AddBox)
    public sealed class QueryPanel
    {
        #region Setup

        // Given by the main window
        public DockPanel Panel;
        public Control Host;
        public BarManager Bars;
        public PopupMenu Menu;
        public BarItem UndoItem, FormatItem;
        public BarItem[] CommentItems;
        public PanelHeaders Headers;
        public Action<ServerPlanView> ChangeConnection;

        private const int PlanKindWidth = 130;
        public readonly ComboBoxEdit PlanKind = new ComboBoxEdit { TabStop = false, ToolTip = "The plan to get: estimated (compiled only) or actual (the query runs; Ctrl+M)" };

        private bool _showing; // The buttons being set to the tab's: their Checked events are not the user's

        // The tab whose query is shown; null on any other tab
        public ServerPlanView View { get; private set; }
        public CodeTextBox Editor => View?.Editor;

        public void Attach()
        {
            Panel.CustomButtonClick += OnButtonClick;
            Menu.BeforePopup += OnMenuBeforePopup;
            // A choice, not a place to type: no focus frame, the focus back in the query once the list closes
            PlanKind.Properties.TextEditStyle = DevExpress.XtraEditors.Controls.TextEditStyles.DisableTextEditor;
            PlanKind.Properties.AllowFocused = false;
            PlanKind.Properties.Items.AddRange(new[] { "ESTIMATED PLAN", "ACTUAL PLAN" });
            PlanKind.Closed += (s, e) => Editor?.Focus();
            PlanKind.SelectedIndexChanged += (s, e) =>
            {
                if (_showing || View == null) return;
                View.Actual = PlanKind.SelectedIndex == 1;
                ShowButtons();
            };
            Headers.AddBox(Panel, Button("PlanKind"), PlanKind, PlanKindWidth);
        }

        #endregion

        #region The active tab

        // Shows the query of view (null: none); the tab's editor comes into the panel the first time
        public void Bind(ServerPlanView view)
        {
            View = view;
            if (view != null && view.Editor.Parent != Host)
            {
                var editor = view.Editor;
                Bars.SetPopupContextMenu(editor, Menu);
                editor.KeyDown += OnEditorKeyDown;
                editor.TextChanged += OnEditorTextChanged;
                editor.DragEnter += OnEditorDragEnter;
                editor.DragDrop += OnEditorDragDrop;
                view.RunningChanged += OnRunningChanged;
                Host.Controls.Add(editor);
            }
            foreach (Control c in Host.Controls) c.Visible = c == view?.Editor;
            ShowButtons();
        }

        // The tab gone to another window (or closed): its editor leaves the panel, with this window's handlers
        public void Release(ServerPlanView view)
        {
            if (View == view) View = null;
            var editor = view.Editor;
            if (editor.IsDisposed || editor.Parent != Host) return;
            Bars.SetPopupContextMenu(editor, null);
            editor.KeyDown -= OnEditorKeyDown;
            editor.TextChanged -= OnEditorTextChanged;
            editor.DragEnter -= OnEditorDragEnter;
            editor.DragDrop -= OnEditorDragDrop;
            view.RunningChanged -= OnRunningChanged;
            Host.Controls.Remove(editor);
        }

        private void OnEditorTextChanged(object sender, EventArgs e)
        {
            if (sender == Editor) Button("SaveQuery").Enabled = Editor.TextLength > 0;
        }

        private void OnRunningChanged(ServerPlanView view)
        {
            if (view == View) ShowButtons();
        }

        #endregion

        #region Header buttons

        private CustomHeaderButton Button(string tag) => Panel.CustomHeaderButtons.OfType<CustomHeaderButton>().Single(b => b.Tag as string == tag);

        // Tab's choices on the buttons: Get plan with the plan kind's icon, or Stop while its query runs; Save while
        // there is a query. Again after a layout is loaded: it brings the buttons as they were saved
        public void ShowButtons()
        {
            var view = View;
            if (view == null) return;
            _showing = true;
            try
            {
                PlanKind.SelectedIndex = view.Actual ? 1 : 0;
                var run = Button("GetPlan");
                run.ToolTip = view.IsRunning ? "Stop the query" : "Get the " + (view.Actual ? "actual" : "estimated") + " plan of the query (F5)";
                run.ImageOptions.SvgImage = Icons.Get(view.IsRunning ? Icons.Stop : view.Actual ? Icons.Actual : Icons.Estimated);
                Button("SaveQuery").Enabled = view.Editor.TextLength > 0;
                Button("OpenQuery").Enabled = Button("Connection").Enabled = !view.IsRunning;
            }
            finally { _showing = false; }
        }

        private void OnButtonClick(object sender, DevExpress.XtraBars.Docking2010.ButtonEventArgs e)
        {
            var tag = (e.Button as CustomHeaderButton)?.Tag as string;
            if (tag == "GetPlan") GetPlan();
            else if (tag == "Connection" && View != null && !View.IsRunning) ChangeConnection(View);
            else if (tag == "OpenQuery") OpenFile();
            else if (tag == "SaveQuery") SaveFile();
        }

        // Get plan, or Stop while the query runs
        public void GetPlan()
        {
            var view = View;
            if (view == null) return;
            if (view.IsRunning) view.Stop();
            else _ = view.GetPlanAsync();
        }

        #endregion

        #region The editor

        private bool _chord; // Ctrl+K pressed: Ctrl+C or Ctrl+U next comments or uncomments

        // F5 gets the plan, Ctrl+M switches the actual plan, Ctrl+K, Ctrl+C comments the lines out and Ctrl+K, Ctrl+U
        // uncomments them (as Management Studio); Ctrl+V and Shift+Insert paste as the menu does, Ctrl+O opens a file, Ctrl+S saves it
        private void OnEditorKeyDown(object sender, KeyEventArgs e)
        {
            var chord = _chord;
            _chord = false;
            if (e.KeyCode == Keys.ControlKey) { _chord = chord; return; } // Ctrl held on between the two
            if (e.Control && e.KeyCode == Keys.K) _chord = true;
            else if (chord && e.Control && (e.KeyCode == Keys.C || e.KeyCode == Keys.U)) Comment(e.KeyCode == Keys.C);
            else if (e.KeyCode == Keys.F5 && e.Modifiers == Keys.None) GetPlan();
            else if (e.Control && e.KeyCode == Keys.M && View != null) { View.Actual = !View.Actual; ShowButtons(); }
            else if (e.Control && e.KeyCode == Keys.O) OpenFile();
            else if (e.Control && e.KeyCode == Keys.S) SaveFile();
            else if ((e.Control && e.KeyCode == Keys.V) || (e.Shift && e.KeyCode == Keys.Insert)) PastePlainText();
            else return;
            e.Handled = e.SuppressKeyPress = true;
        }

        // Undo as Ctrl+Z, a step at a time (typing, a paste, Format SQL, an opened file), off with nothing to undo.
        // Cut, Copy, Paste, Select all: the text panels' (MainForm.OnTextMenuBeforePopup)
        private void OnMenuBeforePopup(object sender, CancelEventArgs e)
        {
            var editor = Editor;
            UndoItem.Enabled = editor != null && !editor.ReadOnly && editor.CanUndo;
            FormatItem.Enabled = editor != null && !editor.ReadOnly && editor.TextLength > 0;
            foreach (var item in CommentItems) item.Enabled = FormatItem.Enabled;
        }

        public void Undo() => Editor?.Undo();

        public void Format()
        {
            if (Editor != null && !Editor.ReadOnly) SetQuery(SqlFormatter.Format(Editor.Text));
        }

        // Lines of the selection (one ending at a line's start leaves that line), or the caret's: "--" before each at their
        // least indent, blank ones left; uncommented, the "--" after the indent goes. One undo step, the lines selected after
        public void Comment(bool comment)
        {
            var editor = Editor;
            if (editor == null || editor.ReadOnly || editor.TextLength == 0) return;
            var text = editor.Text;
            var start = editor.SelectionStart;
            var end = start + editor.SelectionLength;
            if (end > start && text[end - 1] == '\n') end--;
            var from = start == 0 ? 0 : text.LastIndexOf('\n', start - 1) + 1;
            var to = text.IndexOf('\n', end);
            if (to < 0) to = text.Length;
            var lines = text.Substring(from, to - from).Split('\n');
            int Indent(string line) => line.Length - line.TrimStart(' ', '\t').Length;
            var indent = lines.Where(l => l.Trim().Length > 0).Select(Indent).DefaultIfEmpty(0).Min();
            var result = string.Join("\n", lines.Select(l =>
                l.Trim().Length == 0 ? l
                : comment ? l.Insert(indent, "--")
                : string.CompareOrdinal(l, Indent(l), "--", 0, 2) == 0 ? l.Remove(Indent(l), 2) : l));
            if (result == text.Substring(from, to - from)) return;
            editor.Select(from, to - from);
            editor.ReplaceSelection(result);
            editor.Select(from, result.Length);
            SyntaxHighlighter.Rehighlight(editor, SyntaxLanguage.Sql);
        }

        #endregion

        #region Script files

        public void OpenFile()
        {
            if (Editor == null || Editor.ReadOnly) return;
            using (var dlg = new OpenFileDialog { Filter = @"SQL scripts (*.sql)|*.sql|All files (*.*)|*.*", Title = @"Open query" })
                if (dlg.ShowDialog(Panel.FindForm()) == DialogResult.OK) LoadFile(dlg.FileName);
        }

        // Query into a .sql file, UTF-8 with a BOM as Management Studio saves it; the last file opened or saved is offered
        public void SaveFile()
        {
            var view = View;
            if (view == null || view.Editor.TextLength == 0) return;
            using (var dlg = new SaveFileDialog { Filter = @"SQL scripts (*.sql)|*.sql|All files (*.*)|*.*", Title = @"Save query", DefaultExt = "sql", FileName = view.QueryFile ?? "Query.sql" })
            {
                if (dlg.ShowDialog(Panel.FindForm()) != DialogResult.OK) return;
                try { File.WriteAllText(dlg.FileName, view.Editor.Text.Replace("\r\n", "\n").Replace("\n", "\r\n"), new UTF8Encoding(true)); }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is System.Security.SecurityException)
                {
                    XtraMessageBox.Show(Panel.FindForm(), ex.Message, "Save query", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }
                view.QueryFile = dlg.FileName;
            }
        }

        // A file dragged from Explorer onto the query: the first one is taken
        private void OnEditorDragEnter(object sender, DragEventArgs e) =>
            e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) && !((CodeTextBox)sender).ReadOnly ? DragDropEffects.Copy : DragDropEffects.None;

        private void OnEditorDragDrop(object sender, DragEventArgs e)
        {
            if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0) LoadFile(files[0]);
        }

        // The script replaces the query; one that cannot be read says why and leaves the query as it was
        public void LoadFile(string path)
        {
            string text;
            try { text = ReadScript(path); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is System.Security.SecurityException)
            {
                XtraMessageBox.Show(Panel.FindForm(), ex.Message, "Open query", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            SetQuery(text);
            if (View != null) View.QueryFile = path;
        }

        private static readonly Encoding StrictUtf8 = new UTF8Encoding(false, true);

        // A script as Management Studio saves it: UTF-8 or UTF-16 with a BOM, UTF-8 without; failing UTF-8, the ANSI
        // code page (an older tool's Windows-1251 or 1252)
        // Zero bytes without a BOM: UTF-16 (cmd /u writes it so), a Latin letter's zero after it, or before it in big-endian. The editor cuts a text at a zero
        internal static string ReadScript(string path)
        {
            var bytes = File.ReadAllBytes(path);
            var zero = Array.IndexOf(bytes, (byte)0);
            if (zero >= 0 && !HasBom(bytes)) return (zero % 2 == 1 ? Encoding.Unicode : Encoding.BigEndianUnicode).GetString(bytes);
            try
            {
                using (var reader = new StreamReader(new MemoryStream(bytes), StrictUtf8, detectEncodingFromByteOrderMarks: true))
                    return reader.ReadToEnd();
            }
            catch (DecoderFallbackException) { return Encoding.Default.GetString(bytes); }
        }

        private static bool HasBom(byte[] bytes) =>
            new[] { Encoding.UTF8, Encoding.Unicode, Encoding.BigEndianUnicode }.Any(e => bytes.Take(e.GetPreamble().Length).SequenceEqual(e.GetPreamble()));

        #endregion

        #region Setting the text

        // Text alone: a copy from Management Studio, Word or a browser takes the editor's font and colours, not its own
        private void PastePlainText()
        {
            var text = DataFormats.GetFormat(DataFormats.UnicodeText);
            if (Editor?.CanPaste(text) == true) Editor.Paste(text);
        }

        // The new text as one step of the undo, the caret at its start
        private void SetQuery(string text)
        {
            var editor = Editor;
            if (editor == null) return;
            editor.ReplaceText(text);
            editor.Select(0, 0);
            SyntaxHighlighter.Rehighlight(editor, SyntaxLanguage.Sql);
        }

        #endregion
    }
}
