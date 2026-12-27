namespace ExecutionPlan.Viewer
{
    partial class DeadlockGrid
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
            this.colTransactionStarted = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colBatchStarted = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colBatchCompleted = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colDatabase = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colSpid = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colProcedure = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colStatement = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colHolds = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colWaitsFor = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colWaitMs = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colLogUsed = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colIsolation = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colLogin = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colHost = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colApplication = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colPriority = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colLock = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colRole = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colMode = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colTransaction = new DevExpress.XtraGrid.Columns.GridColumn();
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
            this.colTransactionStarted,
            this.colBatchStarted,
            this.colBatchCompleted,
            this.colDatabase,
            this.colSpid,
            this.colProcedure,
            this.colStatement,
            this.colHolds,
            this.colWaitsFor,
            this.colWaitMs,
            this.colLogUsed,
            this.colIsolation,
            this.colLogin,
            this.colHost,
            this.colApplication,
            this.colPriority,
            this.colLock,
            this.colRole,
            this.colMode,
            this.colTransaction});
            this._view.FocusRectStyle = DevExpress.XtraGrid.Views.Grid.DrawFocusRectStyle.None;
            this._view.GridControl = this._grid;
            this._view.GroupFormat = "{1}";
            this._view.Name = "_view";
            this._view.OptionsBehavior.AutoExpandAllGroups = true;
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
            // colTransactionStarted
            //
            this.colTransactionStarted.AppearanceCell.Options.UseTextOptions = true;
            this.colTransactionStarted.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Center;
            this.colTransactionStarted.Caption = "Transaction started";
            this.colTransactionStarted.DisplayFormat.FormatString = "yyyy-MM-dd HH:mm:ss.fff";
            this.colTransactionStarted.DisplayFormat.FormatType = DevExpress.Utils.FormatType.DateTime;
            this.colTransactionStarted.FieldName = "TransactionStarted";
            this.colTransactionStarted.Name = "colTransactionStarted";
            this.colTransactionStarted.Visible = true;
            this.colTransactionStarted.VisibleIndex = 0;
            this.colTransactionStarted.Width = 140;
            //
            // colBatchStarted
            //
            this.colBatchStarted.AppearanceCell.Options.UseTextOptions = true;
            this.colBatchStarted.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Center;
            this.colBatchStarted.Caption = "Batch started";
            this.colBatchStarted.DisplayFormat.FormatString = "yyyy-MM-dd HH:mm:ss.fff";
            this.colBatchStarted.DisplayFormat.FormatType = DevExpress.Utils.FormatType.DateTime;
            this.colBatchStarted.FieldName = "BatchStarted";
            this.colBatchStarted.Name = "colBatchStarted";
            this.colBatchStarted.Visible = true;
            this.colBatchStarted.VisibleIndex = 1;
            this.colBatchStarted.Width = 140;
            //
            // colBatchCompleted
            //
            this.colBatchCompleted.AppearanceCell.Options.UseTextOptions = true;
            this.colBatchCompleted.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Center;
            this.colBatchCompleted.Caption = "Batch completed";
            this.colBatchCompleted.DisplayFormat.FormatString = "yyyy-MM-dd HH:mm:ss.fff";
            this.colBatchCompleted.DisplayFormat.FormatType = DevExpress.Utils.FormatType.DateTime;
            this.colBatchCompleted.FieldName = "BatchCompleted";
            this.colBatchCompleted.Name = "colBatchCompleted";
            this.colBatchCompleted.Visible = true;
            this.colBatchCompleted.VisibleIndex = 2;
            this.colBatchCompleted.Width = 140;
            // 
            // colDatabase
            // 
            this.colDatabase.Caption = "Database";
            this.colDatabase.FieldName = "Database";
            this.colDatabase.Name = "colDatabase";
            this.colDatabase.Visible = true;
            this.colDatabase.VisibleIndex = 3;
            this.colDatabase.Width = 95;
            // 
            // colSpid
            // 
            this.colSpid.Caption = "SPID";
            this.colSpid.FieldName = "Spid";
            this.colSpid.Name = "colSpid";
            this.colSpid.Visible = true;
            this.colSpid.VisibleIndex = 4;
            this.colSpid.Width = 75;
            // 
            // colProcedure
            // 
            this.colProcedure.Caption = "Procedure";
            this.colProcedure.FieldName = "Procedure";
            this.colProcedure.Name = "colProcedure";
            this.colProcedure.Visible = true;
            this.colProcedure.VisibleIndex = 5;
            this.colProcedure.Width = 170;
            // 
            // colStatement
            // 
            this.colStatement.Caption = "Statement";
            this.colStatement.FieldName = "Statement";
            this.colStatement.Name = "colStatement";
            this.colStatement.OptionsFilter.FilterPopupMode = DevExpress.XtraGrid.Columns.FilterPopupMode.Excel;
            this.colStatement.Visible = true;
            this.colStatement.VisibleIndex = 6;
            this.colStatement.Width = 420;
            // 
            // colHolds
            // 
            this.colHolds.Caption = "Holds";
            this.colHolds.FieldName = "Holds";
            this.colHolds.Name = "colHolds";
            this.colHolds.Visible = true;
            this.colHolds.VisibleIndex = 7;
            this.colHolds.Width = 230;
            // 
            // colWaitsFor
            // 
            this.colWaitsFor.Caption = "Waits for";
            this.colWaitsFor.FieldName = "WaitsFor";
            this.colWaitsFor.Name = "colWaitsFor";
            this.colWaitsFor.Visible = true;
            this.colWaitsFor.VisibleIndex = 8;
            this.colWaitsFor.Width = 230;
            // 
            // colWaitMs
            // 
            this.colWaitMs.Caption = "Wait";
            this.colWaitMs.FieldName = "WaitMs";
            this.colWaitMs.Name = "colWaitMs";
            this.colWaitMs.Visible = true;
            this.colWaitMs.VisibleIndex = 9;
            this.colWaitMs.Width = 65;
            // 
            // colLogUsed
            // 
            this.colLogUsed.Caption = "Log used";
            this.colLogUsed.FieldName = "LogUsed";
            this.colLogUsed.Name = "colLogUsed";
            this.colLogUsed.Visible = true;
            this.colLogUsed.VisibleIndex = 10;
            this.colLogUsed.Width = 90;
            // 
            // colIsolation
            // 
            this.colIsolation.Caption = "Isolation level";
            this.colIsolation.FieldName = "Isolation";
            this.colIsolation.Name = "colIsolation";
            this.colIsolation.Visible = true;
            this.colIsolation.VisibleIndex = 11;
            this.colIsolation.Width = 130;
            // 
            // colLogin
            // 
            this.colLogin.Caption = "Login";
            this.colLogin.FieldName = "Login";
            this.colLogin.Name = "colLogin";
            this.colLogin.Visible = true;
            this.colLogin.VisibleIndex = 12;
            this.colLogin.Width = 110;
            // 
            // colHost
            // 
            this.colHost.Caption = "Host";
            this.colHost.FieldName = "Host";
            this.colHost.Name = "colHost";
            this.colHost.Visible = true;
            this.colHost.VisibleIndex = 13;
            this.colHost.Width = 110;
            // 
            // colApplication
            // 
            this.colApplication.Caption = "Application";
            this.colApplication.FieldName = "Application";
            this.colApplication.Name = "colApplication";
            this.colApplication.Visible = true;
            this.colApplication.VisibleIndex = 14;
            this.colApplication.Width = 220;
            // 
            // colPriority
            // 
            this.colPriority.Caption = "Priority";
            this.colPriority.FieldName = "Priority";
            this.colPriority.Name = "colPriority";
            this.colPriority.Visible = true;
            this.colPriority.VisibleIndex = 15;
            this.colPriority.Width = 60;
            // 
            // colLock
            // 
            this.colLock.Caption = "Lock";
            this.colLock.FieldName = "Lock";
            this.colLock.Name = "colLock";
            this.colLock.Width = 200;
            // 
            // colRole
            // 
            this.colRole.Caption = "Role";
            this.colRole.FieldName = "Role";
            this.colRole.Name = "colRole";
            this.colRole.Width = 60;
            // 
            // colMode
            // 
            this.colMode.Caption = "Mode";
            this.colMode.FieldName = "Mode";
            this.colMode.Name = "colMode";
            this.colMode.Width = 75;
            // 
            // colTransaction
            // 
            this.colTransaction.Caption = "Transaction";
            this.colTransaction.FieldName = "Transaction";
            this.colTransaction.Name = "colTransaction";
            this.colTransaction.Width = 120;
            // 
            // DeadlockGrid
            // 
            this.Controls.Add(this._grid);
            this.Name = "DeadlockGrid";
            this.Padding = new System.Windows.Forms.Padding(1);
            this.Size = new System.Drawing.Size(900, 300);
            ((System.ComponentModel.ISupportInitialize)(this._grid)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this._view)).EndInit();
            this.ResumeLayout(false);

        }

        #endregion

        private DevExpress.XtraGrid.GridControl _grid;
        private DevExpress.XtraGrid.Views.Grid.GridView _view;
        private DevExpress.XtraGrid.Columns.GridColumn colTransactionStarted;
        private DevExpress.XtraGrid.Columns.GridColumn colBatchStarted;
        private DevExpress.XtraGrid.Columns.GridColumn colBatchCompleted;
        private DevExpress.XtraGrid.Columns.GridColumn colDatabase;
        private DevExpress.XtraGrid.Columns.GridColumn colSpid;
        private DevExpress.XtraGrid.Columns.GridColumn colProcedure;
        private DevExpress.XtraGrid.Columns.GridColumn colStatement;
        private DevExpress.XtraGrid.Columns.GridColumn colHolds;
        private DevExpress.XtraGrid.Columns.GridColumn colWaitsFor;
        private DevExpress.XtraGrid.Columns.GridColumn colWaitMs;
        private DevExpress.XtraGrid.Columns.GridColumn colLogUsed;
        private DevExpress.XtraGrid.Columns.GridColumn colIsolation;
        private DevExpress.XtraGrid.Columns.GridColumn colLogin;
        private DevExpress.XtraGrid.Columns.GridColumn colHost;
        private DevExpress.XtraGrid.Columns.GridColumn colApplication;
        private DevExpress.XtraGrid.Columns.GridColumn colPriority;
        private DevExpress.XtraGrid.Columns.GridColumn colLock;
        private DevExpress.XtraGrid.Columns.GridColumn colRole;
        private DevExpress.XtraGrid.Columns.GridColumn colMode;
        private DevExpress.XtraGrid.Columns.GridColumn colTransaction;
    }
}
