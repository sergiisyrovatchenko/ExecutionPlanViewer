using DevExpress.Skins;
using DevExpress.Utils.Drawing;
using DevExpress.Utils.Menu;
using ExecutionPlan.Core;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;

namespace ExecutionPlan.Viewer
{
    // Overview tab: always first, never closed. A row per open tab with the whole plan's totals, so before and after
    // are read side by side. A click selects, a double-click or Enter shows the tab, Delete or the menu closes it; the menu compares two plans
    // On the left the start panel: logo, ways to open a plan, recent files, and at the bottom the author's links and the version as a link to the releases
    public sealed partial class OverviewPage : UserControl
    {
        #region Events

        private bool _layoutAttached;

        public event Action<OverviewEntry> ShowRequested;
        public event Action<OverviewEntry> CloseRequested;
        // A row's menu built: the host adds the tab's items under its Compare with
        public event Action<OverviewEntry, DXPopupMenu> RowMenuShowing;
        // The selected row's plan (A) against another row's (B): the row menu's Compare with
        public event Action<OverviewEntry, OverviewEntry> CompareRequested;
        // The start panel's buttons: the host runs the same command as the Open button and its list
        public event Action OpenRequested, PasteRequested, ServerRequested, StatsRequested;
        // A recent file clicked (or Enter, or its menu's Open): the host opens it
        public event Action<string> RecentRequested;
        // Recent file's menu, Compare with: the host opens both (where not open yet) and compares the first with the second
        public event Action<string, string> RecentCompareRequested;
        // A recent file to take out of the list (Delete, its menu); the host removes it and shows the list again
        public event Action<string> RecentRemoveRequested;
        // "Clear" over the list
        public event Action RecentClearRequested;

        #endregion

        #region Setup

        public OverviewPage()
        {
            InitializeComponent();
            _logo.SvgImage = DevExpress.Utils.Svg.SvgImage.FromResources("ExecutionPlan.Viewer.Resources.Logo.svg", typeof(OverviewPage).Assembly);
            _version.Text = VersionLine;
            _grid.ShowRequested += e => ShowRequested?.Invoke(e);
            _grid.CloseRequested += e => CloseRequested?.Invoke(e);
            _grid.RowMenuShowing += (e, menu) => RowMenuShowing?.Invoke(e, menu);
            _grid.CompareRequested += (a, b) => CompareRequested?.Invoke(a, b);
        }

        public OverviewPage(UserSettings settings) : this() { UseSettings(settings); }

        // The settings the grid's column widths and order are remembered in (once)
        public void UseSettings(UserSettings settings)
        {
            if (_layoutAttached) return;
            _layoutAttached = true;
            GridLayout.Attach(_grid, "grid.overview", settings ?? new UserSettings());
        }

        // A row for each tab; their files and otherFiles are the recent files marked open
        public void ShowPlans(IEnumerable<OverviewEntry> entries, IEnumerable<string> otherFiles = null)
        {
            var list = entries?.ToList() ?? new List<OverviewEntry>();
            _grid.Show(list);
            var open = new HashSet<string>(list.Select(e => e.FilePath).Concat(otherFiles ?? new string[0]).Where(f => f != null), StringComparer.OrdinalIgnoreCase);
            if (open.SetEquals(_openFiles)) return;
            _openFiles = open;
            _recentList.Invalidate();
        }

        // The grid itself: its selected row for a tab's Compare with, the tests
        public OverviewGrid Grid => _grid;

        #endregion

        #region Recent files

        // Recent files, newest first; an empty list says what will be listed. Whether a file is still there is not
        // asked (a share that does not answer would hold the window): a click on one that is gone tells
        public void ShowRecentFiles(IReadOnlyList<RecentFile> files)
        {
            files = files ?? new RecentFile[0];
            _recentList.BeginUpdate();
            try
            {
                _recentList.Items.Clear();
                foreach (var f in files) _recentList.Items.Add(f);
            }
            finally { _recentList.EndUpdate(); }
            _recentList.SelectedIndex = -1;
            LayoutRecentList();
            _recentList.Visible = files.Count > 0;
            _recentClear.Visible = files.Count > 0;
            _recentEmpty.Visible = files.Count == 0;
        }

        // As high as its rows, down to the footer at most. Sized here, not anchored to the bottom: laid out small while
        // hidden, a list anchored top and bottom in a panel lower than its top moved above the panel's top for good
        private void LayoutRecentList()
        {
            var room = _footer.Top - 12 - _recentList.Top;
            var height = Math.Max(0, Math.Min(_recentList.ItemCount * _recentList.ItemHeight + 2, room));
            if (_recentList.Height != height) _recentList.Height = height;
        }

        private void OnStartPanelResize(object sender, EventArgs e) => LayoutRecentList();

        // "Version 0.2.0": the version of the assembly (Version.cs)
        public static string VersionLine => "Version " + typeof(OverviewPage).Assembly.GetName().Version.ToString(3);

        // The files the list shows (tests)
        public IReadOnlyList<string> RecentFiles => _recentList.Items.Cast<RecentFile>().Select(f => f.Path).ToList();

        private RecentFile RecentAt(Point p)
        {
            var i = _recentList.IndexFromPoint(p);
            return i >= 0 ? _recentList.Items[i] as RecentFile : null;
        }

        // The files of the plan and deadlock tabs (ShowPlans): their rows in the list have a dot
        private HashSet<string> _openFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Row under the pointer (-1: none), drawn highlighted: the list tracks it only while it has the focus
        private int _hotRecent = -1;

        private void OnRecentMouseMove(object sender, MouseEventArgs e)
        {
            var i = _recentList.IndexFromPoint(e.Location);
            if (i == _hotRecent) return;
            _hotRecent = i;
            _recentList.Invalidate();
        }

        private void OnRecentMouseLeave(object sender, EventArgs e)
        {
            if (_hotRecent < 0) return;
            _hotRecent = -1;
            _recentList.Invalidate();
        }

        // A left click opens the file, a right click shows its menu
        private void OnRecentMouseClick(object sender, MouseEventArgs e)
        {
            var file = RecentAt(e.Location);
            if (file == null) return;
            if (e.Button == MouseButtons.Left) RecentRequested?.Invoke(file.Path);
            else if (e.Button == MouseButtons.Right) ShowRecentMenu(file.Path, e.Location);
        }

        // Enter opens the current row, Delete removes it
        private void OnRecentKeyDown(object sender, KeyEventArgs e)
        {
            if (!(_recentList.SelectedItem is RecentFile file)) return;
            if (e.KeyCode == Keys.Enter) { RecentRequested?.Invoke(file.Path); e.Handled = true; }
            else if (e.KeyCode == Keys.Delete) { RecentRemoveRequested?.Invoke(file.Path); e.Handled = true; }
        }

        private void OnRecentClearClick(object sender, EventArgs e) => RecentClearRequested?.Invoke();

        private void ShowRecentMenu(string path, Point location) =>
            MenuManagerHelper.ShowMenu(RecentMenu(path), _recentList.LookAndFeel, null, _recentList, location);

        // Menu of a recent file: Open, Compare with each of the others (two plans, no deadlock), Remove from list
        public DXPopupMenu RecentMenu(string path)
        {
            var menu = new DXPopupMenu();
            menu.Items.Add(new DXMenuItem("Open", (s, a) => RecentRequested?.Invoke(path)) { ImageOptions = { SvgImage = Icons.Get(Icons.Open) } });
            var plans = _recentList.Items.Cast<RecentFile>().Where(f => !f.IsDeadlock && !DeadlockView.IsDeadlockFile(f.Path)).Select(f => f.Path).ToList();
            var others = plans.Contains(path, StringComparer.OrdinalIgnoreCase)
                ? plans.Where(f => !string.Equals(f, path, StringComparison.OrdinalIgnoreCase)).ToList() : new List<string>();
            if (others.Count > 0)
            {
                var compare = new DXSubMenuItem("Compare with") { ImageOptions = { SvgImage = Icons.Get(Icons.Compare) } };
                foreach (var other in others)
                    compare.Items.Add(new DXMenuItem(CompareCaption(other, others), (s, a) => RecentCompareRequested?.Invoke(path, other)));
                menu.Items.Add(compare);
            }
            menu.Items.Add(new DXMenuItem("Remove from list", (s, a) => RecentRemoveRequested?.Invoke(path))
                { BeginGroup = true, ImageOptions = { SvgImage = Icons.Get(Icons.Close) } });
            return menu;
        }

        // A file of Compare with: its name, with its folder when another of files has the same name
        private static string CompareCaption(string path, IReadOnlyList<string> files)
        {
            var name = SafeName(path);
            return files.Count(f => string.Equals(SafeName(f), name, StringComparison.OrdinalIgnoreCase)) > 1 ? name + "  (" + SafeFolder(path) + ")" : name;
        }

        // The tooltip of a row: the full path, when the file was opened, and whether it is open in a tab
        private void OnRecentTip(object sender, DevExpress.Utils.ToolTipControllerGetActiveObjectInfoEventArgs e)
        {
            if (e.SelectedControl != _recentList) return;
            var i = _recentList.IndexFromPoint(e.ControlMousePosition);
            if (i < 0 || !(_recentList.Items[i] is RecentFile file)) return;
            var text = file.Path;
            if (file.OpenedUtc is DateTime opened)
                text += "\nOpened " + opened.ToLocalTime().ToString("d MMM yyyy, HH:mm", System.Globalization.CultureInfo.InvariantCulture);
            if (_openFiles.Contains(file.Path)) text += "\nOpen in a tab";
            e.Info = new DevExpress.Utils.ToolTipControlInfo(file, text);
        }

        // The recent files list draws its rows itself: colours and fonts of the start panel (the rest are the designer's)
        private static readonly Color RecentName = Color.FromArgb(30, 30, 30), RecentFolder = Color.FromArgb(110, 110, 110);

        // Row: file name (a grey dot on its right when open in a tab), under it when it was opened (its folder, cut in
        // the middle, for a file listed before times were kept)
        private void OnRecentDrawItem(object sender, DevExpress.XtraEditors.ListBoxDrawItemEventArgs e)
        {
            if (!(e.Item is RecentFile file)) return;
            var b = e.Bounds;
            // Under the pointer, or the current row while the list has the keyboard (Enter / Delete act on it): the
            // skin's button, as the start panel's buttons
            var hot = e.Index == _hotRecent || ((e.State & DrawItemState.Selected) != 0 && _recentList.Focused);
            e.Cache.FillRectangle(_recentList.Appearance.BackColor, b);
            if (hot)
                ObjectPainter.DrawObject(e.Cache, SkinElementPainter.Default,
                    new SkinElementInfo(CommonSkins.GetSkin(_recentList.LookAndFeel)[CommonSkins.SkinButton], b) { State = ObjectState.Hot, ImageIndex = 1 });
            var under = file.OpenedUtc is DateTime opened ? RecentFile.When(opened.ToLocalTime(), DateTime.Now) : SafeFolder(file.Path);
            // GraphicsCache.DrawString (GDI+): the list paints through a buffer with a translated Graphics, which
            // TextRenderer (GDI) would ignore and draw at the top of the panel
            var nameRect = new Rectangle(b.X + 6, b.Y + 3, b.Width - 24, 19);
            var underRect = new Rectangle(b.X + 6, b.Y + 21, b.Width - 10, 16);
            e.Cache.DrawString(SafeName(file.Path), RecentNameFont, e.Cache.GetSolidBrush(RecentName), nameRect, RecentNameFormat);
            e.Cache.DrawString(under, RecentFolderFont, e.Cache.GetSolidBrush(RecentFolder), underRect, RecentFolderFormat);
            if (_openFiles.Contains(file.Path))
            {
                var g = e.Cache.Graphics;
                var smoothing = g.SmoothingMode;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.FillEllipse(e.Cache.GetSolidBrush(RecentFolder), b.Right - 14, nameRect.Top + nameRect.Height / 2 - 3, 7, 7);
                g.SmoothingMode = smoothing;
            }
            e.Handled = true;
        }

        private static string SafeName(string path)
        {
            try { return System.IO.Path.GetFileName(path); } catch (ArgumentException) { return path; }
        }

        private static string SafeFolder(string path)
        {
            try { return System.IO.Path.GetDirectoryName(path); } catch (ArgumentException) { return ""; }
        }

        private static readonly StringFormat RecentNameFormat = new StringFormat(StringFormatFlags.NoWrap) { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, HotkeyPrefix = System.Drawing.Text.HotkeyPrefix.None };
        private static readonly StringFormat RecentFolderFormat = new StringFormat(StringFormatFlags.NoWrap) { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisPath, HotkeyPrefix = System.Drawing.Text.HotkeyPrefix.None };
        private static readonly Font RecentNameFont = new Font("Segoe UI", 10f);
        private static readonly Font RecentFolderFont = new Font("Segoe UI", 8.25f);

        #endregion

        #region Start panel buttons

        private void OnOpenClick(object sender, EventArgs e) => OpenRequested?.Invoke();
        private void OnPasteClick(object sender, EventArgs e) => PasteRequested?.Invoke();
        private void OnServerClick(object sender, EventArgs e) => ServerRequested?.Invoke();
        private void OnStatsClick(object sender, EventArgs e) => StatsRequested?.Invoke();

        // A button's shortcut (its Tag) in grey on its right
        private void OnButtonPaint(object sender, PaintEventArgs e)
        {
            var button = (Control)sender;
            if (!(button.Tag is string keys)) return;
            TextRenderer.DrawText(e.Graphics, keys, RecentFolderFont, new Rectangle(0, 0, button.Width - 10, button.Height), RecentFolder,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        }

        #endregion

        #region Links

        public const string GitHubUrl = "https://github.com/sergiisyrovatchenko/ExecutionPlanViewer";
        public const string LinkedInUrl = "https://linkedin.com/in/sergiisyrovatchenko/";

        // In the default browser
        private void OnGitHubClick(object sender, EventArgs e) => Program.OpenLink(this, GitHubUrl);
        private void OnLinkedInClick(object sender, EventArgs e) => Program.OpenLink(this, LinkedInUrl);
        private void OnVersionClick(object sender, EventArgs e) => Program.OpenLink(this, GitHubUrl + "/releases");

        #endregion
    }

    // One open tab as the Overview lists it: its caption, file, state and model
    public sealed class OverviewEntry
    {
        // The tab caption (file name, "Plan N", "Plan N (server / db)", "(empty)")
        public string Title;
        // The file the plan came from; null for clipboard, server and dropped text
        public string FilePath;
        // True while the tab is still parsing its plan
        public bool IsLoading;
        // The plan; null for an empty or still loading tab
        public PlanDocument Plan;
        // Whatever the host needs to find the tab again (the PlanView, CompareView or DeadlockView)
        public object Tag;
        // Tab's own icon over its plan's kind: a compare, deadlock or execution stats tab's, a server tab's before its plan comes
        public string Icon;
    }
}
