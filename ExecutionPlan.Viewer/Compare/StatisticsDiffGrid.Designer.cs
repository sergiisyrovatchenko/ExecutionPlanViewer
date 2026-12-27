namespace ExecutionPlan.Viewer
{
    partial class StatisticsDiffGrid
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
            this.colChange = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colSchema = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colObject = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colStatistics = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colSamplingPercentA = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colSamplingPercentB = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colInUseA = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colInUseB = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colModificationsA = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colModificationsB = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colLastUpdateA = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colLastUpdateB = new DevExpress.XtraGrid.Columns.GridColumn();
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
            this.colChange,
            this.colSchema,
            this.colObject,
            this.colStatistics,
            this.colSamplingPercentA,
            this.colSamplingPercentB,
            this.colInUseA,
            this.colInUseB,
            this.colModificationsA,
            this.colModificationsB,
            this.colLastUpdateA,
            this.colLastUpdateB});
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
            // 
            // colChange
            // 
            this.colChange.Caption = "Change";
            this.colChange.FieldName = "Change";
            this.colChange.Name = "colChange";
            this.colChange.Visible = true;
            this.colChange.VisibleIndex = 0;
            this.colChange.Width = 60;
            // 
            // colSchema
            // 
            this.colSchema.Caption = "Schema";
            this.colSchema.FieldName = "Schema";
            this.colSchema.Name = "colSchema";
            this.colSchema.Visible = true;
            this.colSchema.VisibleIndex = 1;
            this.colSchema.Width = 90;
            // 
            // colObject
            // 
            this.colObject.Caption = "Object";
            this.colObject.FieldName = "Object";
            this.colObject.Name = "colObject";
            this.colObject.Visible = true;
            this.colObject.VisibleIndex = 2;
            this.colObject.Width = 150;
            // 
            // colStatistics
            // 
            this.colStatistics.Caption = "Statistics";
            this.colStatistics.FieldName = "Statistics";
            this.colStatistics.Name = "colStatistics";
            this.colStatistics.Visible = true;
            this.colStatistics.VisibleIndex = 3;
            this.colStatistics.Width = 210;
            // 
            // colSamplingPercentA
            // 
            this.colSamplingPercentA.AppearanceCell.Options.UseTextOptions = true;
            this.colSamplingPercentA.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colSamplingPercentA.Caption = "Sampling % B";
            this.colSamplingPercentA.DisplayFormat.FormatString = "0.##";
            this.colSamplingPercentA.DisplayFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
            this.colSamplingPercentA.FieldName = "SamplingPercentA";
            this.colSamplingPercentA.Name = "colSamplingPercentA";
            this.colSamplingPercentA.Visible = true;
            this.colSamplingPercentA.VisibleIndex = 4;
            this.colSamplingPercentA.Width = 90;
            // 
            // colSamplingPercentB
            // 
            this.colSamplingPercentB.AppearanceCell.Options.UseTextOptions = true;
            this.colSamplingPercentB.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colSamplingPercentB.Caption = "Sampling % A";
            this.colSamplingPercentB.DisplayFormat.FormatString = "0.##";
            this.colSamplingPercentB.DisplayFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
            this.colSamplingPercentB.FieldName = "SamplingPercentB";
            this.colSamplingPercentB.Name = "colSamplingPercentB";
            this.colSamplingPercentB.Visible = true;
            this.colSamplingPercentB.VisibleIndex = 5;
            this.colSamplingPercentB.Width = 90;
            // 
            // colInUseA
            // 
            this.colInUseA.Caption = "In use B";
            this.colInUseA.FieldName = "InUseA";
            this.colInUseA.Name = "colInUseA";
            this.colInUseA.ToolTip = "An operator of B works on the index of this name (database.object.statistics = database.object.index)";
            this.colInUseA.Visible = true;
            this.colInUseA.VisibleIndex = 6;
            this.colInUseA.Width = 65;
            // 
            // colInUseB
            // 
            this.colInUseB.Caption = "In use A";
            this.colInUseB.FieldName = "InUseB";
            this.colInUseB.Name = "colInUseB";
            this.colInUseB.ToolTip = "An operator of A works on the index of this name (database.object.statistics = database.object.index)";
            this.colInUseB.Visible = true;
            this.colInUseB.VisibleIndex = 7;
            this.colInUseB.Width = 65;
            // 
            // colModificationsA
            // 
            this.colModificationsA.AppearanceCell.Options.UseTextOptions = true;
            this.colModificationsA.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colModificationsA.Caption = "Modifications B";
            this.colModificationsA.DisplayFormat.FormatString = "#,0";
            this.colModificationsA.DisplayFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
            this.colModificationsA.FieldName = "ModificationsA";
            this.colModificationsA.Name = "colModificationsA";
            this.colModificationsA.Visible = true;
            this.colModificationsA.VisibleIndex = 8;
            this.colModificationsA.Width = 100;
            // 
            // colModificationsB
            // 
            this.colModificationsB.AppearanceCell.Options.UseTextOptions = true;
            this.colModificationsB.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colModificationsB.Caption = "Modifications A";
            this.colModificationsB.DisplayFormat.FormatString = "#,0";
            this.colModificationsB.DisplayFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
            this.colModificationsB.FieldName = "ModificationsB";
            this.colModificationsB.Name = "colModificationsB";
            this.colModificationsB.Visible = true;
            this.colModificationsB.VisibleIndex = 9;
            this.colModificationsB.Width = 100;
            // 
            // colLastUpdateA
            // 
            this.colLastUpdateA.AppearanceCell.Options.UseTextOptions = true;
            this.colLastUpdateA.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colLastUpdateA.Caption = "Last update B";
            this.colLastUpdateA.DisplayFormat.FormatString = "yyyy-MM-dd HH:mm:ss";
            this.colLastUpdateA.DisplayFormat.FormatType = DevExpress.Utils.FormatType.DateTime;
            this.colLastUpdateA.FieldName = "LastUpdateA";
            this.colLastUpdateA.Name = "colLastUpdateA";
            this.colLastUpdateA.Visible = true;
            this.colLastUpdateA.VisibleIndex = 10;
            this.colLastUpdateA.Width = 125;
            // 
            // colLastUpdateB
            // 
            this.colLastUpdateB.AppearanceCell.Options.UseTextOptions = true;
            this.colLastUpdateB.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colLastUpdateB.Caption = "Last update A";
            this.colLastUpdateB.DisplayFormat.FormatString = "yyyy-MM-dd HH:mm:ss";
            this.colLastUpdateB.DisplayFormat.FormatType = DevExpress.Utils.FormatType.DateTime;
            this.colLastUpdateB.FieldName = "LastUpdateB";
            this.colLastUpdateB.Name = "colLastUpdateB";
            this.colLastUpdateB.Visible = true;
            this.colLastUpdateB.VisibleIndex = 11;
            this.colLastUpdateB.Width = 125;
            // 
            // StatisticsDiffGrid
            // 
            this.Controls.Add(this._grid);
            this.Name = "StatisticsDiffGrid";
            this.Padding = new System.Windows.Forms.Padding(1);
            this.Size = new System.Drawing.Size(900, 300);
            ((System.ComponentModel.ISupportInitialize)(this._grid)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this._view)).EndInit();
            this.ResumeLayout(false);

        }

        #endregion

        private DevExpress.XtraGrid.GridControl _grid;
        private DevExpress.XtraGrid.Views.Grid.GridView _view;
        private DevExpress.XtraGrid.Columns.GridColumn colChange;
        private DevExpress.XtraGrid.Columns.GridColumn colSchema;
        private DevExpress.XtraGrid.Columns.GridColumn colObject;
        private DevExpress.XtraGrid.Columns.GridColumn colStatistics;
        private DevExpress.XtraGrid.Columns.GridColumn colSamplingPercentA;
        private DevExpress.XtraGrid.Columns.GridColumn colSamplingPercentB;
        private DevExpress.XtraGrid.Columns.GridColumn colInUseA;
        private DevExpress.XtraGrid.Columns.GridColumn colInUseB;
        private DevExpress.XtraGrid.Columns.GridColumn colModificationsA;
        private DevExpress.XtraGrid.Columns.GridColumn colModificationsB;
        private DevExpress.XtraGrid.Columns.GridColumn colLastUpdateA;
        private DevExpress.XtraGrid.Columns.GridColumn colLastUpdateB;
    }
}
