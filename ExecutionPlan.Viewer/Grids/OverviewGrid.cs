using DevExpress.Utils;
using DevExpress.Utils.Menu;
using DevExpress.XtraEditors.Repository;
using DevExpress.XtraGrid.Views.Grid;
using ExecutionPlan.Core;
using ExecutionPlan.Core.Diagram;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows.Forms;

namespace ExecutionPlan.Viewer
{
    // Overview's grid: a row per tab with the totals of PlanDocument.Totals. A double-click or Enter shows the tab, the
    // cross or Delete closes it; a right click keeps the selection and opens the row's menu: Compare with the selected
    // row's plan, then the tab menu's items
    // The Plan cell has the kind's icon, its tooltip the file. Columns are the designer's, a row's values are Fields. Sorts
    // and filters as the plan's grids; with no panel around it, the filter shows under the rows, DevExpress's own way
    public partial class OverviewGrid : RowGridControl
    {
        #region Columns and setup

        // The values of a row, in the order of the cells of MakeRow; a column shows the one its FieldName names
        public static readonly IReadOnlyList<GridField> Fields = new[]
        {
            new GridField("Plan", typeof(string)),
            new GridField("Statements", typeof(int)),
            new GridField("Operators", typeof(int)),
            new GridField("TotalCost", typeof(double)),
            new GridField("Warnings", typeof(int)),
            new GridField("MissingIndexes", typeof(int)),
            new GridField("DurationMs", typeof(long)),
            new GridField("CpuMs", typeof(long)),
            new GridField("WaitMs", typeof(long)),
            new GridField("TopWait", typeof(string)),
            new GridField("CompileMs", typeof(double)),
            new GridField("UdfMs", typeof(long)),
            new GridField("LogicalReads", typeof(long)),
            new GridField("PlanKb", typeof(long)),
            new GridField("GrantedKb", typeof(long)),
            new GridField("Version", typeof(string)),
        };

        private static readonly int PlanField = GridField.IndexOf(Fields, "Plan"), WarningsField = GridField.IndexOf(Fields, "Warnings");

        private readonly RowGridEngine<OverviewEntry> _rows;

        public event Action<OverviewEntry> ShowRequested;
        public event Action<OverviewEntry> CloseRequested;
        // A row's menu built: the host adds the tab's items (the same menu as the tab's) under Compare with
        public event Action<OverviewEntry, DXPopupMenu> RowMenuShowing;
        // The selected row's plan (A) against the right-clicked one's (B)
        public event Action<OverviewEntry, OverviewEntry> CompareRequested;

        public OverviewGrid()
        {
            InitializeComponent();
            // A small cross: at the icons' 16 px the button made the rows taller than other grids'; flat, on the row's own background
            _closeEdit.Buttons[0].ImageOptions.SvgImage = Icons.Get(Icons.Close);
            _closeEdit.Buttons[0].ImageOptions.SvgImageSize = new System.Drawing.Size(10, 10);
            _closeEdit.Buttons[0].Appearance.BackColor = System.Drawing.Color.Transparent;
            _actualEdit.ContextImageOptions.SvgImage = Icons.Get(Icons.Actual);
            _estimatedEdit.ContextImageOptions.SvgImage = Icons.Get(Icons.Estimated);
            _rows = new RowGridEngine<OverviewEntry>(_grid, _view, MakeRow, ToolTipFor);
            _rows.ShowContentTips((e, field) => e.Plan == null ? null : DiagramData.FigureTip(Fields[field].Name, e.Plan));
            _rows.BindColumns(Fields);
            _rows.Start();
            Attach(_rows);
            ShowSizes(colPlanKb, colGrantedKb);
            ShowDurations(colCompileMs, colDurationMs, colCpuMs, colWaitMs, colUdfMs);
            ShowCosts(colTotalCost);
            // The status bar's icons over the columns of its figures
            HeaderIcon(colStatements, Icons.Statements);
            HeaderIcon(colOperators, Icons.Operators);
            HeaderIcon(colTotalCost, Icons.Cost);
            HeaderIcon(colWarnings, Icons.Warnings);
            HeaderIcon(colMissingIndexes, Icons.MissingIndexes);
            HeaderIcon(colDurationMs, Icons.Duration);
            HeaderIcon(colCpuMs, Icons.Cpu);
            HeaderIcon(colWaitMs, Icons.Waits);
            HeaderIcon(colCompileMs, Icons.Compile);
            HeaderIcon(colUdfMs, Icons.Udf);
            HeaderIcon(colLogicalReads, Icons.Reads);
            HeaderIcon(colPlanKb, Icons.PlanSize);
            HeaderIcon(colGrantedKb, Icons.Granted);
            HeaderIcon(colVersion, Icons.Server);
            // The figures as bars against the largest plan, in the Statements grid's colours (none for a single plan)
            _rows.ShowBars(colTotalCost, ShareKind.Cost, BarScale.OfLargest);
            _rows.ShowBars(colCompileMs, ShareKind.Compile, BarScale.OfLargest);
            _rows.ShowBars(colDurationMs, ShareKind.Duration, BarScale.OfLargest);
            _rows.ShowBars(colCpuMs, ShareKind.Cpu, BarScale.OfLargest);
            _rows.ShowBars(colWaitMs, ShareKind.Wait, BarScale.OfLargest);
            _rows.ShowBars(colLogicalReads, ShareKind.Reads, BarScale.OfLargest);
            _rows.ItemActivated += e => ShowRequested?.Invoke(e);
        }

        #endregion

        #region Rows

        [Browsable(false)]
        public OverviewEntry CurrentItem => _rows.CurrentItem;

        // Makes the first matching row current (silently); a row the filter hides is shown first. False when absent
        public bool SelectItem(Func<OverviewEntry, bool> match) => _rows.SelectItem(match);

        // The current row stays its tab's: the rows come anew with every change of a tab, Delete would close another one
        public void Show(IEnumerable<OverviewEntry> entries)
        {
            var current = CurrentItem?.Tag;
            _rows.SetItems(entries);
            if (current != null) SelectItem(e => e.Tag == current);
        }

        private static GridRow<OverviewEntry> MakeRow(OverviewEntry e)
        {
            var plan = e.Plan;
            var t = plan?.Totals;
            var row = new GridRow<OverviewEntry>
            {
                Item = e,
                Cells = new[]
                {
                    e.IsLoading ? e.Title + " (loading...)" : e.Title,
                    plan == null ? null : (object)t.StatementCount,
                    plan == null ? null : (object)t.OperatorCount,
                    plan == null ? null : (object)t.Cost,
                    plan == null ? null : (object)t.WarningCount,
                    plan == null ? null : (object)t.MissingIndexCount,
                    GridCell.Of(t?.DurationMs),
                    GridCell.Of(t?.CpuMs),
                    GridCell.Of(t?.WaitMs),
                    t == null ? null : StatementColumns.TopWait(t.Waits),
                    t?.CompileMs.HasValue == true ? (object)t.CompileMs.Value : null,
                    GridCell.Of(t?.UdfElapsedMs),
                    GridCell.Of(t?.LogicalReads),
                    GridCell.Of(t?.PlanSizeKb),
                    GridCell.Of(t?.GrantedMemoryKb),
                    plan?.SqlServerVersion
                }
            };
            return row.Warned(plan?.Statements.SelectMany(s => s.AllWarnings) ?? Enumerable.Empty<PlanWarning>(), WarningsField, fill: false); // In the Warnings cell's tooltip, as the Statements grid
        }

        // The file the plan came from over the Plan column (none for a plan from the clipboard or a server)
        private static string ToolTipFor(OverviewEntry e, int field, object value) =>
            field == PlanField && e.FilePath != null ? e.FilePath : RowGridEngine<OverviewEntry>.LongText(value);

        #endregion

        #region Icons and figures

        // The Plan cell: the tab's own icon before the title (OverviewEntry.Icon), else a loaded plan's kind's
        private void OnCustomRowCellEdit(object sender, CustomRowCellEditEventArgs e)
        {
            if (e.Column != colPlan || !(_view.GetRow(e.RowHandle) is GridRow<OverviewEntry> r)) return;
            if (r.Item.Icon != null) e.RepositoryItem = IconEdit(r.Item.Icon);
            else if (r.Item.Plan != null) e.RepositoryItem = r.Item.Plan.IsActual ? _actualEdit : _estimatedEdit;
        }

        private readonly Dictionary<string, RepositoryItemTextEdit> _iconEdits = new Dictionary<string, RepositoryItemTextEdit>();

        // A cell with this icon before its text, one for every row of a kind
        private RepositoryItemTextEdit IconEdit(string icon)
        {
            if (_iconEdits.TryGetValue(icon, out var edit)) return edit;
            _iconEdits[icon] = edit = new RepositoryItemTextEdit { AutoHeight = false, ContextImageOptions = { SvgImage = Icons.Get(icon) } };
            _grid.RepositoryItems.Add(edit);
            return edit;
        }

        #endregion

        #region Row menu

        // The selected row's plan can be compared with other's: another plan, of either kind, both loaded
        private static bool CanCompare(OverviewEntry selected, OverviewEntry other) =>
            selected?.Plan != null && other?.Plan != null && selected.Plan != other.Plan && !selected.IsLoading && !other.IsLoading;

        // Compare with the selected plan (A) added to the menu of another (B) when they can be compared: a row's menu and a tab's
        internal static void AddCompare(DXPopupMenu menu, OverviewEntry selected, OverviewEntry other, Action<OverviewEntry, OverviewEntry> compare)
        {
            if (!CanCompare(selected, other)) return;
            menu.Items.Add(new DXMenuItem("Compare with «" + selected.Title + "»", (s, a) => compare(selected, other))
                { ImageOptions = { SvgImage = Icons.Get(Icons.Compare) } });
        }

        // A right press on a row opens its menu, the press handled: the grid would make the row current
        private void OnViewMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Right) return;
            var hit = _view.CalcHitInfo(e.Location);
            if (!hit.InRow || !(_view.GetRow(hit.RowHandle) is GridRow<OverviewEntry> r)) return;
            DXMouseEventArgs.GetMouseArgs(e).Handled = true;
            var menu = RowMenu(r.Item);
            MenuManagerHelper.ShowMenu(menu, _grid.LookAndFeel, _grid.MenuManager, _grid, e.Location);
        }

        // The menu of a row: Compare with the selected row's plan when it can be, then the tab's items the host adds
        public DXPopupMenu RowMenu(OverviewEntry entry)
        {
            var menu = new DXPopupMenu();
            AddCompare(menu, CurrentItem, entry, (a, b) => CompareRequested?.Invoke(a, b));
            RowMenuShowing?.Invoke(entry, menu);
            return menu;
        }

        #endregion

        #region Close button and keys

        // The cross in the first column closes the tab of its row
        private void OnRowCellClick(object sender, RowCellClickEventArgs e)
        {
            if (e.RowHandle < 0 || e.Button != MouseButtons.Left || e.Column != colClose) return;
            if (_view.GetRow(e.RowHandle) is GridRow<OverviewEntry> r) CloseRequested?.Invoke(r.Item);
        }

        private void OnGridKeyDown(object sender, KeyEventArgs e) => OnKey(e);

        protected override void OnKeyDown(KeyEventArgs e)
        {
            OnKey(e);
            if (!e.Handled) base.OnKeyDown(e);
        }

        // Delete closes the current row's tab, Enter shows it
        private void OnKey(KeyEventArgs e)
        {
            var item = CurrentItem;
            if (item != null && e.KeyCode == Keys.Delete) { CloseRequested?.Invoke(item); e.Handled = true; }
            else if (item != null && e.KeyCode == Keys.Enter) { ShowRequested?.Invoke(item); e.Handled = true; }
        }

        protected override bool ProcessDialogKey(Keys keyData)
        {
            if (keyData == Keys.Enter && CurrentItem != null) { ShowRequested?.Invoke(CurrentItem); return true; }
            return base.ProcessDialogKey(keyData);
        }

        #endregion
    }
}
