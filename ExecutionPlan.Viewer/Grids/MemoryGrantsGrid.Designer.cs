namespace ExecutionPlan.Viewer
{
    partial class MemoryGrantsGrid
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
            this.colNode = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colOperator = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colInputKb = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colOutputKb = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colUsedKb = new DevExpress.XtraGrid.Columns.GridColumn();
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
            this.colNode,
            this.colOperator,
            this.colInputKb,
            this.colOutputKb,
            this.colUsedKb});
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
            new DevExpress.XtraGrid.Columns.GridColumnSortInfo(this.colUsedKb, DevExpress.Data.ColumnSortOrder.Descending)});
            // 
            // colNode
            // 
            this.colNode.Caption = "Node";
            this.colNode.FieldName = "Node";
            this.colNode.Name = "colNode";
            this.colNode.Visible = true;
            this.colNode.VisibleIndex = 0;
            this.colNode.Width = 60;
            // 
            // colOperator
            // 
            this.colOperator.Caption = "Operator";
            this.colOperator.FieldName = "Operator";
            this.colOperator.Name = "colOperator";
            this.colOperator.Visible = true;
            this.colOperator.VisibleIndex = 1;
            this.colOperator.Width = 260;
            // 
            // colInputKb
            // 
            this.colInputKb.AppearanceCell.Options.UseTextOptions = true;
            this.colInputKb.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colInputKb.Caption = "Input";
            this.colInputKb.FieldName = "InputKb";
            this.colInputKb.Name = "colInputKb";
            this.colInputKb.Visible = true;
            this.colInputKb.VisibleIndex = 2;
            this.colInputKb.Width = 84;
            // 
            // colOutputKb
            // 
            this.colOutputKb.AppearanceCell.Options.UseTextOptions = true;
            this.colOutputKb.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colOutputKb.Caption = "Output";
            this.colOutputKb.FieldName = "OutputKb";
            this.colOutputKb.Name = "colOutputKb";
            this.colOutputKb.Visible = true;
            this.colOutputKb.VisibleIndex = 3;
            this.colOutputKb.Width = 84;
            // 
            // colUsedKb
            // 
            this.colUsedKb.AppearanceCell.Options.UseTextOptions = true;
            this.colUsedKb.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
            this.colUsedKb.Caption = "Used";
            this.colUsedKb.FieldName = "UsedKb";
            this.colUsedKb.Name = "colUsedKb";
            this.colUsedKb.Visible = true;
            this.colUsedKb.VisibleIndex = 4;
            this.colUsedKb.Width = 84;
            // 
            // MemoryGrantsGrid
            // 
            this.Controls.Add(this._grid);
            this.Name = "MemoryGrantsGrid";
            this.Padding = new System.Windows.Forms.Padding(1);
            this.Size = new System.Drawing.Size(900, 300);
            ((System.ComponentModel.ISupportInitialize)(this._grid)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this._view)).EndInit();
            this.ResumeLayout(false);

        }

        #endregion

        private DevExpress.XtraGrid.GridControl _grid;
        private DevExpress.XtraGrid.Views.Grid.GridView _view;
        private DevExpress.XtraGrid.Columns.GridColumn colNode;
        private DevExpress.XtraGrid.Columns.GridColumn colOperator;
        private DevExpress.XtraGrid.Columns.GridColumn colInputKb;
        private DevExpress.XtraGrid.Columns.GridColumn colOutputKb;
        private DevExpress.XtraGrid.Columns.GridColumn colUsedKb;
    }
}
