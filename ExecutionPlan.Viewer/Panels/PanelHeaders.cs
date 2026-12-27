using DevExpress.XtraBars;
using DevExpress.XtraBars.Docking;
using DevExpress.XtraEditors;
using DevExpress.XtraGrid.Views.Grid;
using ExecutionPlan.Core;
using ExecutionPlan.Core.Diagram;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace ExecutionPlan.Viewer
{
    // Buttons in the main window's panel headers: a grid's filter, the Heavy Operators' figures, the Reads' grouping; every
    // other header as tall as the Diagram's with its icons. The buttons are the designer's, this class only drives them
    // Also a search box left of the buttons of some grids (Statements, Operators, Reads, Stats, Warnings, execution
    // stats) and any other control a header holds (AddBox)
    public sealed class PanelHeaders
    {
        #region Setup

        // The panels and what their headers act on, given by the main window
        public DockManager Dock;
        public DockPanel DiagramPanel, HeavyOperatorsPanel, ReadsPanel, QueryPanel, ExecutionStatsPanel;
        public PlanPanels Panels;
        public HeavyOperators HeavyOperators;
        public TableIoGrid TableIo;
        // View > "Percentages by ...": the Heavy Operators' buttons wear their icons
        public BarCheckItem PercentCost, PercentDuration, PercentCpu, PercentIo;

        private static readonly Dictionary<int, Bitmap> Blanks = new Dictionary<int, Bitmap>(); // An icon's room, empty, by size: kept, a header of another DPI may still show it

        // Hooks the headers once the main window has created them: the grids' filters shown from the start
        public void Attach()
        {
            foreach (var kv in Panels.Grids) AddFilter(kv.Key, kv.Value);
            HeavyOperatorsPanel.CustomButtonChecked += OnHeavyOperatorsChecked;
            HeavyOperatorsPanel.CustomButtonUnchecked += OnHeavyOperatorsChecked;
            ReadsPanel.CustomButtonChecked += OnTableIoChecked;
            ReadsPanel.CustomButtonUnchecked += OnTableIoChecked;
            foreach (var panel in new[] { Panels.StatementsPanel, Panels.OperatorsPanel, Panels.ReadsPanel, Panels.StatsPanel, Panels.WarningsPanel })
                AddSearch(panel, Panels.Grids[panel].GridControl);
            PlaceBoxesOnPaint();
        }

        // The boxes (AddBox) laid over their rooms whenever a panel paints its header, hidden with their panels
        private void PlaceBoxesOnPaint()
        {
            void Hook(DockPanel p) { p.Paint += PlaceBoxes; p.ParentChanged += FreeBoxes; }
            foreach (DockPanel p in Dock.Panels) Hook(p);
            Dock.RegisterDockPanel += (s, e) => Hook(e.Panel);
            Dock.VisibilityChanged += (s, e) =>
            {
                foreach (var kv in _boxHosts) if (kv.Value.Visibility != DockVisibility.Visible || Behind(_boxOwners[kv.Key])) kv.Key.Visible = false;
            };
        }

        // Every header as tall as the Diagram's with its icons (DevExpress adds room for a button's image): an empty, disabled
        // button with an icon's room on each panel without a filter button (UpdateFilter). Again after a layout is loaded
        public void Space()
        {
            var blank = Blank();
            foreach (DockPanel p in Dock.Panels)
            {
                if (p.Count > 0 || p == DiagramPanel || p == HeavyOperatorsPanel || p == Panels.TextPanel || p == QueryPanel || p == ExecutionStatsPanel || Panels.Grids.ContainsKey(p)) continue; // A group draws its panels' headers; Statement text has its Format SQL, Query its Get plan, the execution stats list its Refresh
                var spacer = p.CustomHeaderButtons.OfType<CustomHeaderButton>().FirstOrDefault();
                if (spacer == null) p.CustomHeaderButtons.Add(spacer = new CustomHeaderButton { Caption = "", UseCaption = false, Enabled = false, UseImage = true });
                spacer.ImageOptions.Image = blank;
            }
        }

        // The blank icon at this DPI
        private Bitmap Blank() => Blank((int)Math.Round(16 * Dock.Form.DeviceDpi / 96.0));

        // The blank icon of this size, one for every header (HeaviestHeader's too)
        internal static Bitmap Blank(int px)
        {
            if (!Blanks.TryGetValue(px, out var blank)) Blanks[px] = blank = new Bitmap(px, px);
            return blank;
        }

        #endregion

        #region Filters

        // Grid's filter in its panel's header (the grids' own filter panel is off): the designer's two
        // CustomHeaderButtons, Tag "Filter" and "ClearFilter": icon and text ("[Type] In ('INSERT', 'OPEN CURSOR')"), a
        // click opens the Filter Editor; the cross clears it
        // Without a filter the text button stays, empty and disabled, so the header is as tall as the others

        private const int FilterCaptionMax = 120;
        private readonly Dictionary<DockPanel, GridView> _filters = new Dictionary<DockPanel, GridView>();

        // view's filter in panel's header: Attach does it for a plan's grids, the execution stats panel for its list
        public void AddFilter(DockPanel panel, GridView view)
        {
            _filters[panel] = view;
            panel.CustomButtonClick += OnFilterClick;
            UpdateFilter(panel);
            view.ColumnFilterChanged += (s, e) => UpdateFilter(panel);
        }

        // Every filter's header again: a layout loaded brings its buttons as they were saved
        public void UpdateFilters()
        {
            foreach (var panel in _filters.Keys) UpdateFilter(panel);
        }

        private void UpdateFilter(DockPanel panel)
        {
            var view = _filters[panel];
            var text = view.ActiveFilter.IsEmpty ? null : view.GetFilterDisplayText(view.ActiveFilterCriteria);
            var blank = Blank();
            foreach (var b in panel.CustomHeaderButtons.OfType<CustomHeaderButton>())
            {
                var filter = (b.Tag as string) == "Filter";
                if (!filter && (b.Tag as string) != "ClearFilter") continue;
                b.Visible = filter || text != null;
                b.Enabled = text != null;
                b.ImageOptions.Image = text == null ? blank : null;
                b.ImageOptions.SvgImage = text == null ? null : Icons.Get(filter ? Icons.Filter : Icons.ClearFilter);
                b.ImageOptions.SvgImageSize = new Size(16, 16);
                if (!filter) continue;
                b.Caption = text == null ? "" : text.Length > FilterCaptionMax ? text.Substring(0, FilterCaptionMax - 1) + "…" : text;
                b.ToolTip = text == null ? "" : text + Environment.NewLine + "Click to edit the filter";
            }
        }

        private void OnFilterClick(object sender, DevExpress.XtraBars.Docking2010.ButtonEventArgs e)
        {
            var panel = _filters.Keys.FirstOrDefault(p => p.CustomHeaderButtons.Contains(e.Button));
            if (panel == null) return;
            var tag = (e.Button as CustomHeaderButton)?.Tag as string;
            if (tag == "Filter") _filters[panel].ShowFilterEditor(null);
            else if (tag == "ClearFilter") _filters[panel].ActiveFilter.Clear();
        }

        #endregion

        #region Heavy Operators panel

        // Heavy Operators' header: a check button per figure (the designer's four CustomHeaderButtons, Tag the
        // DiagramCostMode), a click hides or shows its tree map, the others take its room. The last one pressed stays
        // pressed: an actual plan shows one figure at least
        // An estimated plan has its cost alone: no buttons, the cost's left empty and disabled to keep the header's height

        private bool _heavyUpdating;

        private IEnumerable<CustomHeaderButton> HeavyOperatorsButtons => HeavyOperatorsPanel.CustomHeaderButtons.OfType<CustomHeaderButton>().Where(b => b.Tag is string);

        private BarCheckItem PercentItem(string mode) =>
            mode == DiagramCostMode.Duration ? PercentDuration : mode == DiagramCostMode.Cpu ? PercentCpu : mode == DiagramCostMode.Io ? PercentIo : PercentCost;

        public void UpdateHeavyOperators(bool actual)
        {
            Space();
            var blank = Blank();
            _heavyUpdating = true;
            try
            {
                foreach (var b in HeavyOperatorsButtons)
                {
                    var mode = (string)b.Tag;
                    var spacer = !actual && mode == DiagramCostMode.Cost;
                    b.Visible = actual || spacer;
                    // A hidden button keeps what it showed: every change lays the header out again (~0.7 ms), and with an actual plan it is as it was
                    if (!b.Visible) continue;
                    b.Enabled = actual;
                    b.Checked = actual && HeavyOperators.Shows(mode);
                    b.ImageOptions.Image = spacer ? blank : null;
                    b.ImageOptions.SvgImage = spacer ? null : PercentItem(mode).ImageOptions.SvgImage;
                    b.ImageOptions.SvgImageSize = new Size(16, 16);
                    b.ToolTip = spacer ? "" : b.Caption;
                }
            }
            finally { _heavyUpdating = false; }
        }

        private void OnHeavyOperatorsChecked(object sender, DevExpress.XtraBars.Docking2010.ButtonEventArgs e)
        {
            if (_heavyUpdating || !(e.Button is CustomHeaderButton b) || !(b.Tag is string mode)) return;
            if (!b.Checked && !HeavyOperatorsButtons.Any(x => x.Visible && x.Checked))
            {
                // The last figure shown stays
                _heavyUpdating = true;
                try { b.Checked = true; }
                finally { _heavyUpdating = false; }
                return;
            }
            HeavyOperators.ShowGroup(mode, b.Checked);
        }

        #endregion

        #region Reads panel

        // Reads' header: what a row stands for (three CustomHeaderButtons in a group, Tag the TableGrouping): an
        // operator (default), an index with its operators ("Index Seek ×2") or a table with its indexes and operators.
        // The choice is the window's, not kept with the layout

        private bool _tableIoUpdating;

        private IEnumerable<CustomHeaderButton> TableIoGroupingButtons =>
            ReadsPanel.CustomHeaderButtons.OfType<CustomHeaderButton>().Where(b => Enum.TryParse<TableGrouping>(b.Tag as string, out _));

        private static readonly Dictionary<TableGrouping, string> TableIoGroupingIcons = new Dictionary<TableGrouping, string>
        {
            [TableGrouping.Operator] = Icons.GroupByOperator,
            [TableGrouping.Index] = Icons.GroupByIndex,
            [TableGrouping.Table] = Icons.GroupByTable,
        };

        public void UpdateTableIo()
        {
            _tableIoUpdating = true;
            try
            {
                foreach (var b in TableIoGroupingButtons)
                {
                    var grouping = (TableGrouping)Enum.Parse(typeof(TableGrouping), (string)b.Tag);
                    b.Checked = grouping == TableIo.Grouping;
                    b.ImageOptions.SvgImage = Icons.Get(TableIoGroupingIcons[grouping]);
                    b.ImageOptions.SvgImageSize = new Size(16, 16);
                }
            }
            finally { _tableIoUpdating = false; }
        }

        private void OnTableIoChecked(object sender, DevExpress.XtraBars.Docking2010.ButtonEventArgs e)
        {
            if (_tableIoUpdating || !(e.Button is CustomHeaderButton b) || !Enum.TryParse<TableGrouping>(b.Tag as string, out var grouping)) return;
            if (b.Checked) TableIo.Grouping = grouping;
            UpdateTableIo(); // The pressed one stays pressed, the others let go
        }

        #endregion

        #region Search boxes

        // A grid's search box: its own find filter over all columns (the grid is the SearchControl's client, its find
        // panel stays hidden), with a clear button
        // A header holds buttons alone: a disabled, empty button of the box's width keeps the room, last of the panel's
        // (laid out from the right: the box is left of all), and the box lies over it. Placed when the panel that draws
        // the header paints (a group draws its active panel's), hidden while another tab's header or no header is shown
        // Not a child of the dock panel (it takes every control into its content) but of the control it is docked in,
        // just in front of the outermost panel, so what covers the panel (Overview, a panel sliding out) covers the box
        // too. AddBox puts any other control over a room of the designer's the same way

        private const int SearchWidth = 200;
        private readonly Dictionary<CustomHeaderButton, System.Windows.Forms.Control> _boxes = new Dictionary<CustomHeaderButton, System.Windows.Forms.Control>();
        private readonly Dictionary<System.Windows.Forms.Control, DockPanel> _boxHosts = new Dictionary<System.Windows.Forms.Control, DockPanel>(); // Where each box was placed last
        private readonly Dictionary<System.Windows.Forms.Control, DockPanel> _boxOwners = new Dictionary<System.Windows.Forms.Control, DockPanel>(); // Whose header holds it

        private void AddSearch(DockPanel panel, DevExpress.XtraGrid.GridControl grid)
        {
            var room = new CustomHeaderButton { Caption = "", UseCaption = false, Enabled = false, UseImage = true };
            panel.CustomHeaderButtons.Add(room);
            // The Statements' Connect left of the box: after its room
            foreach (var b in panel.CustomHeaderButtons.OfType<CustomHeaderButton>().Where(b => b.Tag as string == "Connect").ToList())
            {
                panel.CustomHeaderButtons.Remove(b);
                panel.CustomHeaderButtons.Add(b);
            }
            AddSearch(panel, room, grid);
        }

        // The search box over room, a room of the designer's (the execution stats list's: AddBox)
        public void AddSearch(DockPanel panel, CustomHeaderButton room, DevExpress.XtraGrid.GridControl grid, int gap = BoxGap)
        {
            var box = new SearchControl { Client = grid };
            box.Properties.NullValuePrompt = "Enter text to search...";
            box.Properties.ShowClearButton = true;
            box.Properties.ShowSearchButton = true;
            box.Properties.FindDelay = 300;
            AddBox(panel, room, box, SearchWidth, gap);
        }

        // box over room (an empty, disabled button of panel), width wide at 96 DPI, with a gap on its right (BoxGap, or gap)
        private const int BoxGap = 6;

        public void AddBox(DockPanel panel, CustomHeaderButton room, System.Windows.Forms.Control box, int width, int gap = BoxGap)
        {
            var scale = Dock.Form.DeviceDpi / 96.0;
            room.ImageOptions.Image = new Bitmap((int)Math.Round((width + gap) * scale), 1);
            box.Visible = false;
            box.Width = (int)Math.Round(width * scale);
            _boxes[room] = box;
            _boxOwners[box] = panel;
            panel.Disposed += (s, e) => box.Dispose(); // It may be in no window then (FreeBoxes)
        }

        // Panel closed, or behind another tab of its group or of one around it: its header is not drawn (a loaded layout or a
        // chosen tab may bring another one forward without the box's last host painting again)
        private static bool Behind(DockPanel panel)
        {
            if (panel.Visibility == DockVisibility.Hidden) return true;
            for (; panel.ParentPanel != null; panel = panel.ParentPanel)
                if (panel.ParentPanel.Tabbed && panel.ParentPanel.ActiveChild != panel) return true;
            return false;
        }

        // A panel leaves its place (docked, floated, slid back): its boxes leave with it until its header paints again
        // A floating window is disposed right after, with all that is still in it
        private void FreeBoxes(object sender, EventArgs e)
        {
            var panel = (DockPanel)sender;
            foreach (var kv in _boxOwners) if (kv.Value == panel || panel.Contains(kv.Value)) kv.Key.Parent = null;
        }

        private void PlaceBoxes(object sender, System.Windows.Forms.PaintEventArgs e)
        {
            var host = (DockPanel)sender;
            var buttons = host.CustomHeaderButtons.Owner?.ViewInfo?.Buttons;
            foreach (var kv in _boxes)
            {
                var box = kv.Value;
                // The panel's own header, or its group's. A group whose tab holds panels side by side has their buttons too, over
                // each one's own header: both placed the box in turn, painting without end. So did panels behind another tab: they are painted too
                var owner = _boxOwners[box];
                var behind = Behind(owner);
                var info = !behind && (host == owner || host.Tabbed && host == owner.ParentPanel) ? buttons?.FirstOrDefault(b => ReferenceEquals(b.Button, kv.Key)) : null;
                if (info == null)
                {
                    if (_boxHosts.TryGetValue(box, out var last) && last == host || behind) box.Visible = false;
                    continue;
                }
                System.Windows.Forms.Control outer = host;
                while (outer.Parent is DockPanel || outer.Parent is AutoHideControl) outer = outer.Parent; // The latter takes panels alone
                var container = outer.Parent;
                if (container == null) continue;
                _boxHosts[box] = host;
                if (box.Parent != container) box.Parent = container;
                // In front of the panel, only other boxes between: moved only when not (several boxes in a header would
                // trade places on every paint, each move painting again)
                var at = container.Controls.GetChildIndex(outer);
                var index = container.Controls.GetChildIndex(box);
                if (index > at || Enumerable.Range(index + 1, at - index - 1).Any(i => !_boxOwners.ContainsKey(container.Controls[i])))
                    container.Controls.SetChildIndex(box, index > at ? at : at - 1);
                var r = info.Bounds;
                var location = container.PointToClient(host.PointToScreen(new Point(r.Left, r.Top + (r.Height - box.Height) / 2)));
                var bounds = new Rectangle(location, new Size(Math.Min(box.Width, r.Width), box.Height));
                if (box.Bounds != bounds) box.Bounds = bounds;
                if (!box.Visible) box.Visible = true;
            }
        }

        #endregion
    }
}
