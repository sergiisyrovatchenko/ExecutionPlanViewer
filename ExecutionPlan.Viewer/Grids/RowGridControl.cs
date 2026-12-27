using DevExpress.XtraGrid.Columns;
using DevExpress.XtraGrid.Views.Grid;
using ExecutionPlan.Core;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows.Forms;

namespace ExecutionPlan.Viewer
{
    // Grid of one statement's rows (Operators, Reads, Grants, Warnings, Indexes, Stats, Waits, Parameters): the detail panels fill and clear them alike (PlanPanels)
    public interface IStatementGrid
    {
        // Shows the rows of the statement; null clears the grid
        void LoadStatement(PlanStatement st);
    }

    // Base of the flat grids: a UserControl whose GridControl, GridView and columns are the designer's (captions,
    // widths, order, formats, default sort), the rows a RowGridEngine<T> serves. A grid declares the values of its rows
    // (a static Fields list) and a column shows the one its FieldName names (DesignerTests check). The typed part (ItemSelected, CurrentItem) is on each grid
    // Neither generic nor abstract: a class the designer opens must have a base it can create
    public class RowGridControl : UserControl
    {
        #region Rows and columns

        private IRowGrid _rows;

        // Hands the grid its rows (in the constructor, after InitializeComponent)
        protected void Attach(IRowGrid rows) => _rows = rows;

        // Columns of sizes in KB and times in ms, written as everywhere else ("136.45 MB": Figures.Size; "05:17.630": Figures.Duration); the cells stay numbers, to sort by
        protected void ShowSizes(params GridColumn[] columns) => ShowAs(columns, v => v is long kb ? Figures.Size(kb) : null);
        protected void ShowDurations(params GridColumn[] columns) => ShowAs(columns, v => v is IConvertible n && !(v is string) ? Figures.Duration(Convert.ToDouble(n, System.Globalization.CultureInfo.InvariantCulture)) : null);

        // Columns of the optimizer's costs, written as everywhere else ("550,511", "4.6251": Figures.Cost)
        protected void ShowCosts(params GridColumn[] columns) => ShowAs(columns, v => v is double cost ? Figures.Cost(cost) : null);

        // The status bar's icon (Icons) in a column's header: the columns of the figures it shows
        protected static void HeaderIcon(GridColumn column, string icon)
        {
            column.ImageOptions.SvgImage = Icons.Get(icon);
            column.ImageOptions.SvgImageSize = new System.Drawing.Size(16, 16);
        }

        private void ShowAs(GridColumn[] columns, Func<object, string> text)
        {
            var shown = new HashSet<GridColumn>(columns);
            View.CustomColumnDisplayText += (s, e) =>
            {
                if (e.Value == null || !shown.Contains(e.Column)) return;
                var t = text(e.Value);
                if (t != null) e.DisplayText = t;
            };
        }

        // The grid leaves the shared tooltip controller (GridTooltips), which would keep it otherwise
        protected override void Dispose(bool disposing)
        {
            if (disposing) _rows?.Detach();
            base.Dispose(disposing);
        }

        // The view the rows are shown in (its columns are the designer's)
        [Browsable(false)]
        public GridView View => _rows?.View;

        // No row current, without raising ItemSelected
        public void SelectNone() => _rows?.SelectNone();

        #endregion

        #region What the tests (and a host) read

        // The rows shown
        [Browsable(false)]
        public int RowCount => _rows?.RowCount ?? 0;

        [Browsable(false)]
        public int ColumnCount => _rows?.ColumnCount ?? 0;

        // The value of a cell: the row in display order, the column by its name, its field or its caption
        public object CellValue(int row, string column) => _rows?.CellValue(row, column);

        // The text a cell shows (its value through the column's format)
        public string CellText(int row, int column) => _rows?.CellText(row, column);

        #endregion
    }
}
