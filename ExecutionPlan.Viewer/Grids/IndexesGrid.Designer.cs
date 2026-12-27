namespace ExecutionPlan.Viewer
{
    partial class IndexesGrid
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
            this.colType = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colColumns = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colIncludes = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colSize = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colUncompressed = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colUnusedKb = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colRows = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colPartitions = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colSeeks = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colScans = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colLookups = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colUpdates = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colLastRead = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colLastWrite = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colPrimaryKey = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colUnique = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colDisabled = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colFilter = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colTotalSize = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colUnused = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colDuplicated = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colOverlapping = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colPlanUsed = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colSharePercent = new DevExpress.XtraGrid.Columns.GridColumn();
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
            this.colType,
            this.colColumns,
            this.colIncludes,
            this.colSize,
            this.colUncompressed,
            this.colUnusedKb,
            this.colRows,
            this.colPartitions,
            this.colSeeks,
            this.colScans,
            this.colLookups,
            this.colUpdates,
            this.colLastRead,
            this.colLastWrite,
            this.colPrimaryKey,
            this.colUnique,
            this.colDisabled,
            this.colFilter,
            this.colTotalSize,
            this.colUnused,
            this.colDuplicated,
            this.colOverlapping,
            this.colPlanUsed,
            this.colSharePercent});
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
            new DevExpress.XtraGrid.Columns.GridColumnSortInfo(this.colTotalSize, DevExpress.Data.ColumnSortOrder.Descending),
            new DevExpress.XtraGrid.Columns.GridColumnSortInfo(this.colDatabase, DevExpress.Data.ColumnSortOrder.Ascending),
            new DevExpress.XtraGrid.Columns.GridColumnSortInfo(this.colSchema, DevExpress.Data.ColumnSortOrder.Ascending),
            new DevExpress.XtraGrid.Columns.GridColumnSortInfo(this.colObject, DevExpress.Data.ColumnSortOrder.Ascending),
            new DevExpress.XtraGrid.Columns.GridColumnSortInfo(this.colColumns, DevExpress.Data.ColumnSortOrder.Ascending),
            new DevExpress.XtraGrid.Columns.GridColumnSortInfo(this.colIndex, DevExpress.Data.ColumnSortOrder.Ascending)});
            // 
            // colDatabase
            // 
            this.colDatabase.Caption = "Database";
            this.colDatabase.FieldName = "Database";
            this.colDatabase.Name = "colDatabase";
            this.colDatabase.Visible = true;
            this.colDatabase.VisibleIndex = 2;
            this.colDatabase.Width = 110;
            // 
            // colSchema
            // 
            this.colSchema.Caption = "Schema";
            this.colSchema.FieldName = "Schema";
            this.colSchema.Name = "colSchema";
            this.colSchema.Visible = true;
            this.colSchema.VisibleIndex = 3;
            this.colSchema.Width = 70;
            // 
            // colObject
            // 
            this.colObject.Caption = "Object";
            this.colObject.FieldName = "Object";
            this.colObject.Name = "colObject";
            this.colObject.Visible = true;
            this.colObject.VisibleIndex = 4;
            this.colObject.Width = 200;
            // 
            // colIndex
            // 
            this.colIndex.Caption = "Index";
            this.colIndex.FieldName = "Index";
            this.colIndex.Name = "colIndex";
            this.colIndex.Visible = true;
            this.colIndex.VisibleIndex = 5;
            this.colIndex.Width = 220;
            this.colType.AppearanceCell.Options.UseTextOptions = true;
            this.colType.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Center;
            this.colType.Caption = "Type";
            this.colType.FieldName = "Type";
            this.colType.Name = "colType";
            this.colType.Visible = true;
            this.colType.VisibleIndex = 6;
            this.colType.Width = 120;
            this.colColumns.Caption = "Index columns";
            this.colColumns.FieldName = "Columns";
            this.colColumns.Name = "colColumns";
            this.colColumns.Visible = true;
            this.colColumns.VisibleIndex = 7;
            this.colColumns.Width = 220;
            this.colIncludes.Caption = "Includes";
            this.colIncludes.FieldName = "Includes";
            this.colIncludes.Name = "colIncludes";
            this.colIncludes.Visible = true;
            this.colIncludes.VisibleIndex = 8;
            this.colIncludes.Width = 180;
            this.colSize.AppearanceCell.Options.UseTextOptions = true;
            this.colSize.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colSize.Caption = "Size";
            this.colSize.FieldName = "SizeKb";
            this.colSize.Name = "colSize";
            this.colSize.Visible = true;
            this.colSize.VisibleIndex = 10;
            this.colSize.Width = 80;
            this.colUncompressed.AppearanceCell.Options.UseTextOptions = true;
            this.colUncompressed.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colUncompressed.Caption = "Uncompressed";
            this.colUncompressed.FieldName = "UncompressedKb";
            this.colUncompressed.Name = "colUncompressed";
            this.colUncompressed.Visible = true;
            this.colUncompressed.VisibleIndex = 11;
            this.colUncompressed.Width = 90;
            this.colUnusedKb.AppearanceCell.Options.UseTextOptions = true;
            this.colUnusedKb.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colUnusedKb.Caption = "Unused space";
            this.colUnusedKb.FieldName = "UnusedKb";
            this.colUnusedKb.Name = "colUnusedKb";
            this.colUnusedKb.Visible = true;
            this.colUnusedKb.VisibleIndex = 12;
            this.colUnusedKb.Width = 85;
            this.colRows.AppearanceCell.Options.UseTextOptions = true;
            this.colRows.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colRows.Caption = "Rows";
            this.colRows.DisplayFormat.FormatString = "#,0";
            this.colRows.DisplayFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
            this.colRows.FieldName = "Rows";
            this.colRows.Name = "colRows";
            this.colRows.Visible = true;
            this.colRows.VisibleIndex = 13;
            this.colRows.Width = 90;
            this.colPartitions.AppearanceCell.Options.UseTextOptions = true;
            this.colPartitions.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colPartitions.Caption = "Partitions";
            this.colPartitions.DisplayFormat.FormatString = "#,0";
            this.colPartitions.DisplayFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
            this.colPartitions.FieldName = "Partitions";
            this.colPartitions.Name = "colPartitions";
            this.colPartitions.Visible = true;
            this.colPartitions.VisibleIndex = 14;
            this.colPartitions.Width = 65;
            this.colSeeks.AppearanceCell.Options.UseTextOptions = true;
            this.colSeeks.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colSeeks.Caption = "Seeks";
            this.colSeeks.DisplayFormat.FormatString = "#,0";
            this.colSeeks.DisplayFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
            this.colSeeks.FieldName = "Seeks";
            this.colSeeks.Name = "colSeeks";
            this.colSeeks.Visible = true;
            this.colSeeks.VisibleIndex = 15;
            this.colSeeks.Width = 75;
            this.colScans.AppearanceCell.Options.UseTextOptions = true;
            this.colScans.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colScans.Caption = "Scans";
            this.colScans.DisplayFormat.FormatString = "#,0";
            this.colScans.DisplayFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
            this.colScans.FieldName = "Scans";
            this.colScans.Name = "colScans";
            this.colScans.Visible = true;
            this.colScans.VisibleIndex = 16;
            this.colScans.Width = 75;
            this.colLookups.AppearanceCell.Options.UseTextOptions = true;
            this.colLookups.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colLookups.Caption = "Lookups";
            this.colLookups.DisplayFormat.FormatString = "#,0";
            this.colLookups.DisplayFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
            this.colLookups.FieldName = "Lookups";
            this.colLookups.Name = "colLookups";
            this.colLookups.Visible = true;
            this.colLookups.VisibleIndex = 17;
            this.colLookups.Width = 75;
            this.colUpdates.AppearanceCell.Options.UseTextOptions = true;
            this.colUpdates.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colUpdates.Caption = "Updates";
            this.colUpdates.DisplayFormat.FormatString = "#,0";
            this.colUpdates.DisplayFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
            this.colUpdates.FieldName = "Updates";
            this.colUpdates.Name = "colUpdates";
            this.colUpdates.Visible = true;
            this.colUpdates.VisibleIndex = 18;
            this.colUpdates.Width = 75;
            this.colLastRead.AppearanceCell.Options.UseTextOptions = true;
            this.colLastRead.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Center;
            this.colLastRead.Caption = "Last read";
            this.colLastRead.DisplayFormat.FormatString = "yyyy-MM-dd HH:mm";
            this.colLastRead.DisplayFormat.FormatType = DevExpress.Utils.FormatType.DateTime;
            this.colLastRead.FieldName = "LastRead";
            this.colLastRead.Name = "colLastRead";
            this.colLastRead.Visible = true;
            this.colLastRead.VisibleIndex = 19;
            this.colLastRead.Width = 115;
            this.colLastWrite.AppearanceCell.Options.UseTextOptions = true;
            this.colLastWrite.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Center;
            this.colLastWrite.Caption = "Last write";
            this.colLastWrite.DisplayFormat.FormatString = "yyyy-MM-dd HH:mm";
            this.colLastWrite.DisplayFormat.FormatType = DevExpress.Utils.FormatType.DateTime;
            this.colLastWrite.FieldName = "LastWrite";
            this.colLastWrite.Name = "colLastWrite";
            this.colLastWrite.Visible = true;
            this.colLastWrite.VisibleIndex = 20;
            this.colLastWrite.Width = 115;
            this.colPrimaryKey.Caption = "PK";
            this.colPrimaryKey.FieldName = "PrimaryKey";
            this.colPrimaryKey.Name = "colPrimaryKey";
            this.colPrimaryKey.Visible = true;
            this.colPrimaryKey.VisibleIndex = 21;
            this.colPrimaryKey.Width = 40;
            this.colUnique.Caption = "Unique";
            this.colUnique.FieldName = "Unique";
            this.colUnique.Name = "colUnique";
            this.colUnique.Visible = true;
            this.colUnique.VisibleIndex = 22;
            this.colUnique.Width = 50;
            this.colDisabled.Caption = "Disabled";
            this.colDisabled.FieldName = "Disabled";
            this.colDisabled.Name = "colDisabled";
            this.colDisabled.Visible = true;
            this.colDisabled.VisibleIndex = 23;
            this.colDisabled.Width = 60;
            this.colFilter.Caption = "Filter";
            this.colFilter.FieldName = "Filter";
            this.colFilter.Name = "colFilter";
            this.colFilter.Visible = true;
            this.colFilter.VisibleIndex = 27;
            this.colFilter.Width = 180;
            this.colTotalSize.AppearanceCell.Options.UseTextOptions = true;
            this.colTotalSize.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colTotalSize.Caption = "Total size";
            this.colTotalSize.FieldName = "TotalSizeKb";
            this.colTotalSize.Name = "colTotalSize";
            this.colTotalSize.Visible = true;
            this.colTotalSize.VisibleIndex = 0;
            this.colTotalSize.Width = 85;
            this.colUnused.Caption = "Unused";
            this.colUnused.FieldName = "Unused";
            this.colUnused.Name = "colUnused";
            this.colUnused.Visible = true;
            this.colUnused.VisibleIndex = 24;
            this.colUnused.Width = 55;
            this.colDuplicated.Caption = "Duplicated";
            this.colDuplicated.FieldName = "Duplicated";
            this.colDuplicated.Name = "colDuplicated";
            this.colDuplicated.Visible = true;
            this.colDuplicated.VisibleIndex = 25;
            this.colDuplicated.Width = 70;
            this.colOverlapping.Caption = "Overlapping";
            this.colOverlapping.FieldName = "Overlapping";
            this.colOverlapping.Name = "colOverlapping";
            this.colOverlapping.Visible = true;
            this.colOverlapping.VisibleIndex = 26;
            this.colOverlapping.Width = 75;
            this.colPlanUsed.Caption = "In use";
            this.colPlanUsed.FieldName = "PlanUsed";
            this.colPlanUsed.Name = "colPlanUsed";
            this.colPlanUsed.Visible = true;
            this.colPlanUsed.VisibleIndex = 9;
            this.colPlanUsed.Width = 55;
            this.colSharePercent.AppearanceCell.Options.UseTextOptions = true;
            this.colSharePercent.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colSharePercent.Caption = "Share %";
            this.colSharePercent.DisplayFormat.FormatString = "0.0";
            this.colSharePercent.DisplayFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
            this.colSharePercent.FieldName = "SharePercent";
            this.colSharePercent.Name = "colSharePercent";
            this.colSharePercent.Visible = true;
            this.colSharePercent.VisibleIndex = 1;
            this.colSharePercent.Width = 65;
            // 
            // IndexesGrid
            // 
            this.Controls.Add(this._grid);
            this.Name = "IndexesGrid";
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
        private DevExpress.XtraGrid.Columns.GridColumn colType;
        private DevExpress.XtraGrid.Columns.GridColumn colColumns;
        private DevExpress.XtraGrid.Columns.GridColumn colIncludes;
        private DevExpress.XtraGrid.Columns.GridColumn colSize;
        private DevExpress.XtraGrid.Columns.GridColumn colUncompressed;
        private DevExpress.XtraGrid.Columns.GridColumn colUnusedKb;
        private DevExpress.XtraGrid.Columns.GridColumn colRows;
        private DevExpress.XtraGrid.Columns.GridColumn colPartitions;
        private DevExpress.XtraGrid.Columns.GridColumn colSeeks;
        private DevExpress.XtraGrid.Columns.GridColumn colScans;
        private DevExpress.XtraGrid.Columns.GridColumn colLookups;
        private DevExpress.XtraGrid.Columns.GridColumn colUpdates;
        private DevExpress.XtraGrid.Columns.GridColumn colLastRead;
        private DevExpress.XtraGrid.Columns.GridColumn colLastWrite;
        private DevExpress.XtraGrid.Columns.GridColumn colPrimaryKey;
        private DevExpress.XtraGrid.Columns.GridColumn colUnique;
        private DevExpress.XtraGrid.Columns.GridColumn colDisabled;
        private DevExpress.XtraGrid.Columns.GridColumn colFilter;
        private DevExpress.XtraGrid.Columns.GridColumn colTotalSize;
        private DevExpress.XtraGrid.Columns.GridColumn colUnused;
        private DevExpress.XtraGrid.Columns.GridColumn colDuplicated;
        private DevExpress.XtraGrid.Columns.GridColumn colOverlapping;
        private DevExpress.XtraGrid.Columns.GridColumn colPlanUsed;
        private DevExpress.XtraGrid.Columns.GridColumn colSharePercent;
    }
}
