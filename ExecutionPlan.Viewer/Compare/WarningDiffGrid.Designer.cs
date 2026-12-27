namespace ExecutionPlan.Viewer
{
    partial class WarningDiffGrid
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
            this.colStatement = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colNode = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colOperator = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colWarning = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colDetails = new DevExpress.XtraGrid.Columns.GridColumn();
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
            this.colStatement,
            this.colNode,
            this.colOperator,
            this.colWarning,
            this.colDetails});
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
            // colStatement
            // 
            this.colStatement.Caption = "Statement";
            this.colStatement.FieldName = "Statement";
            this.colStatement.Name = "colStatement";
            this.colStatement.Visible = true;
            this.colStatement.VisibleIndex = 1;
            this.colStatement.Width = 70;
            // 
            // colNode
            // 
            this.colNode.Caption = "Node";
            this.colNode.FieldName = "Node";
            this.colNode.Name = "colNode";
            this.colNode.Visible = true;
            this.colNode.VisibleIndex = 2;
            this.colNode.Width = 45;
            // 
            // colOperator
            // 
            this.colOperator.Caption = "Operator";
            this.colOperator.FieldName = "Operator";
            this.colOperator.Name = "colOperator";
            this.colOperator.Visible = true;
            this.colOperator.VisibleIndex = 3;
            this.colOperator.Width = 160;
            // 
            // colWarning
            // 
            this.colWarning.Caption = "Warning";
            this.colWarning.FieldName = "Warning";
            this.colWarning.Name = "colWarning";
            this.colWarning.Visible = true;
            this.colWarning.VisibleIndex = 4;
            this.colWarning.Width = 180;
            // 
            // colDetails
            // 
            this.colDetails.Caption = "Details";
            this.colDetails.FieldName = "Details";
            this.colDetails.Name = "colDetails";
            this.colDetails.OptionsFilter.FilterPopupMode = DevExpress.XtraGrid.Columns.FilterPopupMode.Excel;
            this.colDetails.Visible = true;
            this.colDetails.VisibleIndex = 5;
            this.colDetails.Width = 900;
            // 
            // WarningDiffGrid
            // 
            this.Controls.Add(this._grid);
            this.Name = "WarningDiffGrid";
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
        private DevExpress.XtraGrid.Columns.GridColumn colStatement;
        private DevExpress.XtraGrid.Columns.GridColumn colNode;
        private DevExpress.XtraGrid.Columns.GridColumn colOperator;
        private DevExpress.XtraGrid.Columns.GridColumn colWarning;
        private DevExpress.XtraGrid.Columns.GridColumn colDetails;
    }
}
