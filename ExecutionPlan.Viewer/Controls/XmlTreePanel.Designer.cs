namespace ExecutionPlan.Viewer
{
    partial class XmlTreePanel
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
            this._tree = new ExecutionPlan.Viewer.WideTreeView();
            this._hbar = new System.Windows.Forms.HScrollBar();
            this.SuspendLayout();
            //
            // _tree: every row owner-drawn (OnDrawNode), the horizontal scrolling is the panel's (_hbar)
            //
            this._tree.BorderStyle = System.Windows.Forms.BorderStyle.None;
            this._tree.Dock = System.Windows.Forms.DockStyle.Fill;
            this._tree.DrawMode = System.Windows.Forms.TreeViewDrawMode.OwnerDrawAll;
            this._tree.HideSelection = false;
            this._tree.ItemHeight = 18;
            this._tree.Name = "_tree";
            this._tree.TabIndex = 0;
            this._tree.BeforeExpand += new System.Windows.Forms.TreeViewCancelEventHandler(this.OnTreeBeforeExpand);
            this._tree.AfterExpand += new System.Windows.Forms.TreeViewEventHandler(this.OnTreeExpandedOrCollapsed);
            this._tree.AfterCollapse += new System.Windows.Forms.TreeViewEventHandler(this.OnTreeExpandedOrCollapsed);
            this._tree.DrawNode += new System.Windows.Forms.DrawTreeNodeEventHandler(this.OnDrawNode);
            this._tree.NodeMouseDoubleClick += new System.Windows.Forms.TreeNodeMouseClickEventHandler(this.OnTreeNodeDoubleClick);
            this._tree.KeyDown += new System.Windows.Forms.KeyEventHandler(this.OnTreeKeyDown);
            this._tree.Resize += new System.EventHandler(this.OnTreeExtentChanged);
            //
            // _hbar
            //
            this._hbar.Dock = System.Windows.Forms.DockStyle.Bottom;
            this._hbar.Name = "_hbar";
            this._hbar.SmallChange = 40;
            this._hbar.TabIndex = 1;
            this._hbar.Visible = false;
            this._hbar.ValueChanged += new System.EventHandler(this.OnHorizontalScroll);
            //
            // XmlTreePanel
            //
            this.Controls.Add(this._tree);
            this.Controls.Add(this._hbar);
            this.Name = "XmlTreePanel";
            this.Size = new System.Drawing.Size(600, 400);
            this.ResumeLayout(false);
            this.PerformLayout();
        }

        #endregion

        private ExecutionPlan.Viewer.WideTreeView _tree;
        private System.Windows.Forms.HScrollBar _hbar;
    }
}
