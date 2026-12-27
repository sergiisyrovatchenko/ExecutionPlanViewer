namespace ExecutionPlan.Viewer
{
    partial class OperatorGrid
    {
        // Required designer variable.
        private System.ComponentModel.IContainer components = null;

        // Clean up any resources being used.
        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null)) components.Dispose();
            base.Dispose(disposing);
        }

        #region Component Designer generated code

        // Required method for Designer support - do not modify the contents of this method with the code editor.
        private void InitializeComponent()
        {
            this._grid = new DevExpress.XtraGrid.GridControl();
            this._view = new DevExpress.XtraGrid.Views.Grid.GridView();
            this.colNode = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colOperator = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colOperatorCost = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colSubtreeCost = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colEstCpu = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colEstIo = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colEstRows = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colActualRows = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colRowsRead = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colExecutions = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colLogicalReads = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colCpuMs = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colDurationMs = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colParallel = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colMode = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colDatabase = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colSchema = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colObject = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colAlias = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colIndex = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colSeekPredicate = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colPredicate = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colInputKb = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colOutputKb = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colUsedKb = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colWarnings = new DevExpress.XtraGrid.Columns.GridColumn();
            ((System.ComponentModel.ISupportInitialize)(this._grid)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this._view)).BeginInit();
            this.SuspendLayout();
            // 
            // _grid
            // 
            this._grid.Dock = System.Windows.Forms.DockStyle.Fill;
            this._grid.Location = new System.Drawing.Point(1, 1);
            this._grid.MainView = this._view;
            this._grid.Name = "_grid";
            this._grid.Size = new System.Drawing.Size(898, 298);
            this._grid.TabIndex = 0;
            this._grid.ViewCollection.AddRange(new DevExpress.XtraGrid.Views.Base.BaseView[] {
            this._view});
            // 
            // _view
            // 
            this._view.Columns.AddRange(new DevExpress.XtraGrid.Columns.GridColumn[] {
            this.colNode,
            this.colOperator,
            this.colOperatorCost,
            this.colSubtreeCost,
            this.colEstCpu,
            this.colEstIo,
            this.colEstRows,
            this.colActualRows,
            this.colRowsRead,
            this.colExecutions,
            this.colLogicalReads,
            this.colCpuMs,
            this.colDurationMs,
            this.colParallel,
            this.colMode,
            this.colDatabase,
            this.colSchema,
            this.colObject,
            this.colAlias,
            this.colIndex,
            this.colSeekPredicate,
            this.colPredicate,
            this.colInputKb,
            this.colOutputKb,
            this.colUsedKb,
            this.colWarnings});
            this._view.FocusRectStyle = DevExpress.XtraGrid.Views.Grid.DrawFocusRectStyle.None;
            this._view.GridControl = this._grid;
            this._view.Name = "_view";
            this._view.OptionsBehavior.AutoPopulateColumns = false;
            this._view.OptionsBehavior.Editable = false;
            this._view.OptionsBehavior.ReadOnly = true;
            this._view.OptionsCustomization.AllowGroup = false;
            this._view.OptionsCustomization.AllowQuickHideColumns = false;
            this._view.OptionsFind.AllowFindPanel = false;
            this._view.OptionsHint.ShowCellHints = false;
            this._view.OptionsMenu.ShowAutoFilterRowItem = false;
            this._view.OptionsMenu.EnableGroupPanelMenu = false;
            this._view.OptionsSelection.EnableAppearanceFocusedCell = false;
            this._view.OptionsView.ColumnAutoWidth = false;
            this._view.OptionsView.ShowFilterPanelMode = DevExpress.XtraGrid.Views.Base.ShowFilterPanelMode.Never;
            this._view.OptionsView.ShowGroupPanel = false;
            this._view.OptionsView.ShowIndicator = false;
            this._view.SortInfo.AddRange(new DevExpress.XtraGrid.Columns.GridColumnSortInfo[] {
            new DevExpress.XtraGrid.Columns.GridColumnSortInfo(this.colDurationMs, DevExpress.Data.ColumnSortOrder.Descending)});
            // 
            // colNode
            // 
            this.colNode.Caption = "Node";
            this.colNode.FieldName = "Node";
            this.colNode.Name = "colNode";
            this.colNode.Visible = true;
            this.colNode.VisibleIndex = 0;
            this.colNode.Width = 45;
            // 
            // colOperator
            // 
            this.colOperator.Caption = "Operator";
            this.colOperator.FieldName = "Operator";
            this.colOperator.Name = "colOperator";
            this.colOperator.Visible = true;
            this.colOperator.VisibleIndex = 6;
            this.colOperator.Width = 260;
            // 
            // colOperatorCost
            // 
            this.colOperatorCost.AppearanceCell.Options.UseTextOptions = true;
            this.colOperatorCost.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colOperatorCost.Caption = "Operator";
            this.colOperatorCost.FieldName = "OperatorCost";
            this.colOperatorCost.Name = "colOperatorCost";
            this.colOperatorCost.Visible = true;
            this.colOperatorCost.VisibleIndex = 15;
            this.colOperatorCost.Width = 95;
            // 
            // colSubtreeCost
            // 
            this.colSubtreeCost.AppearanceCell.Options.UseTextOptions = true;
            this.colSubtreeCost.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colSubtreeCost.Caption = "Subtree";
            this.colSubtreeCost.FieldName = "SubtreeCost";
            this.colSubtreeCost.Name = "colSubtreeCost";
            this.colSubtreeCost.Visible = true;
            this.colSubtreeCost.VisibleIndex = 14;
            this.colSubtreeCost.Width = 95;
            // 
            // colEstCpu
            // 
            this.colEstCpu.AppearanceCell.Options.UseTextOptions = true;
            this.colEstCpu.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colEstCpu.Caption = "CPU";
            this.colEstCpu.FieldName = "EstCpu";
            this.colEstCpu.Name = "colEstCpu";
            this.colEstCpu.Visible = true;
            this.colEstCpu.VisibleIndex = 16;
            this.colEstCpu.Width = 85;
            // 
            // colEstIo
            // 
            this.colEstIo.AppearanceCell.Options.UseTextOptions = true;
            this.colEstIo.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colEstIo.Caption = "I/O";
            this.colEstIo.FieldName = "EstIo";
            this.colEstIo.Name = "colEstIo";
            this.colEstIo.Visible = true;
            this.colEstIo.VisibleIndex = 17;
            this.colEstIo.Width = 85;
            // 
            // colEstRows
            // 
            this.colEstRows.AppearanceCell.Options.UseTextOptions = true;
            this.colEstRows.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colEstRows.Caption = "Est. rows";
            this.colEstRows.DisplayFormat.FormatString = "#,0.##";
            this.colEstRows.DisplayFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
            this.colEstRows.FieldName = "EstRows";
            this.colEstRows.Name = "colEstRows";
            this.colEstRows.Visible = true;
            this.colEstRows.VisibleIndex = 13;
            this.colEstRows.Width = 95;
            // 
            // colActualRows
            // 
            this.colActualRows.AppearanceCell.Options.UseTextOptions = true;
            this.colActualRows.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colActualRows.Caption = "Actual rows";
            this.colActualRows.DisplayFormat.FormatString = "#,0";
            this.colActualRows.DisplayFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
            this.colActualRows.FieldName = "ActualRows";
            this.colActualRows.Name = "colActualRows";
            this.colActualRows.Visible = true;
            this.colActualRows.VisibleIndex = 11;
            this.colActualRows.Width = 95;
            // 
            // colRowsRead
            // 
            this.colRowsRead.AppearanceCell.Options.UseTextOptions = true;
            this.colRowsRead.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colRowsRead.Caption = "Rows read";
            this.colRowsRead.DisplayFormat.FormatString = "#,0";
            this.colRowsRead.DisplayFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
            this.colRowsRead.FieldName = "RowsRead";
            this.colRowsRead.Name = "colRowsRead";
            this.colRowsRead.Visible = true;
            this.colRowsRead.VisibleIndex = 12;
            this.colRowsRead.Width = 95;
            // 
            // colExecutions
            // 
            this.colExecutions.AppearanceCell.Options.UseTextOptions = true;
            this.colExecutions.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colExecutions.Caption = "Executions";
            this.colExecutions.DisplayFormat.FormatString = "#,0";
            this.colExecutions.DisplayFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
            this.colExecutions.FieldName = "Executions";
            this.colExecutions.Name = "colExecutions";
            this.colExecutions.Visible = true;
            this.colExecutions.VisibleIndex = 10;
            this.colExecutions.Width = 80;
            // 
            // colLogicalReads
            // 
            this.colLogicalReads.AppearanceCell.Options.UseTextOptions = true;
            this.colLogicalReads.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colLogicalReads.Caption = "Reads";
            this.colLogicalReads.DisplayFormat.FormatString = "#,0";
            this.colLogicalReads.DisplayFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
            this.colLogicalReads.FieldName = "LogicalReads";
            this.colLogicalReads.Name = "colLogicalReads";
            this.colLogicalReads.Visible = true;
            this.colLogicalReads.VisibleIndex = 9;
            this.colLogicalReads.Width = 95;
            // 
            // colCpuMs
            // 
            this.colCpuMs.AppearanceCell.Options.UseTextOptions = true;
            this.colCpuMs.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colCpuMs.Caption = "CPU";
            this.colCpuMs.FieldName = "CpuMs";
            this.colCpuMs.Name = "colCpuMs";
            this.colCpuMs.Visible = true;
            this.colCpuMs.VisibleIndex = 8;
            this.colCpuMs.Width = 90;
            // 
            // colDurationMs
            // 
            this.colDurationMs.AppearanceCell.Options.UseTextOptions = true;
            this.colDurationMs.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colDurationMs.Caption = "Duration";
            this.colDurationMs.FieldName = "DurationMs";
            this.colDurationMs.Name = "colDurationMs";
            this.colDurationMs.Visible = true;
            this.colDurationMs.VisibleIndex = 7;
            this.colDurationMs.Width = 90;
            // 
            // colParallel
            // 
            this.colParallel.Caption = "Par.";
            this.colParallel.FieldName = "Parallel";
            this.colParallel.ImageOptions.Alignment = System.Drawing.StringAlignment.Center;
            this.colParallel.Name = "colParallel";
            this.colParallel.OptionsColumn.ShowCaption = false;
            this.colParallel.Visible = true;
            this.colParallel.VisibleIndex = 18;
            this.colParallel.Width = 40;
            // 
            // colMode
            // 
            this.colMode.Caption = "Mode";
            this.colMode.FieldName = "Mode";
            this.colMode.Name = "colMode";
            this.colMode.Visible = true;
            this.colMode.VisibleIndex = 19;
            this.colMode.Width = 60;
            // 
            // colDatabase
            // 
            this.colDatabase.Caption = "Database";
            this.colDatabase.FieldName = "Database";
            this.colDatabase.Name = "colDatabase";
            this.colDatabase.Visible = true;
            this.colDatabase.VisibleIndex = 1;
            this.colDatabase.Width = 110;
            // 
            // colSchema
            // 
            this.colSchema.Caption = "Schema";
            this.colSchema.FieldName = "Schema";
            this.colSchema.Name = "colSchema";
            this.colSchema.Visible = true;
            this.colSchema.VisibleIndex = 2;
            this.colSchema.Width = 70;
            // 
            // colObject
            // 
            this.colObject.Caption = "Object";
            this.colObject.FieldName = "Object";
            this.colObject.Name = "colObject";
            this.colObject.Visible = true;
            this.colObject.VisibleIndex = 3;
            this.colObject.Width = 180;
            // 
            // colAlias
            // 
            this.colAlias.Caption = "Alias";
            this.colAlias.FieldName = "Alias";
            this.colAlias.Name = "colAlias";
            this.colAlias.Visible = true;
            this.colAlias.VisibleIndex = 5;
            this.colAlias.Width = 70;
            // 
            // colIndex
            // 
            this.colIndex.Caption = "Index";
            this.colIndex.FieldName = "Index";
            this.colIndex.Name = "colIndex";
            this.colIndex.Visible = true;
            this.colIndex.VisibleIndex = 4;
            this.colIndex.Width = 200;
            // 
            // colSeekPredicate
            // 
            this.colSeekPredicate.Caption = "Seek Predicate";
            this.colSeekPredicate.FieldName = "SeekPredicate";
            this.colSeekPredicate.Name = "colSeekPredicate";
            this.colSeekPredicate.OptionsFilter.FilterPopupMode = DevExpress.XtraGrid.Columns.FilterPopupMode.Excel;
            this.colSeekPredicate.Visible = true;
            this.colSeekPredicate.VisibleIndex = 20;
            this.colSeekPredicate.Width = 260;
            // 
            // colPredicate
            // 
            this.colPredicate.Caption = "Predicate";
            this.colPredicate.FieldName = "Predicate";
            this.colPredicate.Name = "colPredicate";
            this.colPredicate.OptionsFilter.FilterPopupMode = DevExpress.XtraGrid.Columns.FilterPopupMode.Excel;
            this.colPredicate.Visible = true;
            this.colPredicate.VisibleIndex = 21;
            this.colPredicate.Width = 300;
            // 
            // colInputKb
            // 
            this.colInputKb.AppearanceCell.Options.UseTextOptions = true;
            this.colInputKb.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colInputKb.Caption = "Input";
            this.colInputKb.FieldName = "InputKb";
            this.colInputKb.Name = "colInputKb";
            this.colInputKb.Visible = true;
            this.colInputKb.VisibleIndex = 22;
            this.colInputKb.Width = 84;
            // 
            // colOutputKb
            // 
            this.colOutputKb.AppearanceCell.Options.UseTextOptions = true;
            this.colOutputKb.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colOutputKb.Caption = "Output";
            this.colOutputKb.FieldName = "OutputKb";
            this.colOutputKb.Name = "colOutputKb";
            this.colOutputKb.Visible = true;
            this.colOutputKb.VisibleIndex = 23;
            this.colOutputKb.Width = 84;
            // 
            // colUsedKb
            // 
            this.colUsedKb.AppearanceCell.Options.UseTextOptions = true;
            this.colUsedKb.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colUsedKb.Caption = "Used";
            this.colUsedKb.FieldName = "UsedKb";
            this.colUsedKb.Name = "colUsedKb";
            this.colUsedKb.Visible = true;
            this.colUsedKb.VisibleIndex = 24;
            this.colUsedKb.Width = 84;
            // 
            // colWarnings
            // 
            this.colWarnings.Caption = "Warnings";
            this.colWarnings.FieldName = "Warnings";
            this.colWarnings.Name = "colWarnings";
            this.colWarnings.Visible = true;
            this.colWarnings.VisibleIndex = 25;
            this.colWarnings.Width = 200;
            // 
            // OperatorGrid
            // 
            this.Controls.Add(this._grid);
            this.Name = "OperatorGrid";
            this.Padding = new System.Windows.Forms.Padding(1);
            this.Size = new System.Drawing.Size(900, 300);
            ((System.ComponentModel.ISupportInitialize)(this._grid)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this._view)).EndInit();
            this.ResumeLayout(false);

        }

        #endregion

        private DevExpress.XtraGrid.GridControl _grid;
        private DevExpress.XtraGrid.Views.Grid.GridView _view;
        private DevExpress.XtraGrid.Columns.GridColumn colNode;
        private DevExpress.XtraGrid.Columns.GridColumn colOperator;
        private DevExpress.XtraGrid.Columns.GridColumn colOperatorCost;
        private DevExpress.XtraGrid.Columns.GridColumn colSubtreeCost;
        private DevExpress.XtraGrid.Columns.GridColumn colEstCpu;
        private DevExpress.XtraGrid.Columns.GridColumn colEstIo;
        private DevExpress.XtraGrid.Columns.GridColumn colEstRows;
        private DevExpress.XtraGrid.Columns.GridColumn colActualRows;
        private DevExpress.XtraGrid.Columns.GridColumn colRowsRead;
        private DevExpress.XtraGrid.Columns.GridColumn colExecutions;
        private DevExpress.XtraGrid.Columns.GridColumn colLogicalReads;
        private DevExpress.XtraGrid.Columns.GridColumn colCpuMs;
        private DevExpress.XtraGrid.Columns.GridColumn colDurationMs;
        private DevExpress.XtraGrid.Columns.GridColumn colParallel;
        private DevExpress.XtraGrid.Columns.GridColumn colMode;
        private DevExpress.XtraGrid.Columns.GridColumn colDatabase;
        private DevExpress.XtraGrid.Columns.GridColumn colSchema;
        private DevExpress.XtraGrid.Columns.GridColumn colObject;
        private DevExpress.XtraGrid.Columns.GridColumn colAlias;
        private DevExpress.XtraGrid.Columns.GridColumn colIndex;
        private DevExpress.XtraGrid.Columns.GridColumn colSeekPredicate;
        private DevExpress.XtraGrid.Columns.GridColumn colPredicate;
        private DevExpress.XtraGrid.Columns.GridColumn colInputKb;
        private DevExpress.XtraGrid.Columns.GridColumn colOutputKb;
        private DevExpress.XtraGrid.Columns.GridColumn colUsedKb;
        private DevExpress.XtraGrid.Columns.GridColumn colWarnings;
    }
}
