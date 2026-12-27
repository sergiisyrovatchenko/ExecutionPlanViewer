namespace ExecutionPlan.Viewer
{
    partial class StatsGrid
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
            this.colStatistics = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colInUse = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colModifications = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colSamplingPercent = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colLastUpdate = new DevExpress.XtraGrid.Columns.GridColumn();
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
            this.colStatistics,
            this.colSamplingPercent,
            this.colInUse,
            this.colModifications,
            this.colLastUpdate});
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
            new DevExpress.XtraGrid.Columns.GridColumnSortInfo(this.colObject, DevExpress.Data.ColumnSortOrder.Ascending),
            new DevExpress.XtraGrid.Columns.GridColumnSortInfo(this.colStatistics, DevExpress.Data.ColumnSortOrder.Ascending)});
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
            // colStatistics
            // 
            this.colStatistics.Caption = "Statistics";
            this.colStatistics.FieldName = "Statistics";
            this.colStatistics.Name = "colStatistics";
            this.colStatistics.Visible = true;
            this.colStatistics.VisibleIndex = 3;
            this.colStatistics.Width = 300;
            // 
            // colInUse
            // 
            this.colInUse.Caption = "In use";
            this.colInUse.FieldName = "InUse";
            this.colInUse.Name = "colInUse";
            this.colInUse.ToolTip = "An operator of the plan works on the index of this name (database.object.statistics = database.object.index)";
            this.colInUse.Visible = true;
            this.colInUse.VisibleIndex = 5;
            this.colInUse.Width = 60;
            // 
            // colModifications
            // 
            this.colModifications.AppearanceCell.Options.UseTextOptions = true;
            this.colModifications.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colModifications.Caption = "Modifications";
            this.colModifications.DisplayFormat.FormatString = "#,0";
            this.colModifications.DisplayFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
            this.colModifications.FieldName = "Modifications";
            this.colModifications.Name = "colModifications";
            this.colModifications.Visible = true;
            this.colModifications.VisibleIndex = 6;
            this.colModifications.Width = 110;
            // 
            // colSamplingPercent
            // 
            this.colSamplingPercent.AppearanceCell.Options.UseTextOptions = true;
            this.colSamplingPercent.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colSamplingPercent.Caption = "Sampling %";
            this.colSamplingPercent.DisplayFormat.FormatString = "0.##";
            this.colSamplingPercent.DisplayFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
            this.colSamplingPercent.FieldName = "SamplingPercent";
            this.colSamplingPercent.Name = "colSamplingPercent";
            this.colSamplingPercent.Visible = true;
            this.colSamplingPercent.VisibleIndex = 4;
            this.colSamplingPercent.Width = 90;
            // 
            // colLastUpdate
            // 
            this.colLastUpdate.AppearanceCell.Options.UseTextOptions = true;
            this.colLastUpdate.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colLastUpdate.Caption = "Last update";
            this.colLastUpdate.DisplayFormat.FormatString = "yyyy-MM-dd HH:mm:ss";
            this.colLastUpdate.DisplayFormat.FormatType = DevExpress.Utils.FormatType.DateTime;
            this.colLastUpdate.FieldName = "LastUpdate";
            this.colLastUpdate.Name = "colLastUpdate";
            this.colLastUpdate.Visible = true;
            this.colLastUpdate.VisibleIndex = 7;
            this.colLastUpdate.Width = 150;
            // 
            // StatsGrid
            // 
            this.Controls.Add(this._grid);
            this.Name = "StatsGrid";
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
        private DevExpress.XtraGrid.Columns.GridColumn colStatistics;
        private DevExpress.XtraGrid.Columns.GridColumn colInUse;
        private DevExpress.XtraGrid.Columns.GridColumn colModifications;
        private DevExpress.XtraGrid.Columns.GridColumn colSamplingPercent;
        private DevExpress.XtraGrid.Columns.GridColumn colLastUpdate;
    }
}
