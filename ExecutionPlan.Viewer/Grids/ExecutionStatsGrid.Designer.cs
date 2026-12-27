namespace ExecutionPlan.Viewer
{
    partial class ExecutionStatsGrid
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
            this.colLastExecution = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colCached = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colDatabase = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colName = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colText = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colPlans = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colExecutions = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colTotalElapsed = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colAvgElapsed = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colMinElapsed = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colMaxElapsed = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colLastElapsed = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colTotalCpu = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colAvgCpu = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colMinCpu = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colMaxCpu = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colLastCpu = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colTotalReads = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colAvgReads = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colMinReads = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colMaxReads = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colLastReads = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colTotalWrites = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colAvgWrites = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colMaxWrites = new DevExpress.XtraGrid.Columns.GridColumn();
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
            this.colLastExecution,
            this.colCached,
            this.colDatabase,
            this.colName,
            this.colText,
            this.colPlans,
            this.colExecutions,
            this.colTotalElapsed,
            this.colAvgElapsed,
            this.colMinElapsed,
            this.colMaxElapsed,
            this.colLastElapsed,
            this.colTotalCpu,
            this.colAvgCpu,
            this.colMinCpu,
            this.colMaxCpu,
            this.colLastCpu,
            this.colTotalReads,
            this.colAvgReads,
            this.colMinReads,
            this.colMaxReads,
            this.colLastReads,
            this.colTotalWrites,
            this.colAvgWrites,
            this.colMaxWrites});
            this._view.FocusRectStyle = DevExpress.XtraGrid.Views.Grid.DrawFocusRectStyle.None;
            this._view.GridControl = this._grid;
            this._view.Name = "_view";
            this._view.OptionsBehavior.AutoPopulateColumns = false;
            this._view.OptionsBehavior.Editable = false;
            this._view.OptionsBehavior.ReadOnly = true;
            this._view.OptionsCustomization.AllowGroup = false;
            this._view.OptionsCustomization.UseAdvancedCustomizationForm = DevExpress.Utils.DefaultBoolean.True;
            this._view.OptionsFind.AllowFindPanel = false;
            this._view.OptionsHint.ShowCellHints = false;
            this._view.OptionsMenu.ShowAutoFilterRowItem = false;
            this._view.OptionsMenu.EnableGroupPanelMenu = false;
            this._view.OptionsSelection.EnableAppearanceFocusedCell = false;
            this._view.OptionsView.ColumnAutoWidth = false;
            this._view.OptionsView.ShowFilterPanelMode = DevExpress.XtraGrid.Views.Base.ShowFilterPanelMode.Never;
            this._view.OptionsView.ShowGroupPanel = false;
            this._view.OptionsView.ShowIndicator = false;
            // 
            // colLastExecution
            // 
            this.colLastExecution.AppearanceCell.Options.UseTextOptions = true;
            this.colLastExecution.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Center;
            this.colLastExecution.Caption = "Last run";
            this.colLastExecution.DisplayFormat.FormatString = "yyyy-MM-dd HH:mm:ss.fff";
            this.colLastExecution.DisplayFormat.FormatType = DevExpress.Utils.FormatType.DateTime;
            this.colLastExecution.FieldName = "LastExecution";
            this.colLastExecution.Name = "colLastExecution";
            this.colLastExecution.Visible = true;
            this.colLastExecution.VisibleIndex = 0;
            this.colLastExecution.Width = 145;
            // 
            // colCached
            // 
            this.colCached.AppearanceCell.Options.UseTextOptions = true;
            this.colCached.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Center;
            this.colCached.Caption = "Cached";
            this.colCached.DisplayFormat.FormatString = "yyyy-MM-dd HH:mm:ss";
            this.colCached.DisplayFormat.FormatType = DevExpress.Utils.FormatType.DateTime;
            this.colCached.FieldName = "Cached";
            this.colCached.Name = "colCached";
            this.colCached.Visible = true;
            this.colCached.VisibleIndex = 1;
            this.colCached.Width = 120;
            // 
            // colDatabase
            // 
            this.colDatabase.Caption = "Database";
            this.colDatabase.FieldName = "Database";
            this.colDatabase.Name = "colDatabase";
            this.colDatabase.Visible = true;
            this.colDatabase.VisibleIndex = 3;
            this.colDatabase.Width = 110;
            // 
            // colName
            // 
            this.colName.Caption = "Procedure";
            this.colName.FieldName = "Name";
            this.colName.Name = "colName";
            this.colName.Visible = true;
            this.colName.VisibleIndex = 4;
            this.colName.Width = 200;
            // 
            // colText
            // 
            this.colText.Caption = "Statement";
            this.colText.FieldName = "Text";
            this.colText.Name = "colText";
            this.colText.OptionsFilter.FilterPopupMode = DevExpress.XtraGrid.Columns.FilterPopupMode.Excel;
            this.colText.Visible = true;
            this.colText.VisibleIndex = 5;
            this.colText.Width = 320;
            // 
            // colPlans
            // 
            this.colPlans.AppearanceCell.Options.UseTextOptions = true;
            this.colPlans.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colPlans.Caption = "Plans";
            this.colPlans.DisplayFormat.FormatString = "#,0";
            this.colPlans.DisplayFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
            this.colPlans.FieldName = "Plans";
            this.colPlans.Name = "colPlans";
            this.colPlans.Visible = true;
            this.colPlans.VisibleIndex = 2;
            this.colPlans.Width = 50;
            // 
            // colExecutions
            // 
            this.colExecutions.AppearanceCell.Options.UseTextOptions = true;
            this.colExecutions.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colExecutions.Caption = "Execs";
            this.colExecutions.DisplayFormat.FormatString = "#,0";
            this.colExecutions.DisplayFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
            this.colExecutions.FieldName = "Executions";
            this.colExecutions.Visible = true;
            this.colExecutions.VisibleIndex = 6;
            this.colExecutions.Width = 75;
            // 
            // colTotalElapsed
            // 
            this.colTotalElapsed.AppearanceCell.Options.UseTextOptions = true;
            this.colTotalElapsed.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colTotalElapsed.Caption = "Total";
            this.colTotalElapsed.FieldName = "TotalElapsed";
            this.colTotalElapsed.Name = "colTotalElapsed";
            this.colTotalElapsed.Visible = true;
            this.colTotalElapsed.VisibleIndex = 7;
            this.colTotalElapsed.Width = 80;
            // 
            // colAvgElapsed
            // 
            this.colAvgElapsed.AppearanceCell.Options.UseTextOptions = true;
            this.colAvgElapsed.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colAvgElapsed.Caption = "Avg";
            this.colAvgElapsed.FieldName = "AvgElapsed";
            this.colAvgElapsed.Name = "colAvgElapsed";
            this.colAvgElapsed.Visible = true;
            this.colAvgElapsed.VisibleIndex = 8;
            this.colAvgElapsed.Width = 80;
            // 
            // colMinElapsed
            // 
            this.colMinElapsed.AppearanceCell.Options.UseTextOptions = true;
            this.colMinElapsed.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colMinElapsed.Caption = "Min";
            this.colMinElapsed.FieldName = "MinElapsed";
            this.colMinElapsed.Name = "colMinElapsed";
            this.colMinElapsed.Visible = true;
            this.colMinElapsed.VisibleIndex = 9;
            this.colMinElapsed.Width = 80;
            // 
            // colMaxElapsed
            // 
            this.colMaxElapsed.AppearanceCell.Options.UseTextOptions = true;
            this.colMaxElapsed.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colMaxElapsed.Caption = "Max";
            this.colMaxElapsed.FieldName = "MaxElapsed";
            this.colMaxElapsed.Name = "colMaxElapsed";
            this.colMaxElapsed.Visible = true;
            this.colMaxElapsed.VisibleIndex = 10;
            this.colMaxElapsed.Width = 80;
            // 
            // colLastElapsed
            // 
            this.colLastElapsed.AppearanceCell.Options.UseTextOptions = true;
            this.colLastElapsed.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colLastElapsed.Caption = "Last";
            this.colLastElapsed.FieldName = "LastElapsed";
            this.colLastElapsed.Name = "colLastElapsed";
            this.colLastElapsed.Visible = true;
            this.colLastElapsed.VisibleIndex = 11;
            this.colLastElapsed.Width = 80;
            // 
            // colTotalCpu
            // 
            this.colTotalCpu.AppearanceCell.Options.UseTextOptions = true;
            this.colTotalCpu.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colTotalCpu.Caption = "Total";
            this.colTotalCpu.FieldName = "TotalCpu";
            this.colTotalCpu.Name = "colTotalCpu";
            this.colTotalCpu.Visible = true;
            this.colTotalCpu.VisibleIndex = 12;
            this.colTotalCpu.Width = 80;
            // 
            // colAvgCpu
            // 
            this.colAvgCpu.AppearanceCell.Options.UseTextOptions = true;
            this.colAvgCpu.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colAvgCpu.Caption = "Avg";
            this.colAvgCpu.FieldName = "AvgCpu";
            this.colAvgCpu.Name = "colAvgCpu";
            this.colAvgCpu.Visible = true;
            this.colAvgCpu.VisibleIndex = 13;
            this.colAvgCpu.Width = 80;
            // 
            // colMinCpu
            // 
            this.colMinCpu.AppearanceCell.Options.UseTextOptions = true;
            this.colMinCpu.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colMinCpu.Caption = "Min";
            this.colMinCpu.FieldName = "MinCpu";
            this.colMinCpu.Name = "colMinCpu";
            this.colMinCpu.Visible = true;
            this.colMinCpu.VisibleIndex = 14;
            this.colMinCpu.Width = 80;
            // 
            // colMaxCpu
            // 
            this.colMaxCpu.AppearanceCell.Options.UseTextOptions = true;
            this.colMaxCpu.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colMaxCpu.Caption = "Max";
            this.colMaxCpu.FieldName = "MaxCpu";
            this.colMaxCpu.Name = "colMaxCpu";
            this.colMaxCpu.Visible = true;
            this.colMaxCpu.VisibleIndex = 15;
            this.colMaxCpu.Width = 80;
            // 
            // colLastCpu
            // 
            this.colLastCpu.AppearanceCell.Options.UseTextOptions = true;
            this.colLastCpu.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colLastCpu.Caption = "Last";
            this.colLastCpu.FieldName = "LastCpu";
            this.colLastCpu.Name = "colLastCpu";
            this.colLastCpu.Visible = true;
            this.colLastCpu.VisibleIndex = 16;
            this.colLastCpu.Width = 80;
            // 
            // colTotalReads
            // 
            this.colTotalReads.AppearanceCell.Options.UseTextOptions = true;
            this.colTotalReads.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colTotalReads.Caption = "Total";
            this.colTotalReads.DisplayFormat.FormatString = "#,0";
            this.colTotalReads.DisplayFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
            this.colTotalReads.FieldName = "TotalReads";
            this.colTotalReads.Name = "colTotalReads";
            this.colTotalReads.Visible = true;
            this.colTotalReads.VisibleIndex = 17;
            this.colTotalReads.Width = 80;
            // 
            // colAvgReads
            // 
            this.colAvgReads.AppearanceCell.Options.UseTextOptions = true;
            this.colAvgReads.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colAvgReads.Caption = "Avg";
            this.colAvgReads.DisplayFormat.FormatString = "#,0";
            this.colAvgReads.DisplayFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
            this.colAvgReads.FieldName = "AvgReads";
            this.colAvgReads.Name = "colAvgReads";
            this.colAvgReads.Visible = true;
            this.colAvgReads.VisibleIndex = 18;
            this.colAvgReads.Width = 80;
            // 
            // colMinReads
            // 
            this.colMinReads.AppearanceCell.Options.UseTextOptions = true;
            this.colMinReads.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colMinReads.Caption = "Min";
            this.colMinReads.DisplayFormat.FormatString = "#,0";
            this.colMinReads.DisplayFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
            this.colMinReads.FieldName = "MinReads";
            this.colMinReads.Name = "colMinReads";
            this.colMinReads.Visible = true;
            this.colMinReads.VisibleIndex = 19;
            this.colMinReads.Width = 80;
            // 
            // colMaxReads
            // 
            this.colMaxReads.AppearanceCell.Options.UseTextOptions = true;
            this.colMaxReads.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colMaxReads.Caption = "Max";
            this.colMaxReads.DisplayFormat.FormatString = "#,0";
            this.colMaxReads.DisplayFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
            this.colMaxReads.FieldName = "MaxReads";
            this.colMaxReads.Name = "colMaxReads";
            this.colMaxReads.Visible = true;
            this.colMaxReads.VisibleIndex = 20;
            this.colMaxReads.Width = 80;
            // 
            // colLastReads
            // 
            this.colLastReads.AppearanceCell.Options.UseTextOptions = true;
            this.colLastReads.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colLastReads.Caption = "Last";
            this.colLastReads.DisplayFormat.FormatString = "#,0";
            this.colLastReads.DisplayFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
            this.colLastReads.FieldName = "LastReads";
            this.colLastReads.Name = "colLastReads";
            this.colLastReads.Visible = true;
            this.colLastReads.VisibleIndex = 21;
            this.colLastReads.Width = 80;
            // 
            // colTotalWrites
            // 
            this.colTotalWrites.AppearanceCell.Options.UseTextOptions = true;
            this.colTotalWrites.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colTotalWrites.Caption = "Total";
            this.colTotalWrites.DisplayFormat.FormatString = "#,0";
            this.colTotalWrites.DisplayFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
            this.colTotalWrites.FieldName = "TotalWrites";
            this.colTotalWrites.Name = "colTotalWrites";
            this.colTotalWrites.Visible = true;
            this.colTotalWrites.VisibleIndex = 22;
            this.colTotalWrites.Width = 80;
            // 
            // colAvgWrites
            // 
            this.colAvgWrites.AppearanceCell.Options.UseTextOptions = true;
            this.colAvgWrites.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colAvgWrites.Caption = "Avg";
            this.colAvgWrites.DisplayFormat.FormatString = "#,0";
            this.colAvgWrites.DisplayFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
            this.colAvgWrites.FieldName = "AvgWrites";
            this.colAvgWrites.Name = "colAvgWrites";
            this.colAvgWrites.Visible = true;
            this.colAvgWrites.VisibleIndex = 23;
            this.colAvgWrites.Width = 80;
            // 
            // colMaxWrites
            // 
            this.colMaxWrites.AppearanceCell.Options.UseTextOptions = true;
            this.colMaxWrites.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colMaxWrites.Caption = "Max";
            this.colMaxWrites.DisplayFormat.FormatString = "#,0";
            this.colMaxWrites.DisplayFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
            this.colMaxWrites.FieldName = "MaxWrites";
            this.colMaxWrites.Name = "colMaxWrites";
            this.colMaxWrites.Visible = true;
            this.colMaxWrites.VisibleIndex = 24;
            this.colMaxWrites.Width = 80;
            // 
            // ExecutionStatsGrid
            // 
            this.Controls.Add(this._grid);
            this.Name = "ExecutionStatsGrid";
            this.Padding = new System.Windows.Forms.Padding(1);
            this.Size = new System.Drawing.Size(900, 300);
            ((System.ComponentModel.ISupportInitialize)(this._grid)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this._view)).EndInit();
            this.ResumeLayout(false);

        }

        #endregion

        private DevExpress.XtraGrid.GridControl _grid;
        private DevExpress.XtraGrid.Views.Grid.GridView _view;
        private DevExpress.XtraGrid.Columns.GridColumn colLastExecution;
        private DevExpress.XtraGrid.Columns.GridColumn colCached;
        private DevExpress.XtraGrid.Columns.GridColumn colDatabase;
        private DevExpress.XtraGrid.Columns.GridColumn colName;
        private DevExpress.XtraGrid.Columns.GridColumn colText;
        private DevExpress.XtraGrid.Columns.GridColumn colPlans;
        private DevExpress.XtraGrid.Columns.GridColumn colExecutions;
        private DevExpress.XtraGrid.Columns.GridColumn colTotalElapsed;
        private DevExpress.XtraGrid.Columns.GridColumn colAvgElapsed;
        private DevExpress.XtraGrid.Columns.GridColumn colMinElapsed;
        private DevExpress.XtraGrid.Columns.GridColumn colMaxElapsed;
        private DevExpress.XtraGrid.Columns.GridColumn colLastElapsed;
        private DevExpress.XtraGrid.Columns.GridColumn colTotalCpu;
        private DevExpress.XtraGrid.Columns.GridColumn colAvgCpu;
        private DevExpress.XtraGrid.Columns.GridColumn colMinCpu;
        private DevExpress.XtraGrid.Columns.GridColumn colMaxCpu;
        private DevExpress.XtraGrid.Columns.GridColumn colLastCpu;
        private DevExpress.XtraGrid.Columns.GridColumn colTotalReads;
        private DevExpress.XtraGrid.Columns.GridColumn colAvgReads;
        private DevExpress.XtraGrid.Columns.GridColumn colMinReads;
        private DevExpress.XtraGrid.Columns.GridColumn colMaxReads;
        private DevExpress.XtraGrid.Columns.GridColumn colLastReads;
        private DevExpress.XtraGrid.Columns.GridColumn colTotalWrites;
        private DevExpress.XtraGrid.Columns.GridColumn colAvgWrites;
        private DevExpress.XtraGrid.Columns.GridColumn colMaxWrites;
    }
}
