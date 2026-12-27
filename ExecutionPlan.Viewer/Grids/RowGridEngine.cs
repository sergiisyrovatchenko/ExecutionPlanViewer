using DevExpress.Data;
using DevExpress.Utils;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Columns;
using DevExpress.XtraGrid.Views.Base;
using DevExpress.XtraGrid.Views.Grid;
using ExecutionPlan.Core;
using ExecutionPlan.Core.Diagram;
using ExecutionPlan.Render;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace ExecutionPlan.Viewer
{
    // Row of a plan grid: the item, its cells (precomputed, in the order of the grid's fields), the ones filled in a share's colour and the one of its warnings with their texts
    public class GridRow<T> where T : class
    {
        public T Item;
        public object[] Cells;
        // The cell that tells the row's warnings (-1: none) and their texts, one per line: its tooltip
        public int WarningCell = -1;
        public string WarningTip;
        // Cells filled in the bar colour of a share kind (DiagramColors.ShareBars), by cell index; null for none
        public Dictionary<int, ShareKind> Fills;

        // The row with these cells filled in the bar colour of kind
        public GridRow<T> Fill(ShareKind kind, params int[] cells)
        {
            if (Fills == null) Fills = new Dictionary<int, ShareKind>();
            foreach (var cell in cells) Fills[cell] = kind;
            return this;
        }

        // The row with its warnings told in cell as the diagram's badge does (DiagramIcons.WarningBadge): soft red for
        // a critical one (a spill, a join without a predicate), light blue for an info, else pastel yellow, the texts in the
        // tooltip. fill false: only the texts (a cell that counts them already says so). Unchanged without warnings
        public GridRow<T> Warned(IEnumerable<PlanWarning> warnings, int cell, bool fill = true)
        {
            var list = warnings.ToList();
            var badge = DiagramIcons.WarningBadge(list);
            if (badge == null) return this;
            WarningCell = cell;
            WarningTip = string.Join(Environment.NewLine, list.Select(DiagramData.WarningText).Where(t => t != null).Distinct());
            if (!fill) return this;
            return Fill(badge == DiagramIcons.Overlay.CriticalWarning ? ShareKind.Duration : badge == DiagramIcons.Overlay.Info ? ShareKind.Cpu : ShareKind.Statistics, cell);
        }
    }

    // What a column's bar (RowGridEngine<T>.ShowBars) is measured against
    public enum BarScale
    {
        OfSum, // The value's share of the column's sum (a statement's of its plan)
        OfLargest, // The value against the column's largest (a plan against the others)
        Percent, // The value is a percentage itself (a sampling rate)
    }

    public static class GridCell
    {
        // The cell of a value the plan may not have: the value, or null (an empty cell, sorted last)
        public static object Of<TValue>(TValue? value) where TValue : struct => value.HasValue ? (object)value.Value : null;
    }

    // A value a row of a plan grid carries: its name (the FieldName of the column that shows it) and its type
    public sealed class GridField
    {
        public GridField(string name, Type type) { Name = name; Type = type; }
        public string Name { get; }
        public Type Type { get; }

        // The cell index of the field name of a grid's fields
        public static int IndexOf(IReadOnlyList<GridField> fields, string name)
        {
            for (var i = 0; i < fields.Count; i++) if (fields[i].Name == name) return i;
            throw new ArgumentException("no field " + name, nameof(name));
        }
    }

    // What a plan grid's control asks of its rows whatever their item type (RowGridControl)
    public interface IRowGrid
    {
        GridView View { get; }
        int RowCount { get; }
        int ColumnCount { get; }
        object CellValue(int row, string column);
        string CellText(int row, int column);
        void SelectNone();
        void Detach();
    }

    // What every flat plan grid does with its designer's GridView: precomputed cells served to unbound columns as the
    // view paints, so thousands of rows load in one assignment; stable sort by header clicks (nulls last both ways, all
    // but text biggest first); the current item through ItemSelected and ItemActivated (double-click)
    // The grid names a row's values (BindColumns), a column shows the one its FieldName names
    public sealed class RowGridEngine<T> : IRowGrid where T : class
    {
        #region Setup

        private readonly GridControl _grid;
        private readonly GridView _view;
        private readonly Func<T, GridRow<T>> _makeRow;
        private readonly Func<T, int, object, string> _toolTipFor;
        private readonly Func<int, bool> _markupTip;
        private List<GridRow<T>> _rows = new List<GridRow<T>>(); // Every row, in item order (the data source)
        private bool _suppressSelection;
        // The current row is the view's own, not chosen (DevExpress keeps one on a list of rows): a click on it chooses it
        private bool _unchosen;
        private bool _sorting;
        private GridColumn _lastSorted;
        private bool _detached;

        // The current row changed to this item by user action
        public event Action<T> ItemSelected;
        // A row was double-clicked
        public event Action<T> ItemActivated;

        // Takes over view of grid: sets what the rows need (read-only, no columns of its own, custom sort, shared
        // tooltips), look and widths stay the view's. toolTipFor: tooltip of a cell (item, cell index, value); without it a
        // long text shows in full (LongText). markupTip: cells whose tooltip is DevExpress markup, the rest is plain text
        public RowGridEngine(GridControl grid, GridView view, Func<T, GridRow<T>> makeRow, Func<T, int, object, string> toolTipFor = null, Func<int, bool> markupTip = null)
        {
            _grid = grid;
            _view = view;
            _makeRow = makeRow;
            _toolTipFor = toolTipFor ?? ((item, i, value) => LongText(value));
            _markupTip = markupTip;

            _view.OptionsBehavior.Editable = false;
            _view.OptionsBehavior.ReadOnly = true;
            _view.OptionsBehavior.AutoPopulateColumns = false;
            _view.OptionsHint.ShowCellHints = false; // ToolTipFor decides (a long text in full, the grid's breakdowns)

            _view.CustomUnboundColumnData += (s, e) =>
            {
                if (e.IsGetData && e.Row is GridRow<T> r && e.Column.Tag is int i && i < r.Cells.Length) e.Value = r.Cells[i];
            };
            _view.CustomColumnSort += OnCustomColumnSort;
            _view.EndSorting += OnEndSorting;
            _view.CustomDrawCell += (s, e) =>
            {
                // A filter leaving one row: nothing to compare with either (a bar against a share of its own column)
                if (e.Column.Tag is int bar && _bars.TryGetValue(bar, out var kind) && (kind.Value == BarScale.Percent || _view.DataRowCount > 1)
                    && _view.GetRow(e.RowHandle) is GridRow<T> row && bar < row.Cells.Length && BarPercent(bar, kind.Value, row.Cells[bar]) is double percent)
                {
                    // Cell's bounds lie a pixel inside its grid lines: the bar keeps the Properties panel's 1 px
                    ShareBar.Draw(e.Graphics, Rectangle.Inflate(e.Bounds, 1, 1), e.Appearance.BackColor, percent, kind.Key, _lighterBars.Contains(bar));
                    e.Appearance.BackColor = Color.Transparent; // The cell's own drawing writes the text over the bar
                    e.DefaultDraw();
                    e.Handled = true;
                }
            };
            _view.RowCellStyle += (s, e) =>
            {
                if (e.Column.Tag is int i && _view.GetRow(e.RowHandle) is GridRow<T> r && r.Fills != null
                    && r.Fills.TryGetValue(i, out var kind) && DiagramColors.ShareBars.TryGetValue(kind, out var colour))
                    e.Appearance.BackColor = colour;
            };
            _view.FocusedRowChanged += (s, e) =>
            {
                if (_suppressSelection) return;
                _unchosen = false;
                var item = CurrentItem;
                if (item != null) ItemSelected?.Invoke(item);
            };
            _view.RowClick += (s, e) =>
            {
                if (!_unchosen || e.RowHandle != _view.FocusedRowHandle) return;
                _unchosen = false;
                if (CurrentItem is T item) ItemSelected?.Invoke(item);
            };
            _view.DoubleClick += (s, e) =>
            {
                var hit = _view.CalcHitInfo(_grid.PointToClient(Control.MousePosition));
                if (hit.InRow && hit.RowHandle >= 0) RaiseActivated(hit.RowHandle);
            };

            GridTooltips.Shared.GetActiveObjectInfo += OnGetActiveObjectInfo;
            _grid.ToolTipController = GridTooltips.Shared;
        }

        // The view the rows are shown in
        public GridView View => _view;

        #endregion

        #region Bars

        // Cells with a bar under the value (ShareBar) by index: the kind and what it is measured against; the sum or
        // largest value of the columns measured against them
        private readonly Dictionary<int, KeyValuePair<ShareKind, BarScale>> _bars = new Dictionary<int, KeyValuePair<ShareKind, BarScale>>();
        private readonly Dictionary<int, double> _barWhole = new Dictionary<int, double>();
        private readonly Dictionary<int, int> _barOf = new Dictionary<int, int>(); // Measured against another column's values
        private readonly HashSet<int> _lighterBars = new HashSet<int>(); // Drawn in the kind's colour lightened (ShareBar)

        // Draws a bar under the column's values in the colour of the kind, as long as scale makes it. Against a sum or largest value only among several rows: one has nothing to compare with
        // of: against that column's instead (a subtree's cost against the operators' own); lighter: a lighter shade, beside the column of a figure's own. After BindColumns
        public void ShowBars(GridColumn column, ShareKind kind, BarScale scale, GridColumn of = null, bool lighter = false)
        {
            if (!(column.Tag is int i)) return;
            _bars[i] = new KeyValuePair<ShareKind, BarScale>(kind, scale);
            if (of?.Tag is int whole) _barOf[i] = whole;
            if (lighter) _lighterBars.Add(i);
        }

        // The length of a cell's bar in percent, null for none
        private double? BarPercent(int cell, BarScale scale, object value)
        {
            switch (scale)
            {
                case BarScale.Percent: return Number(value);
                default: return _barWhole.TryGetValue(cell, out var whole) && whole > 0 && Number(value) is double v ? v / whole * 100 : (double?)null;
            }
        }

        private static double? Number(object cell) =>
            cell is IConvertible n && !(cell is string) ? Convert.ToDouble(n, System.Globalization.CultureInfo.InvariantCulture) : (double?)null;

        #endregion

        #region Columns and rows set

        // Starts serving rows: call once the columns are there (made by code or by InitializeComponent)
        public void Start()
        {
            // Its own binding context: a grid not on a form yet (built ahead, or in a test) still loads its rows
            _grid.BindingContext = new BindingContext();
            _grid.DataSource = _rows;
            _grid.ForceInitialize();
            // A sort set in the designer is the default one: the first click on its column turns it, as on any other
            _lastSorted = _view.SortInfo.Count == 1 ? _view.SortInfo[0].Column : null;
        }

        // Every column shows the field its FieldName names: type and cell are the field's, the sort the grid's. One naming no field stays empty (DesignerTests tell)
        public void BindColumns(IReadOnlyList<GridField> fields)
        {
            foreach (GridColumn col in _view.Columns)
            {
                var index = -1;
                for (var i = 0; i < fields.Count; i++)
                    if (fields[i].Name == col.FieldName) { index = i; break; }
                if (index < 0) { col.Tag = null; continue; }
                col.Tag = index;
                col.UnboundDataType = fields[index].Type;
                // Text and yes/no columns filter by a list of values, a number by Excel's filter (a range, conditions),
                // and so a long text the designer gives it (contains, begins with)
                if (col.OptionsFilter.FilterPopupMode == FilterPopupMode.Default && (col.UnboundDataType == typeof(string) || col.UnboundDataType == typeof(bool)))
                    col.OptionsFilter.FilterPopupMode = FilterPopupMode.CheckedList;
                PrepareColumn(col);
            }
        }

        // What every column of the grid needs: read-only, sorted by the grid's rules (nulls last, ties in item order)
        public static void PrepareColumn(GridColumn col)
        {
            col.SortMode = ColumnSortMode.Custom;
            col.OptionsColumn.AllowEdit = false;
        }

        // Leaves the shared tooltip controller (GridTooltips), which would keep the grid otherwise. Call when the grid
        // is disposed, before its base class lets go
        public void Detach()
        {
            if (_detached) return;
            _detached = true;
            GridTooltips.Shared.GetActiveObjectInfo -= OnGetActiveObjectInfo;
            _grid.ToolTipController = null;
            _contentTip?.Dispose();
        }

        // Replaces the rows; selection is cleared
        public void SetItems(IEnumerable<T> items) => SetPreparedRows(PrepareRows(items));

        // Builds the rows without touching the grid (safe on a worker); hand the result to SetPreparedRows on the UI thread
        public object PrepareRows(IEnumerable<T> items) => (items ?? Enumerable.Empty<T>()).Select(_makeRow).ToList();

        // Shows rows built by PrepareRows; selection is cleared
        public void SetPreparedRows(object prepared)
        {
            _rows = prepared as List<GridRow<T>> ?? new List<GridRow<T>>();
            _contentItem = null; // The item of the last tooltip's cell: not kept, nor its plan, past its rows
            _content = null;
            _barWhole.Clear();
            if (_rows.Count > 1)
                foreach (var bar in _bars.Where(b => b.Value.Value == BarScale.OfSum || b.Value.Value == BarScale.OfLargest))
                {
                    var cell = _barOf.TryGetValue(bar.Key, out var of) ? of : bar.Key;
                    var values = _rows.Select(r => cell < r.Cells.Length ? Number(r.Cells[cell]) ?? 0 : 0).ToList();
                    _barWhole[bar.Key] = bar.Value.Value == BarScale.OfSum ? values.Sum() : values.Max();
                }
            Reset();
            // The view keeps the hit info of the last mouse move with the row's item (GridHandler.mouseMoveInfo). A
            // grid out of sight sees no further move, "mouse left" included, and would keep a closed tab's plan alive;
            // there is no public reset, so the field gets an empty hit
            ForgetMouseRow();
        }

        #endregion

        #region The row under the mouse

        private static readonly System.Reflection.FieldInfo HandlerField =
            typeof(BaseView).GetField("handler", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        private static readonly System.Reflection.FieldInfo MouseMoveInfoField =
            typeof(DevExpress.XtraGrid.Views.Grid.Handler.GridHandler).GetField("mouseMoveInfo", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

        // Replaces the hit info of the view's last mouse move with an empty one, so its row and item are not kept (DevExpress
        // 25.2: BaseView.handler -> GridHandler.mouseMoveInfo). Not found in another version, things stay as they are
        private void ForgetMouseRow()
        {
            try
            {
                if (HandlerField?.GetValue(_view) is DevExpress.XtraGrid.Views.Grid.Handler.GridHandler handler && MouseMoveInfoField != null)
                    MouseMoveInfoField.SetValue(handler, new DevExpress.XtraGrid.Views.Grid.ViewInfo.GridHitInfo());
            }
            catch (Exception) { /* a convenience against a retained row, never a failure */ }
        }

        #endregion

        #region Selection

        public T CurrentItem => (_view.GetFocusedRow() as GridRow<T>)?.Item;

        // Makes the first matching item current without raising ItemSelected: of several, the topmost shown. For a row
        // a filter hides, the filters go, the columns' and the search's (PanelHeaders). False when absent
        public bool SelectItem(Func<T, bool> match)
        {
            var index = _rows.FindIndex(r => match(r.Item));
            if (index < 0) return false;
            var top = int.MaxValue;
            for (var i = index; i < _rows.Count; i++)
            {
                if (!match(_rows[i].Item)) continue;
                var shown = _view.GetVisibleIndex(_view.GetRowHandle(i));
                if (shown >= 0 && shown < top) { top = shown; index = i; }
            }
            if (_view.GetRowHandle(index) == GridControl.InvalidRowHandle && (!_view.ActiveFilter.IsEmpty || !string.IsNullOrEmpty(_view.FindFilterText)))
            {
                _suppressSelection = true;
                try
                {
                    _view.ActiveFilter.Clear();
                    _view.FindFilterText = ""; // The search box's text goes too
                }
                finally { _suppressSelection = false; }
            }
            Focus(_view.GetRowHandle(index));
            return true;
        }

        // Makes the first row shown (the filter's first) current without raising ItemSelected; none when the filter hides every row
        public void SelectFirst()
        {
            if (_view.RowCount > 0) Focus(_view.GetVisibleRowHandle(0));
        }

        // No row current, without raising ItemSelected; the one the view keeps anyway is chosen by a click
        public void SelectNone()
        {
            _suppressSelection = true;
            try { _view.FocusedRowHandle = GridControl.InvalidRowHandle; }
            finally { _suppressSelection = false; }
            _unchosen = true;
        }

        #endregion

        #region What the tests (and a host) read

        // The rows shown
        public int RowCount => _view.DataRowCount;

        public int ColumnCount => _view.Columns.Count;

        // The value of a cell: the row in display order, the column by its name, its field or its caption
        public object CellValue(int row, string column) => _view.GetRowCellValue(_view.GetVisibleRowHandle(row),
            _view.Columns.ColumnByName(column) ?? _view.Columns.ColumnByFieldName(column) ?? _view.Columns.FirstOrDefault(c => c.Caption == column));

        // The text a cell shows (its value through the column's format)
        public string CellText(int row, int column) => _view.GetRowCellDisplayText(_view.GetVisibleRowHandle(row), _view.Columns[column]);

        #endregion

        #region Rows and sorting

        // Hands the rows to the view, no row current (silently; the one the view keeps anyway is chosen by a click)
        private void Reset()
        {
            _suppressSelection = true;
            try
            {
                _grid.DataSource = _rows;
                _grid.RefreshDataSource();
                _view.FocusedRowHandle = GridControl.InvalidRowHandle;
            }
            finally { _suppressSelection = false; }
            _unchosen = true;
        }

        private void Focus(int rowHandle)
        {
            _suppressSelection = true;
            try
            {
                _view.FocusedRowHandle = rowHandle;
                _view.MakeRowVisible(rowHandle);
            }
            finally { _suppressSelection = false; }
            _unchosen = false;
        }

        // Sorted by column alone, silently: the current row moves, which is no choice of the user's (the last tab's operator was
        // handed to the tab just shown)
        public void SortDescending(GridColumn column)
        {
            _suppressSelection = true;
            try { _view.SortInfo.ClearAndAddRange(new[] { new GridColumnSortInfo(column, ColumnSortOrder.Descending) }); }
            finally { _suppressSelection = false; }
        }

        // Nulls last in both directions, else through IComparable. A tie is left to the next sorted column (Object,
        // then Statistics); the item order breaks the last one
        private void OnCustomColumnSort(object sender, CustomColumnSortEventArgs e)
        {
            var descending = e.SortOrder == ColumnSortOrder.Descending;
            object a = e.Value1, b = e.Value2;
            int result;
            if (a == null && b == null) result = 0;
            else if (a == null) result = descending ? -1 : 1; // The view reverses the result for a descending sort
            else if (b == null) result = descending ? 1 : -1;
            else if (a is IComparable ca && a.GetType() == b.GetType()) result = ca.CompareTo(b);
            else result = string.Compare(a.ToString(), b.ToString(), StringComparison.OrdinalIgnoreCase);
            if (result == 0 && ReferenceEquals(e.Column, _view.SortInfo[_view.SortInfo.Count - 1].Column)) result = e.ListSourceRowIndex1.CompareTo(e.ListSourceRowIndex2) * (descending ? -1 : 1);
            e.Result = result;
            e.Handled = true;
        }

        // A column sorted for the first time by a click: text A-Z, anything else is more useful biggest-first
        private void OnEndSorting(object sender, EventArgs e)
        {
            if (_sorting) return;
            var sorted = _view.SortInfo.Count == 1 ? _view.SortInfo[0].Column : null;
            if (sorted != null && !ReferenceEquals(sorted, _lastSorted) && sorted.SortOrder == ColumnSortOrder.Ascending && sorted.UnboundDataType != typeof(string))
            {
                _sorting = true;
                try { sorted.SortOrder = ColumnSortOrder.Descending; }
                finally { _sorting = false; }
            }
            _lastSorted = sorted;
            if (_view.FocusedRowHandle >= 0) _view.MakeRowVisible(_view.FocusedRowHandle);
        }

        // The row double-clicked (or activated otherwise): ItemActivated
        public void RaiseActivated(int rowHandle)
        {
            if (_view.GetRow(rowHandle) is GridRow<T> r) ItemActivated?.Invoke(r.Item);
        }

        private void OnGetActiveObjectInfo(object sender, ToolTipControllerGetActiveObjectInfoEventArgs e)
        {
            if (!ReferenceEquals(e.SelectedControl, _grid)) return;
            var hit = _view.CalcHitInfo(e.ControlMousePosition);
            if (!hit.InRowCell || !(hit.Column?.Tag is int i) || !(_view.GetRow(hit.RowHandle) is GridRow<T> r) || i >= r.Cells.Length) return;
            if (i != r.WarningCell && ContentFor(r.Item, i) != null) return; // The plan's tooltip window instead (ShowContentTips)
            var tip = i == r.WarningCell ? r.WarningTip : _toolTipFor(r.Item, i, r.Cells[i]);
            if (tip == null) return;
            e.Info = _markupTip?.Invoke(i) == true ? GridTooltips.Markup(hit.RowHandle + ":" + i, tip, _grid) : new ToolTipControlInfo(hit.RowHandle + ":" + i, tip);
        }

        // The tooltip most grids give a cell: a long text in full
        public static string LongText(object value) => value is string s && s.Length > 40 ? s : null;

        #endregion

        #region The plan's tooltip over a cell

        private Func<T, int, DiagramTooltip> _contentFor;
        private DiagramTooltipWindow _contentTip;
        private string _contentCell; // The cell (row handle : cell index) the window is shown for

        // Cells whose tooltip is the plan's own window (DiagramTooltipWindow: tables, shares, bars): contentFor gives it (item,
        // cell index), null for the usual one. Beside the cell, as a node's beside its node; gone once the pointer is off both
        public void ShowContentTips(Func<T, int, DiagramTooltip> contentFor)
        {
            _contentFor = contentFor;
            _grid.MouseMove += OnContentTipMove;
            _grid.MouseLeave += (s, e) => { if (_contentTip == null || !_contentTip.Bounds.Contains(Control.MousePosition)) HideContentTip(); };
        }

        private void OnContentTipMove(object sender, MouseEventArgs e)
        {
            var hit = _view.CalcHitInfo(e.Location);
            if (!hit.InRowCell || !(hit.Column?.Tag is int i) || !(_view.GetRow(hit.RowHandle) is GridRow<T> r) || i >= r.Cells.Length || i == r.WarningCell) { HideContentTip(); return; }
            var cell = hit.RowHandle + ":" + i;
            if (cell == _contentCell && _contentTip != null && _contentTip.Visible) return;
            var content = ContentFor(r.Item, i);
            var bounds = (_view.GetViewInfo() as DevExpress.XtraGrid.Views.Grid.ViewInfo.GridViewInfo)?.GetGridCellInfo(hit.RowHandle, hit.Column)?.Bounds;
            if (content == null || bounds == null) { HideContentTip(); return; }
            if (_contentTip == null || _contentTip.IsDisposed) // (again once disposed: it goes with its owner, a floating panel's form closed or docked back)
            {
                _contentTip = new DiagramTooltipWindow();
                _contentTip.ClickedInside += HideContentTip;
                _contentTip.MouseLeft += () => { if (!_grid.ClientRectangle.Contains(_grid.PointToClient(Control.MousePosition))) HideContentTip(); };
            }
            _contentCell = cell;
            _contentTip.ShowContent(content, _grid.RectangleToScreen(bounds.Value), Control.MousePosition, _grid.FindForm());
        }

        // Content of the last cell, kept: the tooltip controller asks on every move of the pointer, and figures by operator walk all the operators
        private T _contentItem;
        private int _contentField = -1;
        private DiagramTooltip _content;

        private DiagramTooltip ContentFor(T item, int field)
        {
            if (_contentFor == null) return null;
            if (!ReferenceEquals(item, _contentItem) || field != _contentField)
            {
                _content = _contentFor(item, field);
                _contentItem = item;
                _contentField = field;
            }
            return _content;
        }

        private void HideContentTip()
        {
            _contentCell = null;
            if (_contentTip != null && _contentTip.Visible) _contentTip.Hide();
        }

        #endregion
    }

    // One tooltip controller for every grid. A DevExpress ToolTipController subscribes to Deactivate of its control's
    // window and does not unsubscribe when disposed: one per grid left a handler on the main window for every grid of
    // every closed tab, and with GetActiveObjectInfo the whole tab (PlanView, plan, diagrams)
    // A shared one hooks the window once; each grid adds its handler, answers only for itself (e.SelectedControl) and removes it when disposed
    // A tooltip stays while the pointer rests on its cell, to read a whole statement at leisure; the default took it away after 5 s
    internal static class GridTooltips
    {
        public static readonly ToolTipController Shared = new ToolTipController { AutoPopDelay = int.MaxValue };

        // Tooltip of a markup text (T-SQL coloured, SyntaxHighlighter.ToTooltipMarkup): a super tip, as wide as the
        // code up to most of the screen; a plain one with markup wraps at about 340 pixels
        public static ToolTipControlInfo Markup(object id, string markup, Control control)
        {
            var super = new SuperToolTip { AllowHtmlText = DefaultBoolean.True, MaxWidth = Screen.FromControl(control).WorkingArea.Width * 4 / 5 };
            super.Items.Add(markup);
            return new ToolTipControlInfo(id, markup) { SuperTip = super, ToolTipType = ToolTipType.SuperTip };
        }
    }
}
