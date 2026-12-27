namespace ExecutionPlan.Viewer
{
    partial class PlanView
    {
        // Required designer variable (disposed by PlanView.Dispose).
        private System.ComponentModel.IContainer components = null;

        #region Component Designer generated code

        // Required method for Designer support - do not modify the contents of this method with the code editor.
        private void InitializeComponent()
        {
            this.components = new System.ComponentModel.Container();
            this._selectTimer = new System.Windows.Forms.Timer(this.components);
            this._xmlReleaseTimer = new System.Windows.Forms.Timer(this.components);
            this.SuspendLayout();
            //
            // _selectTimer: selections within 300 ms of each other (arrow keys held down) render only the statement the user stops on
            //
            this._selectTimer.Interval = 120;
            this._selectTimer.Tick += new System.EventHandler(this.OnSelectTimerTick);
            //
            // _xmlReleaseTimer: started by the constructor
            //
            this._xmlReleaseTimer.Interval = 15000;
            this._xmlReleaseTimer.Tick += new System.EventHandler(this.OnXmlReleaseTimerTick);
            //
            // PlanView: the plan's document, the diagram; added when the tab is first shown (PlanView.EnsureDiagramAsync)
            //
            this.Name = "PlanView";
            this.Size = new System.Drawing.Size(1200, 800);
            this.ResumeLayout(false);
        }

        #endregion

        private System.Windows.Forms.Timer _selectTimer;
        private System.Windows.Forms.Timer _xmlReleaseTimer;
    }
}
