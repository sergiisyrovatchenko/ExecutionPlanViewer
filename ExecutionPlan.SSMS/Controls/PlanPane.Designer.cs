namespace ExecutionPlan.SSMS
{
    partial class PlanPane
    {
        private System.ComponentModel.IContainer components = null;

        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null)) components.Dispose();
            if (disposing) _tip?.Dispose();
            base.Dispose(disposing);
        }

        #region Component Designer generated code

        private void InitializeComponent()
        {
            this.components = new System.ComponentModel.Container();
            this._view = new ExecutionPlan.SSMS.PlanView();
            this._status = new System.Windows.Forms.StatusStrip();
            this._update = new System.Windows.Forms.ToolStripStatusLabel();
            this._gitHub = new System.Windows.Forms.ToolStripStatusLabel();
            this._switch = new System.Windows.Forms.ToolStripStatusLabel();
            this._gap = new System.Windows.Forms.ToolStripStatusLabel();
            this._cost = new System.Windows.Forms.ToolStripStatusLabel();
            this._kind = new System.Windows.Forms.ToolStripStatusLabel();
            this._compile = new System.Windows.Forms.ToolStripStatusLabel();
            this._duration = new System.Windows.Forms.ToolStripStatusLabel();
            this._cpu = new System.Windows.Forms.ToolStripStatusLabel();
            this._udf = new System.Windows.Forms.ToolStripStatusLabel();
            this._waits = new System.Windows.Forms.ToolStripStatusLabel();
            this._reads = new System.Windows.Forms.ToolStripStatusLabel();
            this._statements = new System.Windows.Forms.ToolStripStatusLabel();
            this._missing = new System.Windows.Forms.ToolStripStatusLabel();
            this._warnings = new System.Windows.Forms.ToolStripStatusLabel();
            this._version = new System.Windows.Forms.ToolStripStatusLabel();
            this._zoomOut = new System.Windows.Forms.ToolStripStatusLabel();
            this._zoomSlider = new ExecutionPlan.SSMS.ZoomSlider();
            this._zoomIn = new System.Windows.Forms.ToolStripStatusLabel();
            this._zoom = new System.Windows.Forms.ToolStripStatusLabel();
            this._settled = new System.Windows.Forms.Timer(this.components);
            this._status.SuspendLayout();
            this.SuspendLayout();
            this._view.Dock = System.Windows.Forms.DockStyle.Fill;
            this._view.Location = new System.Drawing.Point(0, 0);
            this._view.Name = "_view";
            this._view.Size = new System.Drawing.Size(1200, 678);
            this._view.TabIndex = 0;
            this._status.Items.AddRange(new System.Windows.Forms.ToolStripItem[] {
            this._update,
            this._gitHub,
            this._switch,
            this._gap,
            this._cost,
            this._kind,
            this._compile,
            this._duration,
            this._cpu,
            this._udf,
            this._waits,
            this._reads,
            this._statements,
            this._missing,
            this._warnings,
            this._version,
            this._zoomOut,
            this._zoomSlider,
            this._zoomIn,
            this._zoom});
            this._status.Location = new System.Drawing.Point(0, 678);
            this._status.Name = "_status";
            this._status.Padding = new System.Windows.Forms.Padding(1, 0, 1, 0);
            this._status.ShowItemToolTips = true;
            this._status.Size = new System.Drawing.Size(1200, 22);
            this._status.SizingGrip = false;
            this._status.TabIndex = 1;
            this._update.Image = global::ExecutionPlan.SSMS.Properties.Resources.UpdateAvailable;
            this._update.IsLink = true;
            this._update.LinkBehavior = System.Windows.Forms.LinkBehavior.HoverUnderline;
            this._update.Name = "_update";
            this._update.Padding = new System.Windows.Forms.Padding(0, 0, 6, 0);
            this._update.Visible = false;
            this._update.Click += new System.EventHandler(this.OnUpdateClick);
            this._gitHub.Image = global::ExecutionPlan.SSMS.Properties.Resources.GitHub;
            this._gitHub.IsLink = true;
            this._gitHub.LinkBehavior = System.Windows.Forms.LinkBehavior.HoverUnderline;
            this._gitHub.Name = "_gitHub";
            this._gitHub.Padding = new System.Windows.Forms.Padding(0, 0, 6, 0);
            this._gitHub.Text = "Execution Plan Viewer for SSMS";
            this._gitHub.Click += new System.EventHandler(this.OnGitHubClick);
            this._switch.Image = global::ExecutionPlan.SSMS.Properties.Resources.Diagram;
            this._switch.IsLink = true;
            this._switch.LinkBehavior = System.Windows.Forms.LinkBehavior.HoverUnderline;
            this._switch.Name = "_switch";
            this._switch.Text = "Show native plan viewer";
            this._switch.Click += new System.EventHandler(this.OnSwitchClick);
            this._gap.Name = "_gap";
            this._gap.Spring = true;
            this._cost.Name = "_cost";
            this._cost.Padding = new System.Windows.Forms.Padding(6, 0, 6, 0);
            this._cost.ToolTipText = "Estimated cost";
            this._cost.Visible = false;
            this._kind.Name = "_kind";
            this._kind.Padding = new System.Windows.Forms.Padding(6, 0, 6, 0);
            this._kind.ToolTipText = "Plan type";
            this._kind.Visible = false;
            this._compile.Name = "_compile";
            this._compile.Padding = new System.Windows.Forms.Padding(6, 0, 6, 0);
            this._compile.ToolTipText = "Compile time";
            this._compile.Visible = false;
            this._duration.Name = "_duration";
            this._duration.Padding = new System.Windows.Forms.Padding(6, 0, 6, 0);
            this._duration.ToolTipText = "Duration time";
            this._duration.Visible = false;
            this._cpu.Name = "_cpu";
            this._cpu.Padding = new System.Windows.Forms.Padding(6, 0, 6, 0);
            this._cpu.ToolTipText = "CPU time";
            this._cpu.Visible = false;
            this._udf.Name = "_udf";
            this._udf.Padding = new System.Windows.Forms.Padding(6, 0, 6, 0);
            this._udf.ToolTipText = "UDFs time";
            this._udf.Visible = false;
            this._waits.Name = "_waits";
            this._waits.Padding = new System.Windows.Forms.Padding(6, 0, 6, 0);
            this._waits.ToolTipText = "Wait time";
            this._waits.Visible = false;
            this._reads.Name = "_reads";
            this._reads.Padding = new System.Windows.Forms.Padding(6, 0, 6, 0);
            this._reads.ToolTipText = "Reads";
            this._reads.Visible = false;
            this._statements.Image = global::ExecutionPlan.SSMS.Properties.Resources.Statements;
            this._statements.Name = "_statements";
            this._statements.Padding = new System.Windows.Forms.Padding(6, 0, 6, 0);
            this._statements.ToolTipText = "Statements";
            this._statements.Visible = false;
            this._missing.Image = global::ExecutionPlan.SSMS.Properties.Resources.MissingIndexes;
            this._missing.Name = "_missing";
            this._missing.Padding = new System.Windows.Forms.Padding(6, 0, 6, 0);
            this._missing.ToolTipText = "Missing indexes";
            this._missing.Visible = false;
            this._warnings.Image = global::ExecutionPlan.SSMS.Properties.Resources.Warnings;
            this._warnings.Name = "_warnings";
            this._warnings.Padding = new System.Windows.Forms.Padding(6, 0, 6, 0);
            this._warnings.ToolTipText = "Warnings";
            this._warnings.Visible = false;
            this._version.Image = global::ExecutionPlan.SSMS.Properties.Resources.Server;
            this._version.Name = "_version";
            this._version.Padding = new System.Windows.Forms.Padding(6, 0, 6, 0);
            this._version.ToolTipText = "Version";
            this._version.Visible = false;
            this._zoomOut.Name = "_zoomOut";
            this._zoomOut.Padding = new System.Windows.Forms.Padding(6, 0, 0, 0);
            this._zoomOut.Text = "\u2212";
            this._zoomOut.ToolTipText = "Zoom out";
            this._zoomOut.Visible = false;
            this._zoomOut.Click += new System.EventHandler(this.OnZoomOutClick);
            this._zoomSlider.Name = "_zoomSlider";
            this._zoomSlider.Size = new System.Drawing.Size(140, 20);
            this._zoomSlider.ToolTipText = "Diagram zoom (Ctrl + wheel over the diagram)";
            this._zoomSlider.Visible = false;
            this._zoomSlider.ZoomChosen += new System.Action<double>(this.OnZoomChosen);
            this._zoomSlider.MouseUp += new System.Windows.Forms.MouseEventHandler(this.OnZoomSliderMouseUp);
            this._zoomIn.Name = "_zoomIn";
            this._zoomIn.Text = "+";
            this._zoomIn.ToolTipText = "Zoom in";
            this._zoomIn.Visible = false;
            this._zoomIn.Click += new System.EventHandler(this.OnZoomInClick);
            this._zoom.Name = "_zoom";
            this._zoom.AutoSize = false;
            this._zoom.Text = "500%";
            this._zoom.ToolTipText = "Diagram zoom; a click offers the presets";
            this._zoom.Visible = false;
            this._zoom.Click += new System.EventHandler(this.OnZoomClick);
            this._settled.Interval = 200;
            this._settled.Tick += new System.EventHandler(this.OnSettled);
            this.Controls.Add(this._view);
            this.Controls.Add(this._status);
            this.Name = "PlanPane";
            this.Size = new System.Drawing.Size(1200, 700);
            this._status.ResumeLayout(false);
            this._status.PerformLayout();
            this.ResumeLayout(false);
            this.PerformLayout();
        }

        #endregion

        private ExecutionPlan.SSMS.PlanView _view;
        private System.Windows.Forms.StatusStrip _status;
        private System.Windows.Forms.ToolStripStatusLabel _update;
        private System.Windows.Forms.ToolStripStatusLabel _gitHub;
        private System.Windows.Forms.ToolStripStatusLabel _switch;
        private System.Windows.Forms.ToolStripStatusLabel _gap;
        private System.Windows.Forms.ToolStripStatusLabel _cost;
        private System.Windows.Forms.ToolStripStatusLabel _kind;
        private System.Windows.Forms.ToolStripStatusLabel _compile;
        private System.Windows.Forms.ToolStripStatusLabel _duration;
        private System.Windows.Forms.ToolStripStatusLabel _cpu;
        private System.Windows.Forms.ToolStripStatusLabel _udf;
        private System.Windows.Forms.ToolStripStatusLabel _waits;
        private System.Windows.Forms.ToolStripStatusLabel _reads;
        private System.Windows.Forms.ToolStripStatusLabel _statements;
        private System.Windows.Forms.ToolStripStatusLabel _missing;
        private System.Windows.Forms.ToolStripStatusLabel _warnings;
        private System.Windows.Forms.ToolStripStatusLabel _version;
        private System.Windows.Forms.ToolStripStatusLabel _zoomOut;
        private ExecutionPlan.SSMS.ZoomSlider _zoomSlider;
        private System.Windows.Forms.ToolStripStatusLabel _zoomIn;
        private System.Windows.Forms.ToolStripStatusLabel _zoom;
        private System.Windows.Forms.Timer _settled;
    }
}
