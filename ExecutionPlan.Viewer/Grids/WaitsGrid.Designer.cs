namespace ExecutionPlan.Viewer
{
    partial class WaitsGrid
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
            this.colWaitType = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colWaitMs = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colSharePercent = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colCount = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colAvgMs = new DevExpress.XtraGrid.Columns.GridColumn();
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
            this.colWaitType,
            this.colWaitMs,
            this.colSharePercent,
            this.colCount,
            this.colAvgMs});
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
            new DevExpress.XtraGrid.Columns.GridColumnSortInfo(this.colWaitMs, DevExpress.Data.ColumnSortOrder.Descending)});
            // 
            // colWaitType
            // 
            this.colWaitType.Caption = "Wait type";
            this.colWaitType.FieldName = "WaitType";
            this.colWaitType.Name = "colWaitType";
            this.colWaitType.Visible = true;
            this.colWaitType.VisibleIndex = 0;
            this.colWaitType.Width = 240;
            // 
            // colWaitMs
            // 
            this.colWaitMs.AppearanceCell.Options.UseTextOptions = true;
            this.colWaitMs.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colWaitMs.Caption = "Wait";
            this.colWaitMs.FieldName = "WaitMs";
            this.colWaitMs.Name = "colWaitMs";
            this.colWaitMs.Visible = true;
            this.colWaitMs.VisibleIndex = 1;
            this.colWaitMs.Width = 95;
            // 
            // colSharePercent
            // 
            this.colSharePercent.AppearanceCell.Options.UseTextOptions = true;
            this.colSharePercent.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colSharePercent.Caption = "Share %";
            this.colSharePercent.DisplayFormat.FormatString = "0.0";
            this.colSharePercent.DisplayFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
            this.colSharePercent.FieldName = "SharePercent";
            this.colSharePercent.Name = "colSharePercent";
            this.colSharePercent.Visible = true;
            this.colSharePercent.VisibleIndex = 2;
            this.colSharePercent.Width = 70;
            // 
            // colCount
            // 
            this.colCount.AppearanceCell.Options.UseTextOptions = true;
            this.colCount.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colCount.Caption = "Count";
            this.colCount.DisplayFormat.FormatString = "#,0";
            this.colCount.DisplayFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
            this.colCount.FieldName = "Count";
            this.colCount.Name = "colCount";
            this.colCount.Visible = true;
            this.colCount.VisibleIndex = 3;
            this.colCount.Width = 90;
            // 
            // colAvgMs
            // 
            this.colAvgMs.AppearanceCell.Options.UseTextOptions = true;
            this.colAvgMs.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colAvgMs.Caption = "Avg wait";
            this.colAvgMs.FieldName = "AvgMs";
            this.colAvgMs.Name = "colAvgMs";
            this.colAvgMs.Visible = true;
            this.colAvgMs.VisibleIndex = 4;
            this.colAvgMs.Width = 80;
            // 
            // WaitsGrid
            // 
            this.Controls.Add(this._grid);
            this.Name = "WaitsGrid";
            this.Padding = new System.Windows.Forms.Padding(1);
            this.Size = new System.Drawing.Size(900, 300);
            ((System.ComponentModel.ISupportInitialize)(this._grid)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this._view)).EndInit();
            this.ResumeLayout(false);

        }

        #endregion

        private DevExpress.XtraGrid.GridControl _grid;
        private DevExpress.XtraGrid.Views.Grid.GridView _view;
        private DevExpress.XtraGrid.Columns.GridColumn colWaitType;
        private DevExpress.XtraGrid.Columns.GridColumn colWaitMs;
        private DevExpress.XtraGrid.Columns.GridColumn colSharePercent;
        private DevExpress.XtraGrid.Columns.GridColumn colCount;
        private DevExpress.XtraGrid.Columns.GridColumn colAvgMs;
    }
}
