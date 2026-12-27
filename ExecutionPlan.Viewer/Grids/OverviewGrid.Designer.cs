namespace ExecutionPlan.Viewer
{
    partial class OverviewGrid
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
            this.colClose = new DevExpress.XtraGrid.Columns.GridColumn();
            this._closeEdit = new DevExpress.XtraEditors.Repository.RepositoryItemButtonEdit();
            this._actualEdit = new DevExpress.XtraEditors.Repository.RepositoryItemTextEdit();
            this._estimatedEdit = new DevExpress.XtraEditors.Repository.RepositoryItemTextEdit();
            this.colPlan = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colStatements = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colOperators = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colTotalCost = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colWarnings = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colMissingIndexes = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colDurationMs = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colCpuMs = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colWaitMs = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colTopWait = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colCompileMs = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colUdfMs = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colLogicalReads = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colPlanKb = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colGrantedKb = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colVersion = new DevExpress.XtraGrid.Columns.GridColumn();
            ((System.ComponentModel.ISupportInitialize)(this._grid)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this._view)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this._closeEdit)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this._actualEdit)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this._estimatedEdit)).BeginInit();
            this.SuspendLayout();
            // 
            // _grid
            // 
            this._grid.Dock = System.Windows.Forms.DockStyle.Fill;
            this._grid.Location = new System.Drawing.Point(1, 1);
            this._grid.MainView = this._view;
            this._grid.Name = "_grid";
            this._grid.RepositoryItems.AddRange(new DevExpress.XtraEditors.Repository.RepositoryItem[] {
            this._closeEdit,
            this._actualEdit,
            this._estimatedEdit});
            this._grid.Size = new System.Drawing.Size(898, 298);
            this._grid.TabIndex = 0;
            this._grid.ViewCollection.AddRange(new DevExpress.XtraGrid.Views.Base.BaseView[] {
            this._view});
            this._grid.KeyDown += new System.Windows.Forms.KeyEventHandler(this.OnGridKeyDown);
            // 
            // _view
            // 
            this._view.Columns.AddRange(new DevExpress.XtraGrid.Columns.GridColumn[] {
            this.colClose,
            this.colPlan,
            this.colStatements,
            this.colOperators,
            this.colTotalCost,
            this.colWarnings,
            this.colMissingIndexes,
            this.colDurationMs,
            this.colCpuMs,
            this.colWaitMs,
            this.colTopWait,
            this.colCompileMs,
            this.colUdfMs,
            this.colLogicalReads,
            this.colPlanKb,
            this.colGrantedKb,
            this.colVersion});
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
            this._view.OptionsView.ShowGroupPanel = false;
            this._view.OptionsView.ShowIndicator = false;
            this._view.RowCellClick += new DevExpress.XtraGrid.Views.Grid.RowCellClickEventHandler(this.OnRowCellClick);
            this._view.MouseDown += new System.Windows.Forms.MouseEventHandler(this.OnViewMouseDown);
            this._view.CustomRowCellEdit += new DevExpress.XtraGrid.Views.Grid.CustomRowCellEditEventHandler(this.OnCustomRowCellEdit);
            // 
            // colClose
            // 
            this.colClose.ColumnEdit = this._closeEdit;
            this.colClose.Name = "colClose";
            this.colClose.OptionsColumn.AllowEdit = false;
            this.colClose.OptionsColumn.AllowMove = false;
            this.colClose.OptionsColumn.AllowSize = false;
            this.colClose.OptionsColumn.AllowSort = DevExpress.Utils.DefaultBoolean.False;
            this.colClose.OptionsColumn.FixedWidth = true;
            this.colClose.OptionsColumn.ShowCaption = false;
            this.colClose.OptionsFilter.AllowFilter = false;
            this.colClose.ShowButtonMode = DevExpress.XtraGrid.Views.Base.ShowButtonModeEnum.ShowAlways;
            this.colClose.Visible = true;
            this.colClose.VisibleIndex = 0;
            this.colClose.Width = 24;
            // 
            // _closeEdit
            // 
            this._closeEdit.AutoHeight = false;
            this._closeEdit.Buttons.AddRange(new DevExpress.XtraEditors.Controls.EditorButton[] {
            new DevExpress.XtraEditors.Controls.EditorButton(DevExpress.XtraEditors.Controls.ButtonPredefines.Glyph)});
            this._closeEdit.ButtonsStyle = DevExpress.XtraEditors.Controls.BorderStyles.UltraFlat;
            this._closeEdit.Name = "_closeEdit";
            this._closeEdit.TextEditStyle = DevExpress.XtraEditors.Controls.TextEditStyles.HideTextEditor;
            // 
            // _actualEdit
            // 
            this._actualEdit.AutoHeight = false;
            this._actualEdit.Name = "_actualEdit";
            // 
            // _estimatedEdit
            // 
            this._estimatedEdit.AutoHeight = false;
            this._estimatedEdit.Name = "_estimatedEdit";
            // 
            // colPlan
            // 
            this.colPlan.Caption = "Plan";
            this.colPlan.FieldName = "Plan";
            this.colPlan.Name = "colPlan";
            this.colPlan.Visible = true;
            this.colPlan.VisibleIndex = 1;
            this.colPlan.Width = 220;
            // 
            // colStatements
            // 
            this.colStatements.Caption = "Statements";
            this.colStatements.FieldName = "Statements";
            this.colStatements.Name = "colStatements";
            this.colStatements.Visible = true;
            this.colStatements.VisibleIndex = 3;
            this.colStatements.Width = 88;
            // 
            // colOperators
            // 
            this.colOperators.Caption = "Operators";
            this.colOperators.FieldName = "Operators";
            this.colOperators.Name = "colOperators";
            this.colOperators.Visible = true;
            this.colOperators.VisibleIndex = 4;
            this.colOperators.Width = 88;
            // 
            // colTotalCost
            // 
            this.colTotalCost.AppearanceCell.Options.UseTextOptions = true;
            this.colTotalCost.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colTotalCost.Caption = "Cost";
            this.colTotalCost.FieldName = "TotalCost";
            this.colTotalCost.Name = "colTotalCost";
            this.colTotalCost.Visible = true;
            this.colTotalCost.VisibleIndex = 2;
            this.colTotalCost.Width = 94;
            // 
            // colWarnings
            // 
            this.colWarnings.Caption = "Warnings";
            this.colWarnings.FieldName = "Warnings";
            this.colWarnings.Name = "colWarnings";
            this.colWarnings.Visible = true;
            this.colWarnings.VisibleIndex = 13;
            this.colWarnings.Width = 70;
            // 
            // colMissingIndexes
            // 
            this.colMissingIndexes.Caption = "Missing";
            this.colMissingIndexes.DisplayFormat.FormatString = "#,0;-#,0;''";
            this.colMissingIndexes.DisplayFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
            this.colMissingIndexes.FieldName = "MissingIndexes";
            this.colMissingIndexes.Name = "colMissingIndexes";
            this.colMissingIndexes.Visible = true;
            this.colMissingIndexes.VisibleIndex = 12;
            this.colMissingIndexes.Width = 80;
            // 
            // colDurationMs
            // 
            this.colDurationMs.AppearanceCell.Options.UseTextOptions = true;
            this.colDurationMs.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colDurationMs.Caption = "Duration";
            this.colDurationMs.FieldName = "DurationMs";
            this.colDurationMs.Name = "colDurationMs";
            this.colDurationMs.Visible = true;
            this.colDurationMs.VisibleIndex = 6;
            this.colDurationMs.Width = 97;
            // 
            // colCpuMs
            // 
            this.colCpuMs.AppearanceCell.Options.UseTextOptions = true;
            this.colCpuMs.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colCpuMs.Caption = "CPU";
            this.colCpuMs.FieldName = "CpuMs";
            this.colCpuMs.Name = "colCpuMs";
            this.colCpuMs.Visible = true;
            this.colCpuMs.VisibleIndex = 7;
            this.colCpuMs.Width = 85;
            // 
            // colWaitMs
            // 
            this.colWaitMs.AppearanceCell.Options.UseTextOptions = true;
            this.colWaitMs.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colWaitMs.Caption = "Wait";
            this.colWaitMs.FieldName = "WaitMs";
            this.colWaitMs.Name = "colWaitMs";
            this.colWaitMs.Visible = true;
            this.colWaitMs.VisibleIndex = 8;
            this.colWaitMs.Width = 78;
            // 
            // colTopWait
            // 
            this.colTopWait.Caption = "Top wait";
            this.colTopWait.FieldName = "TopWait";
            this.colTopWait.Name = "colTopWait";
            this.colTopWait.Visible = true;
            this.colTopWait.VisibleIndex = 9;
            this.colTopWait.Width = 180;
            // 
            // colCompileMs
            // 
            this.colCompileMs.AppearanceCell.Options.UseTextOptions = true;
            this.colCompileMs.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colCompileMs.Caption = "Compile";
            this.colCompileMs.FieldName = "CompileMs";
            this.colCompileMs.Name = "colCompileMs";
            this.colCompileMs.Visible = true;
            this.colCompileMs.VisibleIndex = 5;
            this.colCompileMs.Width = 88;
            // 
            // colUdfMs
            // 
            this.colUdfMs.AppearanceCell.Options.UseTextOptions = true;
            this.colUdfMs.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colUdfMs.Caption = "UDF";
            this.colUdfMs.FieldName = "UdfMs";
            this.colUdfMs.Name = "colUdfMs";
            this.colUdfMs.Visible = true;
            this.colUdfMs.VisibleIndex = 11;
            this.colUdfMs.Width = 70;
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
            this.colLogicalReads.VisibleIndex = 10;
            this.colLogicalReads.Width = 97;
            // 
            // colPlanKb
            // 
            this.colPlanKb.AppearanceCell.Options.UseTextOptions = true;
            this.colPlanKb.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colPlanKb.Caption = "Plan";
            this.colPlanKb.FieldName = "PlanKb";
            this.colPlanKb.Name = "colPlanKb";
            this.colPlanKb.Visible = true;
            this.colPlanKb.VisibleIndex = 14;
            this.colPlanKb.Width = 80;
            // 
            // colGrantedKb
            // 
            this.colGrantedKb.AppearanceCell.Options.UseTextOptions = true;
            this.colGrantedKb.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colGrantedKb.Caption = "Granted";
            this.colGrantedKb.FieldName = "GrantedKb";
            this.colGrantedKb.Name = "colGrantedKb";
            this.colGrantedKb.Visible = true;
            this.colGrantedKb.VisibleIndex = 15;
            this.colGrantedKb.Width = 85;
            // 
            // colVersion
            // 
            this.colVersion.Caption = "Version";
            this.colVersion.FieldName = "Version";
            this.colVersion.Name = "colVersion";
            this.colVersion.Visible = true;
            this.colVersion.VisibleIndex = 16;
            this.colVersion.Width = 170;
            // 
            // OverviewGrid
            // 
            this.Controls.Add(this._grid);
            this.Name = "OverviewGrid";
            this.Padding = new System.Windows.Forms.Padding(1);
            this.Size = new System.Drawing.Size(900, 300);
            ((System.ComponentModel.ISupportInitialize)(this._grid)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this._view)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this._closeEdit)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this._actualEdit)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this._estimatedEdit)).EndInit();
            this.ResumeLayout(false);

        }

        #endregion

        private DevExpress.XtraGrid.GridControl _grid;
        private DevExpress.XtraGrid.Views.Grid.GridView _view;
        private DevExpress.XtraGrid.Columns.GridColumn colClose;
        private DevExpress.XtraEditors.Repository.RepositoryItemButtonEdit _closeEdit;
        private DevExpress.XtraEditors.Repository.RepositoryItemTextEdit _actualEdit;
        private DevExpress.XtraEditors.Repository.RepositoryItemTextEdit _estimatedEdit;
        private DevExpress.XtraGrid.Columns.GridColumn colPlan;
        private DevExpress.XtraGrid.Columns.GridColumn colStatements;
        private DevExpress.XtraGrid.Columns.GridColumn colOperators;
        private DevExpress.XtraGrid.Columns.GridColumn colTotalCost;
        private DevExpress.XtraGrid.Columns.GridColumn colWarnings;
        private DevExpress.XtraGrid.Columns.GridColumn colMissingIndexes;
        private DevExpress.XtraGrid.Columns.GridColumn colDurationMs;
        private DevExpress.XtraGrid.Columns.GridColumn colCpuMs;
        private DevExpress.XtraGrid.Columns.GridColumn colWaitMs;
        private DevExpress.XtraGrid.Columns.GridColumn colTopWait;
        private DevExpress.XtraGrid.Columns.GridColumn colCompileMs;
        private DevExpress.XtraGrid.Columns.GridColumn colUdfMs;
        private DevExpress.XtraGrid.Columns.GridColumn colLogicalReads;
        private DevExpress.XtraGrid.Columns.GridColumn colPlanKb;
        private DevExpress.XtraGrid.Columns.GridColumn colGrantedKb;
        private DevExpress.XtraGrid.Columns.GridColumn colVersion;
    }
}
