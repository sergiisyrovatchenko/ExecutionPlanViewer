using DevExpress.Utils;
using DevExpress.XtraBars.Docking;
using DevExpress.XtraBars.Docking2010;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace ExecutionPlan.Viewer
{
    // Execution stats panel: the active tab's list (ExecutionStatsView), shown in the stats tabs' layout alone (MainForm.ShowLayoutOf); a row selected reads its plan into the tab
    // Header, left to right: Connection, Refresh (F5), search box, Procedures or Statements, databases (all, or those checked), how many rows, the order, the grid's filter (PanelHeaders).
    // Panel and buttons are the designer's, this class drives them and the boxes over their rooms (PanelHeaders.AddBox)
    public sealed class ExecutionStatsPanel
    {
        // Given by the main window
        public DockPanel Panel;
        public ExecutionStatsGrid Grid;
        public PanelHeaders Headers;
        public Action<ExecutionStatsView> ChangeConnection;

        private readonly CheckedComboBoxEdit _databaseBox = new CheckedComboBoxEdit { TabStop = false, ToolTip = "The databases whose statistics are listed" };
        private readonly ComboBoxEdit _topBox = new ComboBoxEdit { TabStop = false, ToolTip = "How many rows the list shows" };
        private readonly ImageComboBoxEdit _orderBox = new ImageComboBoxEdit { TabStop = false, ToolTip = "What the list is ordered by, the latest or the heaviest first" };

        // The orders as the order box lists them: the figure's icon (the grid's headers') and the aggregate
        private static readonly (StatsOrder Order, string Icon, string Caption)[] Orders =
        {
            (StatsOrder.LastRun, Icons.LastRun, "LAST RUN"),
            (StatsOrder.Executions, Icons.Executions, "EXECS"),
            (StatsOrder.TotalElapsed, Icons.Duration, "TOTAL"), (StatsOrder.AvgElapsed, Icons.Duration, "AVG"),
            (StatsOrder.TotalCpu, Icons.Cpu, "TOTAL"), (StatsOrder.AvgCpu, Icons.Cpu, "AVG"),
            (StatsOrder.TotalReads, Icons.Reads, "TOTAL"), (StatsOrder.AvgReads, Icons.Reads, "AVG"),
            (StatsOrder.TotalWrites, Icons.Writes, "TOTAL"), (StatsOrder.AvgWrites, Icons.Writes, "AVG"),
        };

        private bool _showing; // The boxes being set to the tab's choices: their events are not the user's

        // The tab whose list is shown; null on any other tab
        public ExecutionStatsView View { get; private set; }

        // Hooks the header and the grid once the main window has created them; the grid's columns kept (settings)
        public void Attach(UserSettings settings)
        {
            GridLayout.Attach(Grid, "grid.executionStats", settings);
            Grid.ItemSelected += row => View?.ShowRow(row);
            Panel.CustomButtonClick += OnButtonClick;
            Panel.CustomButtonChecked += OnKindChecked;
            Panel.CustomButtonUnchecked += OnKindChecked;
            foreach (var box in new ComboBoxEdit[] { _topBox, _orderBox })
            {
                box.Properties.TextEditStyle = TextEditStyles.DisableTextEditor;
                box.Properties.AllowFocused = false;
            }
            _databaseBox.Properties.TextEditStyle = TextEditStyles.DisableTextEditor;
            _databaseBox.Properties.AllowFocused = false;
            _databaseBox.Properties.SelectAllItemCaption = "All databases";
            _databaseBox.Properties.DropDownRows = 20;
            _databaseBox.CustomDisplayText += (s, e) => { if (CheckedDatabases() == null) e.DisplayText = "All databases"; };
            _databaseBox.EditValueChanged += (s, e) => { if (!_showing && View != null) View.Chosen = CheckedDatabases(); };
            foreach (var b in KindButtons)
            {
                b.ImageOptions.SvgImage = Icons.Get(b.Tag as string == nameof(StatsKind.Statements) ? Icons.Statements : Icons.Procedures);
                b.ImageOptions.SvgImageSize = new Size(16, 16);
            }
            _topBox.Properties.Items.AddRange(ExecutionStatsView.Tops.Select(top => "TOP " + top.ToString(CultureInfo.InvariantCulture)).ToArray());
            _topBox.SelectedIndexChanged += (s, e) => { if (!_showing && View != null) { View.TopCount = ExecutionStatsView.Tops[_topBox.SelectedIndex]; View.KeepChoices(); } };
            var orderIcons = new SvgImageCollection { ImageSize = new Size(16, 16) };
            foreach (var o in Orders) orderIcons.Add(Icons.Get(o.Icon));
            _orderBox.Properties.SmallImages = orderIcons;
            _orderBox.Properties.Items.AddRange(Orders.Select((o, i) => new ImageComboBoxItem(o.Caption, o.Order, i)).ToArray());
            _orderBox.EditValueChanged += (s, e) => { if (!_showing && View != null && _orderBox.EditValue is StatsOrder order) { View.Order = order; View.KeepChoices(); } };
            Headers.AddSearch(Panel, Button("Search"), Grid.View.GridControl, 12);
            // The boxes 6 px apart: a room is 3 px wider a side than its image, and 2 px from the next
            Headers.AddBox(Panel, Button("Database"), _databaseBox, 160, -2);
            Headers.AddBox(Panel, Button("Top"), _topBox, 70, -2);
            Headers.AddBox(Panel, Button("Order"), _orderBox, 110);
            Headers.AddFilter(Panel, Grid.View);
        }

        // Shows the list of view (null: none), its choices in the header
        public void Bind(ExecutionStatsView view)
        {
            if (view == View) return;
            if (View != null) View.ListChanged -= OnListChanged;
            View = view;
            if (view == null) return;
            view.ListChanged += OnListChanged;
            ShowList();
        }

        // The tab gone to another window (or closed): its list leaves the panel
        public void Release(ExecutionStatsView view)
        {
            if (View == view) Bind(null);
        }

        private void OnListChanged(ExecutionStatsView view)
        {
            if (view == View) ShowList();
        }

        // The tab's rows, its row selected, its choices in the header
        private void ShowList()
        {
            var view = View;
            Grid.LoadStats(view.RowsKind, view.Rows ?? new ExecutionStats[0], view.SelectedRow);
            ShowButtons();
        }

        private CustomHeaderButton Button(string tag) => Panel.CustomHeaderButtons.OfType<CustomHeaderButton>().First(b => Equals(b.Tag, tag));

        private IEnumerable<CustomHeaderButton> KindButtons =>
            Panel.CustomHeaderButtons.OfType<CustomHeaderButton>().Where(b => Enum.TryParse<StatsKind>(b.Tag as string, out _));

        // The databases checked; null for none or all of them (every database)
        private IReadOnlyList<string> CheckedDatabases()
        {
            var items = _databaseBox.Properties.Items;
            var names = items.Cast<CheckedListBoxItem>().Where(i => i.CheckState == CheckState.Checked).Select(i => (string)i.Value).ToList();
            return names.Count == 0 || names.Count == items.Count ? null : names;
        }

        // Tab's choices on the header: databases (with a chosen one not among those read), the kind's button, top and
        // order. Again after a layout is loaded: it brings the buttons as they were saved
        public void ShowButtons()
        {
            var view = View;
            if (view == null) return;
            _showing = true;
            try
            {
                var items = _databaseBox.Properties.Items;
                items.BeginUpdate();
                try
                {
                    items.Clear();
                    foreach (var db in view.Databases.Concat(view.Chosen?.Except(view.Databases) ?? Enumerable.Empty<string>()))
                        items.Add(db, view.Chosen?.Contains(db) == true);
                }
                finally { items.EndUpdate(); }
                _databaseBox.RefreshEditValue();
                foreach (var b in KindButtons) b.Checked = b.Tag as string == view.Kind.ToString();
                _topBox.SelectedIndex = Array.IndexOf(ExecutionStatsView.Tops, view.TopCount);
                _orderBox.EditValue = view.Order;
            }
            finally { _showing = false; }
        }

        private void OnKindChecked(object sender, ButtonEventArgs e)
        {
            if (_showing || View == null || !(e.Button is CustomHeaderButton b) || !Enum.TryParse<StatsKind>(b.Tag as string, out var kind)) return;
            if (b.Checked && kind != View.Kind)
            {
                View.Kind = kind;
                View.KeepChoices();
            }
            ShowButtons(); // The pressed one stays pressed
        }

        private void OnButtonClick(object sender, ButtonEventArgs e)
        {
            if (View == null) return;
            switch ((e.Button as CustomHeaderButton)?.Tag as string)
            {
                case "Connection": ChangeConnection(View); break;
                case "Refresh": View.RefreshStats(); break;
            }
        }
    }
}
