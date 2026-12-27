namespace ExecutionPlan.Viewer
{
    partial class TableIoGrid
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
            this.colDatabase = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colSchema = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colObject = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colIndex = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colOperator = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colActualRows = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colRowsRead = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colRowsWritten = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colExecutions = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colLogicalReads = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colPhysicalReads = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colReadAheads = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colLobReads = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colLookups = new DevExpress.XtraGrid.Columns.GridColumn();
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
            this.colDatabase,
            this.colSchema,
            this.colObject,
            this.colIndex,
            this.colOperator,
            this.colLogicalReads,
            this.colExecutions,
            this.colActualRows,
            this.colRowsRead,
            this.colRowsWritten,
            this.colLookups,
            this.colPhysicalReads,
            this.colReadAheads,
            this.colLobReads});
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
            new DevExpress.XtraGrid.Columns.GridColumnSortInfo(this.colLogicalReads, DevExpress.Data.ColumnSortOrder.Descending)});
            // 
            // colDatabase
            // 
            this.colDatabase.Caption = "Database";
            this.colDatabase.FieldName = "Database";
            this.colDatabase.Name = "colDatabase";
            this.colDatabase.Visible = true;
            this.colDatabase.VisibleIndex = 0;
            this.colDatabase.Width = 110;
            // 
            // colSchema
            // 
            this.colSchema.Caption = "Schema";
            this.colSchema.FieldName = "Schema";
            this.colSchema.Name = "colSchema";
            this.colSchema.Visible = true;
            this.colSchema.VisibleIndex = 1;
            this.colSchema.Width = 70;
            // 
            // colObject
            // 
            this.colObject.Caption = "Object";
            this.colObject.FieldName = "Object";
            this.colObject.Name = "colObject";
            this.colObject.Visible = true;
            this.colObject.VisibleIndex = 2;
            this.colObject.Width = 200;
            // 
            // colIndex
            // 
            this.colIndex.Caption = "Index";
            this.colIndex.FieldName = "Index";
            this.colIndex.Name = "colIndex";
            this.colIndex.Visible = true;
            this.colIndex.VisibleIndex = 3;
            this.colIndex.Width = 280;
            // 
            // colOperator
            // 
            this.colOperator.Caption = "Operator";
            this.colOperator.FieldName = "Operator";
            this.colOperator.Name = "colOperator";
            this.colOperator.Visible = true;
            this.colOperator.VisibleIndex = 4;
            this.colOperator.Width = 160;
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
            this.colActualRows.VisibleIndex = 8;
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
            this.colRowsRead.VisibleIndex = 9;
            this.colRowsRead.Width = 95;
            // 
            // colRowsWritten
            // 
            this.colRowsWritten.AppearanceCell.Options.UseTextOptions = true;
            this.colRowsWritten.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colRowsWritten.Caption = "Rows written";
            this.colRowsWritten.DisplayFormat.FormatString = "#,0";
            this.colRowsWritten.DisplayFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
            this.colRowsWritten.FieldName = "RowsWritten";
            this.colRowsWritten.Name = "colRowsWritten";
            this.colRowsWritten.Visible = true;
            this.colRowsWritten.VisibleIndex = 10;
            this.colRowsWritten.Width = 95;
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
            this.colExecutions.VisibleIndex = 6;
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
            this.colLogicalReads.VisibleIndex = 5;
            this.colLogicalReads.Width = 95;
            // 
            // colPhysicalReads
            // 
            this.colPhysicalReads.AppearanceCell.Options.UseTextOptions = true;
            this.colPhysicalReads.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colPhysicalReads.Caption = "Physical reads";
            this.colPhysicalReads.DisplayFormat.FormatString = "#,0;-#,0;''";
            this.colPhysicalReads.DisplayFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
            this.colPhysicalReads.FieldName = "PhysicalReads";
            this.colPhysicalReads.Name = "colPhysicalReads";
            this.colPhysicalReads.Visible = true;
            this.colPhysicalReads.VisibleIndex = 11;
            this.colPhysicalReads.Width = 95;
            // 
            // colReadAheads
            // 
            this.colReadAheads.AppearanceCell.Options.UseTextOptions = true;
            this.colReadAheads.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colReadAheads.Caption = "Read-ahead reads";
            this.colReadAheads.DisplayFormat.FormatString = "#,0;-#,0;''";
            this.colReadAheads.DisplayFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
            this.colReadAheads.FieldName = "ReadAheads";
            this.colReadAheads.Name = "colReadAheads";
            this.colReadAheads.Visible = true;
            this.colReadAheads.VisibleIndex = 12;
            this.colReadAheads.Width = 110;
            // 
            // colLobReads
            // 
            this.colLobReads.AppearanceCell.Options.UseTextOptions = true;
            this.colLobReads.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colLobReads.Caption = "LOB reads";
            this.colLobReads.DisplayFormat.FormatString = "#,0;-#,0;''";
            this.colLobReads.DisplayFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
            this.colLobReads.FieldName = "LobReads";
            this.colLobReads.Name = "colLobReads";
            this.colLobReads.Visible = true;
            this.colLobReads.VisibleIndex = 13;
            this.colLobReads.Width = 80;
            // 
            // colLookups
            // 
            this.colLookups.Caption = "Lookups";
            this.colLookups.DisplayFormat.FormatString = "#,0;-#,0;''";
            this.colLookups.DisplayFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
            this.colLookups.FieldName = "Lookups";
            this.colLookups.Name = "colLookups";
            this.colLookups.Visible = true;
            this.colLookups.VisibleIndex = 7;
            this.colLookups.Width = 60;
            // 
            // TableIoGrid
            // 
            this.Controls.Add(this._grid);
            this.Name = "TableIoGrid";
            this.Padding = new System.Windows.Forms.Padding(1);
            this.Size = new System.Drawing.Size(900, 300);
            ((System.ComponentModel.ISupportInitialize)(this._grid)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this._view)).EndInit();
            this.ResumeLayout(false);

        }

        #endregion

        private DevExpress.XtraGrid.GridControl _grid;
        private DevExpress.XtraGrid.Views.Grid.GridView _view;
        private DevExpress.XtraGrid.Columns.GridColumn colDatabase;
        private DevExpress.XtraGrid.Columns.GridColumn colSchema;
        private DevExpress.XtraGrid.Columns.GridColumn colObject;
        private DevExpress.XtraGrid.Columns.GridColumn colIndex;
        private DevExpress.XtraGrid.Columns.GridColumn colOperator;
        private DevExpress.XtraGrid.Columns.GridColumn colActualRows;
        private DevExpress.XtraGrid.Columns.GridColumn colRowsRead;
        private DevExpress.XtraGrid.Columns.GridColumn colRowsWritten;
        private DevExpress.XtraGrid.Columns.GridColumn colExecutions;
        private DevExpress.XtraGrid.Columns.GridColumn colLogicalReads;
        private DevExpress.XtraGrid.Columns.GridColumn colPhysicalReads;
        private DevExpress.XtraGrid.Columns.GridColumn colReadAheads;
        private DevExpress.XtraGrid.Columns.GridColumn colLobReads;
        private DevExpress.XtraGrid.Columns.GridColumn colLookups;
    }
}
