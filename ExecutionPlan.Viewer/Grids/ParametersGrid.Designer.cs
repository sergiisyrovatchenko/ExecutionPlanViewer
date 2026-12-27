namespace ExecutionPlan.Viewer
{
    partial class ParametersGrid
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
            this.colParameter = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colDataType = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colCompiledValue = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colRuntimeValue = new DevExpress.XtraGrid.Columns.GridColumn();
            this.colDiffers = new DevExpress.XtraGrid.Columns.GridColumn();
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
            this.colParameter,
            this.colDataType,
            this.colCompiledValue,
            this.colRuntimeValue,
            this.colDiffers});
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
            // colParameter
            // 
            this.colParameter.Caption = "Parameter";
            this.colParameter.FieldName = "Parameter";
            this.colParameter.Name = "colParameter";
            this.colParameter.Visible = true;
            this.colParameter.VisibleIndex = 0;
            this.colParameter.Width = 180;
            // 
            // colDataType
            // 
            this.colDataType.Caption = "Data type";
            this.colDataType.FieldName = "DataType";
            this.colDataType.Name = "colDataType";
            this.colDataType.Visible = true;
            this.colDataType.VisibleIndex = 1;
            this.colDataType.Width = 110;
            // 
            // colCompiledValue
            // 
            this.colCompiledValue.Caption = "Compiled value";
            this.colCompiledValue.FieldName = "CompiledValue";
            this.colCompiledValue.Name = "colCompiledValue";
            this.colCompiledValue.Visible = true;
            this.colCompiledValue.VisibleIndex = 2;
            this.colCompiledValue.Width = 260;
            // 
            // colRuntimeValue
            // 
            this.colRuntimeValue.Caption = "Runtime value";
            this.colRuntimeValue.FieldName = "RuntimeValue";
            this.colRuntimeValue.Name = "colRuntimeValue";
            this.colRuntimeValue.Visible = true;
            this.colRuntimeValue.VisibleIndex = 3;
            this.colRuntimeValue.Width = 260;
            // 
            // colDiffers
            // 
            this.colDiffers.Caption = "Differs";
            this.colDiffers.FieldName = "Differs";
            this.colDiffers.Name = "colDiffers";
            this.colDiffers.Visible = true;
            this.colDiffers.VisibleIndex = 4;
            this.colDiffers.Width = 60;
            // 
            // ParametersGrid
            // 
            this.Controls.Add(this._grid);
            this.Name = "ParametersGrid";
            this.Padding = new System.Windows.Forms.Padding(1);
            this.Size = new System.Drawing.Size(900, 300);
            ((System.ComponentModel.ISupportInitialize)(this._grid)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this._view)).EndInit();
            this.ResumeLayout(false);

        }

        #endregion

        private DevExpress.XtraGrid.GridControl _grid;
        private DevExpress.XtraGrid.Views.Grid.GridView _view;
        private DevExpress.XtraGrid.Columns.GridColumn colParameter;
        private DevExpress.XtraGrid.Columns.GridColumn colDataType;
        private DevExpress.XtraGrid.Columns.GridColumn colCompiledValue;
        private DevExpress.XtraGrid.Columns.GridColumn colRuntimeValue;
        private DevExpress.XtraGrid.Columns.GridColumn colDiffers;
    }
}
