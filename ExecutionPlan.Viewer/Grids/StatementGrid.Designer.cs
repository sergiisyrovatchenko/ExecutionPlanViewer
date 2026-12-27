namespace ExecutionPlan.Viewer
{
    partial class StatementGrid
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
            this.colBatch = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colStmt = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colSubtreeCost = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colType = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colStatement = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colCompileMs = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colDurationMs = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colCpuMs = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colWaitMs = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colTopWait = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colLogicalReads = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colEstRows = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colActualRows = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colUdfMs = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colUdfCpuMs = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colLookups = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colOperators = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colWarnings = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colMissingIndexes = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colDop = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colPlanKb = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colGrantedKb = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colMode = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colNonParallelReason = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colCompileMemoryKb = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colOptimizationLevel = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colEarlyAbortReason = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colCeModel = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colFromCache = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colMaxUsedKb = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colRequestedKb = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colRequiredKb = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colDesiredKb = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colSerialRequiredKb = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colSerialDesiredKb = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colLastRequestedKb = new DevExpress.XtraGrid.Columns.GridColumn();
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
            this.colBatch,
            this.colStmt,
            this.colSubtreeCost,
            this.colType,
            this.colStatement,
            this.colCompileMs,
            this.colDurationMs,
            this.colCpuMs,
            this.colWaitMs,
            this.colTopWait,
            this.colLogicalReads,
            this.colEstRows,
            this.colActualRows,
            this.colUdfMs,
            this.colLookups,
            this.colMissingIndexes,
            this.colWarnings,
            this.colDop,
            this.colPlanKb,
            this.colCompileMemoryKb,
            this.colGrantedKb,
            this.colMode,
            this.colOptimizationLevel,
            this.colCeModel,
            this.colFromCache,
            this.colNonParallelReason,
            this.colEarlyAbortReason,
            this.colMaxUsedKb,
            this.colRequestedKb,
            this.colRequiredKb,
            this.colDesiredKb,
            this.colSerialRequiredKb,
            this.colSerialDesiredKb,
            this.colLastRequestedKb,
            this.colUdfCpuMs,
            this.colOperators});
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
            // colBatch
            // 
            this.colBatch.Caption = "Batch";
            this.colBatch.FieldName = "Batch";
            this.colBatch.Name = "colBatch";
            this.colBatch.OptionsColumn.AllowShowHide = false;
            this.colBatch.Visible = true;
            this.colBatch.VisibleIndex = 0;
            this.colBatch.Width = 50;
            // 
            // colStmt
            // 
            this.colStmt.Caption = "STMT";
            this.colStmt.FieldName = "Stmt";
            this.colStmt.Name = "colStmt";
            this.colStmt.OptionsColumn.AllowShowHide = false;
            this.colStmt.Visible = true;
            this.colStmt.VisibleIndex = 1;
            this.colStmt.Width = 45;
            // 
            // colSubtreeCost
            // 
            this.colSubtreeCost.AppearanceCell.Options.UseTextOptions = true;
            this.colSubtreeCost.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colSubtreeCost.Caption = "Cost";
            this.colSubtreeCost.FieldName = "SubtreeCost";
            this.colSubtreeCost.Name = "colSubtreeCost";
            this.colSubtreeCost.OptionsColumn.AllowShowHide = false;
            this.colSubtreeCost.Visible = true;
            this.colSubtreeCost.VisibleIndex = 2;
            this.colSubtreeCost.Width = 100;
            // 
            // colType
            // 
            this.colType.Caption = "Type";
            this.colType.FieldName = "Type";
            this.colType.Name = "colType";
            this.colType.Visible = true;
            this.colType.VisibleIndex = 3;
            this.colType.Width = 100;
            // 
            // colStatement
            // 
            this.colStatement.Caption = "Statement";
            this.colStatement.FieldName = "Statement";
            this.colStatement.Name = "colStatement";
            this.colStatement.OptionsFilter.FilterPopupMode = DevExpress.XtraGrid.Columns.FilterPopupMode.Excel;
            this.colStatement.OptionsColumn.AllowShowHide = false;
            this.colStatement.Visible = true;
            this.colStatement.VisibleIndex = 4;
            this.colStatement.Width = 400;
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
            this.colCompileMs.Width = 80;
            // 
            // colDurationMs
            // 
            this.colDurationMs.AppearanceCell.Options.UseTextOptions = true;
            this.colDurationMs.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colDurationMs.Caption = "Duration";
            this.colDurationMs.FieldName = "DurationMs";
            this.colDurationMs.Name = "colDurationMs";
            this.colDurationMs.OptionsColumn.AllowShowHide = false;
            this.colDurationMs.Visible = true;
            this.colDurationMs.VisibleIndex = 6;
            this.colDurationMs.Width = 90;
            // 
            // colCpuMs
            // 
            this.colCpuMs.AppearanceCell.Options.UseTextOptions = true;
            this.colCpuMs.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colCpuMs.Caption = "CPU";
            this.colCpuMs.FieldName = "CpuMs";
            this.colCpuMs.Name = "colCpuMs";
            this.colCpuMs.OptionsColumn.AllowShowHide = false;
            this.colCpuMs.Visible = true;
            this.colCpuMs.VisibleIndex = 7;
            this.colCpuMs.Width = 90;
            // 
            // colWaitMs
            // 
            this.colWaitMs.AppearanceCell.Options.UseTextOptions = true;
            this.colWaitMs.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colWaitMs.Caption = "Wait";
            this.colWaitMs.FieldName = "WaitMs";
            this.colWaitMs.Name = "colWaitMs";
            this.colWaitMs.OptionsColumn.AllowShowHide = false;
            this.colWaitMs.Visible = true;
            this.colWaitMs.VisibleIndex = 8;
            this.colWaitMs.Width = 80;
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
            // colLogicalReads
            // 
            this.colLogicalReads.AppearanceCell.Options.UseTextOptions = true;
            this.colLogicalReads.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colLogicalReads.Caption = "Reads";
            this.colLogicalReads.DisplayFormat.FormatString = "#,0";
            this.colLogicalReads.DisplayFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
            this.colLogicalReads.FieldName = "LogicalReads";
            this.colLogicalReads.Name = "colLogicalReads";
            this.colLogicalReads.OptionsColumn.AllowShowHide = false;
            this.colLogicalReads.Visible = true;
            this.colLogicalReads.VisibleIndex = 10;
            this.colLogicalReads.Width = 90;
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
            this.colEstRows.VisibleIndex = 11;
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
            this.colActualRows.VisibleIndex = 12;
            this.colActualRows.Width = 95;
            // 
            // colUdfMs
            // 
            this.colUdfMs.AppearanceCell.Options.UseTextOptions = true;
            this.colUdfMs.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colUdfMs.Caption = "UDF";
            this.colUdfMs.FieldName = "UdfMs";
            this.colUdfMs.Name = "colUdfMs";
            this.colUdfMs.OptionsColumn.AllowShowHide = false;
            this.colUdfMs.Visible = true;
            this.colUdfMs.VisibleIndex = 13;
            this.colUdfMs.Width = 70;
            // 
            // colUdfCpuMs
            // 
            this.colUdfCpuMs.AppearanceCell.Options.UseTextOptions = true;
            this.colUdfCpuMs.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colUdfCpuMs.Caption = "UDF CPU";
            this.colUdfCpuMs.FieldName = "UdfCpuMs";
            this.colUdfCpuMs.Name = "colUdfCpuMs";
            this.colUdfCpuMs.Width = 85;
            // 
            // colLookups
            // 
            this.colLookups.AppearanceCell.Options.UseTextOptions = true;
            this.colLookups.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colLookups.Caption = "Lookups";
            this.colLookups.DisplayFormat.FormatString = "#,0.##;-#,0.##;''";
            this.colLookups.DisplayFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
            this.colLookups.FieldName = "Lookups";
            this.colLookups.Name = "colLookups";
            this.colLookups.Visible = true;
            this.colLookups.VisibleIndex = 14;
            this.colLookups.Width = 80;
            // 
            // colOperators
            // 
            this.colOperators.Caption = "Operators";
            this.colOperators.FieldName = "Operators";
            this.colOperators.Name = "colOperators";
            // 
            // colWarnings
            // 
            this.colWarnings.Caption = "Warnings";
            this.colWarnings.FieldName = "Warnings";
            this.colWarnings.Name = "colWarnings";
            this.colWarnings.Visible = true;
            this.colWarnings.VisibleIndex = 16;
            this.colWarnings.Width = 79;
            // 
            // colMissingIndexes
            // 
            this.colMissingIndexes.Caption = "Missing";
            this.colMissingIndexes.DisplayFormat.FormatString = "#,0;-#,0;''";
            this.colMissingIndexes.DisplayFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
            this.colMissingIndexes.FieldName = "MissingIndexes";
            this.colMissingIndexes.Name = "colMissingIndexes";
            this.colMissingIndexes.Visible = true;
            this.colMissingIndexes.VisibleIndex = 15;
            this.colMissingIndexes.Width = 80;
            // 
            // colDop
            // 
            this.colDop.Caption = "DOP";
            this.colDop.FieldName = "Dop";
            this.colDop.Name = "colDop";
            this.colDop.Visible = true;
            this.colDop.VisibleIndex = 17;
            this.colDop.Width = 45;
            // 
            // colPlanKb
            // 
            this.colPlanKb.AppearanceCell.Options.UseTextOptions = true;
            this.colPlanKb.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colPlanKb.Caption = "Plan";
            this.colPlanKb.FieldName = "PlanKb";
            this.colPlanKb.Name = "colPlanKb";
            this.colPlanKb.Visible = true;
            this.colPlanKb.VisibleIndex = 18;
            this.colPlanKb.Width = 65;
            // 
            // colGrantedKb
            // 
            this.colGrantedKb.AppearanceCell.Options.UseTextOptions = true;
            this.colGrantedKb.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colGrantedKb.Caption = "Granted";
            this.colGrantedKb.FieldName = "GrantedKb";
            this.colGrantedKb.Name = "colGrantedKb";
            this.colGrantedKb.Visible = true;
            this.colGrantedKb.VisibleIndex = 20;
            this.colGrantedKb.Width = 85;
            // 
            // colMode
            // 
            this.colMode.AppearanceCell.Options.UseTextOptions = true;
            this.colMode.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Center;
            this.colMode.Caption = "Mode";
            this.colMode.FieldName = "Mode";
            this.colMode.Name = "colMode";
            this.colMode.Visible = true;
            this.colMode.VisibleIndex = 21;
            // 
            // colNonParallelReason
            // 
            this.colNonParallelReason.Caption = "Non-parallel Reason";
            this.colNonParallelReason.FieldName = "NonParallelReason";
            this.colNonParallelReason.Name = "colNonParallelReason";
            this.colNonParallelReason.Width = 170;
            // 
            // colCompileMemoryKb
            // 
            this.colCompileMemoryKb.AppearanceCell.Options.UseTextOptions = true;
            this.colCompileMemoryKb.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colCompileMemoryKb.Caption = "Compile";
            this.colCompileMemoryKb.FieldName = "CompileMemoryKb";
            this.colCompileMemoryKb.Name = "colCompileMemoryKb";
            this.colCompileMemoryKb.Visible = true;
            this.colCompileMemoryKb.VisibleIndex = 19;
            this.colCompileMemoryKb.Width = 95;
            // 
            // colOptimizationLevel
            // 
            this.colOptimizationLevel.AppearanceCell.Options.UseTextOptions = true;
            this.colOptimizationLevel.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Center;
            this.colOptimizationLevel.Caption = "Optimization";
            this.colOptimizationLevel.FieldName = "OptimizationLevel";
            this.colOptimizationLevel.Name = "colOptimizationLevel";
            this.colOptimizationLevel.Visible = true;
            this.colOptimizationLevel.VisibleIndex = 22;
            this.colOptimizationLevel.Width = 85;
            // 
            // colEarlyAbortReason
            // 
            this.colEarlyAbortReason.Caption = "Early Termination";
            this.colEarlyAbortReason.FieldName = "EarlyAbortReason";
            this.colEarlyAbortReason.Name = "colEarlyAbortReason";
            this.colEarlyAbortReason.Width = 130;
            // 
            // colCeModel
            // 
            this.colCeModel.AppearanceCell.Options.UseTextOptions = true;
            this.colCeModel.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Center;
            this.colCeModel.Caption = "CE";
            this.colCeModel.FieldName = "CeModel";
            this.colCeModel.Name = "colCeModel";
            this.colCeModel.Visible = true;
            this.colCeModel.VisibleIndex = 23;
            this.colCeModel.Width = 65;
            // 
            // colFromCache
            // 
            this.colFromCache.Caption = "Cached";
            this.colFromCache.FieldName = "FromCache";
            this.colFromCache.Name = "colFromCache";
            this.colFromCache.Visible = true;
            this.colFromCache.VisibleIndex = 24;
            this.colFromCache.Width = 70;
            // 
            // colMaxUsedKb
            // 
            this.colMaxUsedKb.AppearanceCell.Options.UseTextOptions = true;
            this.colMaxUsedKb.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colMaxUsedKb.Caption = "Max used";
            this.colMaxUsedKb.FieldName = "MaxUsedKb";
            this.colMaxUsedKb.Name = "colMaxUsedKb";
            this.colMaxUsedKb.Width = 105;
            // 
            // colRequestedKb
            // 
            this.colRequestedKb.AppearanceCell.Options.UseTextOptions = true;
            this.colRequestedKb.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colRequestedKb.Caption = "Requested";
            this.colRequestedKb.FieldName = "RequestedKb";
            this.colRequestedKb.Name = "colRequestedKb";
            this.colRequestedKb.Width = 110;
            // 
            // colRequiredKb
            // 
            this.colRequiredKb.AppearanceCell.Options.UseTextOptions = true;
            this.colRequiredKb.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colRequiredKb.Caption = "Required";
            this.colRequiredKb.FieldName = "RequiredKb";
            this.colRequiredKb.Name = "colRequiredKb";
            this.colRequiredKb.Width = 100;
            // 
            // colDesiredKb
            // 
            this.colDesiredKb.AppearanceCell.Options.UseTextOptions = true;
            this.colDesiredKb.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colDesiredKb.Caption = "Desired";
            this.colDesiredKb.FieldName = "DesiredKb";
            this.colDesiredKb.Name = "colDesiredKb";
            this.colDesiredKb.Width = 95;
            // 
            // colSerialRequiredKb
            // 
            this.colSerialRequiredKb.AppearanceCell.Options.UseTextOptions = true;
            this.colSerialRequiredKb.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colSerialRequiredKb.Caption = "Serial Required";
            this.colSerialRequiredKb.FieldName = "SerialRequiredKb";
            this.colSerialRequiredKb.Name = "colSerialRequiredKb";
            this.colSerialRequiredKb.Width = 130;
            // 
            // colSerialDesiredKb
            // 
            this.colSerialDesiredKb.AppearanceCell.Options.UseTextOptions = true;
            this.colSerialDesiredKb.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colSerialDesiredKb.Caption = "Serial Desired";
            this.colSerialDesiredKb.FieldName = "SerialDesiredKb";
            this.colSerialDesiredKb.Name = "colSerialDesiredKb";
            this.colSerialDesiredKb.Width = 125;
            // 
            // colLastRequestedKb
            // 
            this.colLastRequestedKb.AppearanceCell.Options.UseTextOptions = true;
            this.colLastRequestedKb.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colLastRequestedKb.Caption = "Last Requested";
            this.colLastRequestedKb.FieldName = "LastRequestedKb";
            this.colLastRequestedKb.Name = "colLastRequestedKb";
            this.colLastRequestedKb.Width = 125;
            // 
            // StatementGrid
            // 
            this.Controls.Add(this._grid);
            this.Name = "StatementGrid";
            this.Padding = new System.Windows.Forms.Padding(1);
            this.Size = new System.Drawing.Size(900, 300);
            ((System.ComponentModel.ISupportInitialize)(this._grid)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this._view)).EndInit();
            this.ResumeLayout(false);

        }

        #endregion

        private DevExpress.XtraGrid.GridControl _grid;
        private DevExpress.XtraGrid.Views.Grid.GridView _view;
        private DevExpress.XtraGrid.Columns.GridColumn colBatch;
        private DevExpress.XtraGrid.Columns.GridColumn colStmt;
        private DevExpress.XtraGrid.Columns.GridColumn colType;
        private DevExpress.XtraGrid.Columns.GridColumn colSubtreeCost;
        private DevExpress.XtraGrid.Columns.GridColumn colEstRows;
        private DevExpress.XtraGrid.Columns.GridColumn colActualRows;
        private DevExpress.XtraGrid.Columns.GridColumn colDurationMs;
        private DevExpress.XtraGrid.Columns.GridColumn colCpuMs;
        private DevExpress.XtraGrid.Columns.GridColumn colUdfMs;
        private DevExpress.XtraGrid.Columns.GridColumn colUdfCpuMs;
        private DevExpress.XtraGrid.Columns.GridColumn colLogicalReads;
        private DevExpress.XtraGrid.Columns.GridColumn colLookups;
        private DevExpress.XtraGrid.Columns.GridColumn colWaitMs;
        private DevExpress.XtraGrid.Columns.GridColumn colTopWait;
        private DevExpress.XtraGrid.Columns.GridColumn colOperators;
        private DevExpress.XtraGrid.Columns.GridColumn colWarnings;
        private DevExpress.XtraGrid.Columns.GridColumn colMissingIndexes;
        private DevExpress.XtraGrid.Columns.GridColumn colDop;
        private DevExpress.XtraGrid.Columns.GridColumn colCompileMs;
        private DevExpress.XtraGrid.Columns.GridColumn colPlanKb;
        private DevExpress.XtraGrid.Columns.GridColumn colGrantedKb;
        private DevExpress.XtraGrid.Columns.GridColumn colMode;
        private DevExpress.XtraGrid.Columns.GridColumn colStatement;
        private DevExpress.XtraGrid.Columns.GridColumn colNonParallelReason;
        private DevExpress.XtraGrid.Columns.GridColumn colCompileMemoryKb;
        private DevExpress.XtraGrid.Columns.GridColumn colOptimizationLevel;
        private DevExpress.XtraGrid.Columns.GridColumn colEarlyAbortReason;
        private DevExpress.XtraGrid.Columns.GridColumn colCeModel;
        private DevExpress.XtraGrid.Columns.GridColumn colFromCache;
        private DevExpress.XtraGrid.Columns.GridColumn colMaxUsedKb;
        private DevExpress.XtraGrid.Columns.GridColumn colRequestedKb;
        private DevExpress.XtraGrid.Columns.GridColumn colRequiredKb;
        private DevExpress.XtraGrid.Columns.GridColumn colDesiredKb;
        private DevExpress.XtraGrid.Columns.GridColumn colSerialRequiredKb;
        private DevExpress.XtraGrid.Columns.GridColumn colSerialDesiredKb;
        private DevExpress.XtraGrid.Columns.GridColumn colLastRequestedKb;
    }
}
