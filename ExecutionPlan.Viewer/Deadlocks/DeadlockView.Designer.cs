namespace ExecutionPlan.Viewer
{
    partial class DeadlockView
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
            this.components = new System.ComponentModel.Container();
            DevExpress.XtraBars.Docking.CustomHeaderButtonImageOptions customHeaderButtonImageOptions1 = new DevExpress.XtraBars.Docking.CustomHeaderButtonImageOptions();
            DevExpress.Utils.SerializableAppearanceObject serializableAppearanceObject1 = new DevExpress.Utils.SerializableAppearanceObject();
            DevExpress.XtraBars.Docking.CustomHeaderButtonImageOptions customHeaderButtonImageOptions3 = new DevExpress.XtraBars.Docking.CustomHeaderButtonImageOptions();
            DevExpress.Utils.SerializableAppearanceObject serializableAppearanceObject3 = new DevExpress.Utils.SerializableAppearanceObject();
            DevExpress.XtraBars.Docking.CustomHeaderButtonImageOptions customHeaderButtonImageOptions4 = new DevExpress.XtraBars.Docking.CustomHeaderButtonImageOptions();
            DevExpress.Utils.SerializableAppearanceObject serializableAppearanceObject4 = new DevExpress.Utils.SerializableAppearanceObject();
            DevExpress.XtraBars.Docking.CustomHeaderButtonImageOptions customHeaderButtonImageOptions5 = new DevExpress.XtraBars.Docking.CustomHeaderButtonImageOptions();
            DevExpress.Utils.SerializableAppearanceObject serializableAppearanceObject5 = new DevExpress.Utils.SerializableAppearanceObject();
            DevExpress.XtraBars.Docking.CustomHeaderButtonImageOptions customHeaderButtonImageOptions6 = new DevExpress.XtraBars.Docking.CustomHeaderButtonImageOptions();
            DevExpress.Utils.SerializableAppearanceObject serializableAppearanceObject6 = new DevExpress.Utils.SerializableAppearanceObject();
            DevExpress.XtraBars.Docking.CustomHeaderButtonImageOptions customHeaderButtonImageOptions7 = new DevExpress.XtraBars.Docking.CustomHeaderButtonImageOptions();
            DevExpress.Utils.SerializableAppearanceObject serializableAppearanceObject7 = new DevExpress.Utils.SerializableAppearanceObject();
            DevExpress.XtraBars.Docking.CustomHeaderButtonImageOptions customHeaderButtonImageOptions8 = new DevExpress.XtraBars.Docking.CustomHeaderButtonImageOptions();
            DevExpress.Utils.SerializableAppearanceObject serializableAppearanceObject8 = new DevExpress.Utils.SerializableAppearanceObject();
            DevExpress.XtraBars.Docking.CustomHeaderButtonImageOptions customHeaderButtonImageOptions9 = new DevExpress.XtraBars.Docking.CustomHeaderButtonImageOptions();
            DevExpress.Utils.SerializableAppearanceObject serializableAppearanceObject9 = new DevExpress.Utils.SerializableAppearanceObject();
            DevExpress.XtraBars.Docking.CustomHeaderButtonImageOptions customHeaderButtonImageOptions10 = new DevExpress.XtraBars.Docking.CustomHeaderButtonImageOptions();
            DevExpress.Utils.SerializableAppearanceObject serializableAppearanceObject10 = new DevExpress.Utils.SerializableAppearanceObject();
            this._dockHost = new System.Windows.Forms.UserControl();
            this._dock = new DevExpress.XtraBars.Docking.DockManager(this.components);
            this._dockTips = new DevExpress.Utils.ToolTipController(this.components);
            this._dockController = new DevExpress.XtraBars.BarAndDockingController(this.components);
            this._playTimer = new System.Windows.Forms.Timer(this.components);
            this._rootGroup = new DevExpress.XtraBars.Docking.DockPanel();
            this._sessionsPanel = new DevExpress.XtraBars.Docking.DockPanel();
            this._sessionsPanelContainer = new DevExpress.XtraBars.Docking.ControlContainer();
            this._grid = new ExecutionPlan.Viewer.DeadlockGrid();
            this._bottomGroup = new DevExpress.XtraBars.Docking.DockPanel();
            this._graphPanel = new DevExpress.XtraBars.Docking.DockPanel();
            this._graphPanelContainer = new DevExpress.XtraBars.Docking.ControlContainer();
            this._graph = new ExecutionPlan.Viewer.DeadlockGraphView();
            this._planGroup = new DevExpress.XtraBars.Docking.DockPanel();
            this._planPanel = new DevExpress.XtraBars.Docking.DockPanel();
            this._indexesPanel = new DevExpress.XtraBars.Docking.DockPanel();
            this._indexesPanelContainer = new DevExpress.XtraBars.Docking.ControlContainer();
            this._indexes = new ExecutionPlan.Viewer.IndexesGrid();
            this._planPanelContainer = new DevExpress.XtraBars.Docking.ControlContainer();
            this._diagram = new ExecutionPlan.Render.DiagramView();
            this._dockHost.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)(this._dock)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this._dockController)).BeginInit();
            this._rootGroup.SuspendLayout();
            this._sessionsPanel.SuspendLayout();
            this._sessionsPanelContainer.SuspendLayout();
            this._bottomGroup.SuspendLayout();
            this._graphPanel.SuspendLayout();
            this._graphPanelContainer.SuspendLayout();
            this._planGroup.SuspendLayout();
            this._planPanel.SuspendLayout();
            this._indexesPanel.SuspendLayout();
            this._indexesPanelContainer.SuspendLayout();
            this._planPanelContainer.SuspendLayout();
            this.SuspendLayout();
            //
            // _dockHost
            //
            this._dockHost.Controls.Add(this._rootGroup);
            this._dockHost.Dock = System.Windows.Forms.DockStyle.Fill;
            this._dockHost.Location = new System.Drawing.Point(0, 0);
            this._dockHost.Name = "_dockHost";
            this._dockHost.Size = new System.Drawing.Size(1600, 900);
            this._dockHost.TabIndex = 0;
            //
            // _dock
            //
            this._dock.Controller = this._dockController;
            this._dock.DockingOptions.AllowDockToCenter = DevExpress.Utils.DefaultBoolean.True;
            this._dock.DockingOptions.ShowAutoHideButton = false;
            this._dock.DockingOptions.ShowCaptionImage = true;
            this._dock.DockingOptions.ShowMaximizeButton = false;
            this._dock.DockMode = DevExpress.XtraBars.Docking.Helpers.DockMode.VS2005;
            this._dock.Form = this._dockHost;
            this._dock.RootPanels.AddRange(new DevExpress.XtraBars.Docking.DockPanel[] {
            this._rootGroup});
            this._dock.ToolTipController = this._dockTips;
            this._dock.EndDocking += new DevExpress.XtraBars.Docking.EndDockingEventHandler(this.OnLayoutChanged);
            this._dock.EndSizing += new DevExpress.XtraBars.Docking.EndSizingEventHandler(this.OnLayoutChanged);
            //
            // _dockController
            //
            this._dockController.AppearancesDocking.FloatFormCaption.Options.UseFont = true;
            this._dockController.AppearancesDocking.FloatFormCaptionActive.Options.UseFont = true;
            this._dockController.AppearancesDocking.PanelCaption.Options.UseFont = true;
            this._dockController.AppearancesDocking.PanelCaptionActive.Options.UseFont = true;
            this._dockController.PropertiesBar.AllowLinkLighting = false;
            //
            // _playTimer
            //
            this._playTimer.Interval = 1000;
            this._playTimer.Tick += new System.EventHandler(this.OnPlayTick);
            //
            // _rootGroup
            //
            this._rootGroup.Controls.Add(this._sessionsPanel);
            this._rootGroup.Controls.Add(this._bottomGroup);
            this._rootGroup.Dock = DevExpress.XtraBars.Docking.DockingStyle.Fill;
            this._rootGroup.DockVertical = DevExpress.Utils.DefaultBoolean.False;
            this._rootGroup.ID = new System.Guid("a3c9b1de-0f47-4c7a-9a52-6d0e1f8b2c71");
            this._rootGroup.Location = new System.Drawing.Point(0, 0);
            this._rootGroup.Name = "_rootGroup";
            this._rootGroup.OriginalSize = new System.Drawing.Size(1600, 900);
            this._rootGroup.Size = new System.Drawing.Size(1600, 900);
            this._rootGroup.Text = "Deadlock";
            //
            // _sessionsPanel
            //
            this._sessionsPanel.Controls.Add(this._sessionsPanelContainer);
            this._sessionsPanel.CustomHeaderButtons.AddRange(new DevExpress.XtraBars.Docking2010.IButton[] {
            new DevExpress.XtraBars.Docking.CustomHeaderButton("By session", false, customHeaderButtonImageOptions1, DevExpress.XtraBars.Docking2010.ButtonStyle.CheckButton, "By session: a row for each session; released, a row for each owner and waiter, grouped by lock", -1, true, null, true, true, true, serializableAppearanceObject1, "Session", -1),
            new DevExpress.XtraBars.Docking.CustomHeaderButton("Connection", false, customHeaderButtonImageOptions6, DevExpress.XtraBars.Docking2010.ButtonStyle.PushButton, "Connect to the server of the deadlock: a session clicked shows its statement\'s plan from the cache", -1, true, null, true, false, true, serializableAppearanceObject6, "Connection", -1),
            new DevExpress.XtraBars.Docking.CustomHeaderButton("Clear filter", false, customHeaderButtonImageOptions7, DevExpress.XtraBars.Docking2010.ButtonStyle.PushButton, "Clear filter", -1, true, null, true, false, false, serializableAppearanceObject7, "ClearFilter", -1),
            new DevExpress.XtraBars.Docking.CustomHeaderButton("Filter", true, customHeaderButtonImageOptions8, DevExpress.XtraBars.Docking2010.ButtonStyle.PushButton, "", -1, true, null, true, false, true, serializableAppearanceObject8, "Filter", -1)});
            this._sessionsPanel.Dock = DevExpress.XtraBars.Docking.DockingStyle.Fill;
            this._sessionsPanel.ID = new System.Guid("5b7e2d90-8c13-4f6e-b0a4-2f9d7c3e1a85");
            this._sessionsPanel.Location = new System.Drawing.Point(0, 0);
            this._sessionsPanel.Name = "_sessionsPanel";
            this._sessionsPanel.Options.ShowCloseButton = false;
            this._sessionsPanel.OriginalSize = new System.Drawing.Size(1600, 220);
            this._sessionsPanel.Size = new System.Drawing.Size(1600, 220);
            this._sessionsPanel.Text = "Sessions";
            this._sessionsPanel.CustomButtonClick += new DevExpress.XtraBars.Docking2010.ButtonEventHandler(this.OnSessionsButtonClick);
            this._sessionsPanel.CustomButtonChecked += new DevExpress.XtraBars.Docking2010.ButtonEventHandler(this.OnGroupingChecked);
            this._sessionsPanel.CustomButtonUnchecked += new DevExpress.XtraBars.Docking2010.ButtonEventHandler(this.OnGroupingChecked);
            //
            // _sessionsPanelContainer
            //
            this._sessionsPanelContainer.Controls.Add(this._grid);
            this._sessionsPanelContainer.Location = new System.Drawing.Point(3, 26);
            this._sessionsPanelContainer.Name = "_sessionsPanelContainer";
            this._sessionsPanelContainer.Size = new System.Drawing.Size(1594, 191);
            this._sessionsPanelContainer.TabIndex = 0;
            //
            // _grid
            //
            this._grid.Dock = System.Windows.Forms.DockStyle.Fill;
            this._grid.Location = new System.Drawing.Point(0, 0);
            this._grid.Name = "_grid";
            this._grid.Padding = new System.Windows.Forms.Padding(1);
            this._grid.Size = new System.Drawing.Size(1594, 191);
            this._grid.TabIndex = 0;
            this._grid.SessionSelected += new System.Action<ExecutionPlan.Core.Deadlocks.DeadlockSession>(this.OnSessionSelected);
            //
            // _bottomGroup
            //
            this._bottomGroup.Controls.Add(this._graphPanel);
            this._bottomGroup.Controls.Add(this._planGroup);
            this._bottomGroup.Dock = DevExpress.XtraBars.Docking.DockingStyle.Fill;
            this._bottomGroup.DockVertical = DevExpress.Utils.DefaultBoolean.True;
            this._bottomGroup.ID = new System.Guid("c4d8e2f1-3a6b-4e9c-8b17-5f0a2d6c9e43");
            this._bottomGroup.Location = new System.Drawing.Point(0, 220);
            this._bottomGroup.Name = "_bottomGroup";
            this._bottomGroup.OriginalSize = new System.Drawing.Size(1600, 680);
            this._bottomGroup.Size = new System.Drawing.Size(1600, 680);
            this._bottomGroup.Text = "Graph and plan";
            //
            // _graphPanel
            //
            this._graphPanel.Controls.Add(this._graphPanelContainer);
            this._graphPanel.CustomHeaderButtons.AddRange(new DevExpress.XtraBars.Docking2010.IButton[] {
            new DevExpress.XtraBars.Docking.CustomHeaderButton("Next", false, customHeaderButtonImageOptions3, DevExpress.XtraBars.Docking2010.ButtonStyle.PushButton, "Next step", -1, true, null, true, false, true, serializableAppearanceObject3, "Next", -1),
            new DevExpress.XtraBars.Docking.CustomHeaderButton("Play", false, customHeaderButtonImageOptions4, DevExpress.XtraBars.Docking2010.ButtonStyle.PushButton, "Play: a step a second", -1, true, null, true, false, true, serializableAppearanceObject4, "Play", -1),
            new DevExpress.XtraBars.Docking.CustomHeaderButton("Previous", false, customHeaderButtonImageOptions5, DevExpress.XtraBars.Docking2010.ButtonStyle.PushButton, "Previous step", -1, true, null, true, false, true, serializableAppearanceObject5, "Previous", -1)});
            this._graphPanel.Dock = DevExpress.XtraBars.Docking.DockingStyle.Fill;
            this._graphPanel.ID = new System.Guid("e81f4a36-72bd-4d05-a6c8-93b5d20e7f14");
            this._graphPanel.Location = new System.Drawing.Point(0, 0);
            this._graphPanel.Name = "_graphPanel";
            this._graphPanel.Options.ShowCloseButton = false;
            this._graphPanel.OriginalSize = new System.Drawing.Size(640, 680);
            this._graphPanel.Size = new System.Drawing.Size(640, 680);
            this._graphPanel.Text = "Deadlock graph";
            this._graphPanel.CustomButtonClick += new DevExpress.XtraBars.Docking2010.ButtonEventHandler(this.OnGraphButtonClick);
            //
            // _graphPanelContainer
            //
            this._graphPanelContainer.Controls.Add(this._graph);
            this._graphPanelContainer.Location = new System.Drawing.Point(3, 26);
            this._graphPanelContainer.Name = "_graphPanelContainer";
            this._graphPanelContainer.Size = new System.Drawing.Size(634, 651);
            this._graphPanelContainer.TabIndex = 0;
            //
            // _graph
            //
            this._graph.Dock = System.Windows.Forms.DockStyle.Fill;
            this._graph.Location = new System.Drawing.Point(0, 0);
            this._graph.Name = "_graph";
            this._graph.Size = new System.Drawing.Size(634, 651);
            this._graph.TabIndex = 0;
            this._graph.SessionClicked += new System.Action<ExecutionPlan.Core.Deadlocks.DeadlockSession>(this.OnSessionClicked);
            this._graph.StepClicked += new System.Action<int>(this.OnStepClicked);
            //
            // _planGroup
            //
            this._planGroup.Controls.Add(this._planPanel);
            this._planGroup.Controls.Add(this._indexesPanel);
            this._planGroup.Dock = DevExpress.XtraBars.Docking.DockingStyle.Fill;
            this._planGroup.DockVertical = DevExpress.Utils.DefaultBoolean.False;
            this._planGroup.ID = new System.Guid("5b1e7d93-8c2a-4f60-a4d1-2e9f0c7b6a58");
            this._planGroup.Location = new System.Drawing.Point(640, 0);
            this._planGroup.Name = "_planGroup";
            this._planGroup.OriginalSize = new System.Drawing.Size(960, 680);
            this._planGroup.Size = new System.Drawing.Size(960, 680);
            this._planGroup.Text = "Plan and indexes";
            //
            // _planPanel
            //
            this._planPanel.Controls.Add(this._planPanelContainer);
            this._planPanel.Dock = DevExpress.XtraBars.Docking.DockingStyle.Fill;
            this._planPanel.ID = new System.Guid("7e2b9c50-d1f4-4a83-96e5-0b3c8f2a71d6");
            this._planPanel.Location = new System.Drawing.Point(0, 0);
            this._planPanel.Name = "_planPanel";
            this._planPanel.Options.ShowCloseButton = false;
            this._planPanel.OriginalSize = new System.Drawing.Size(960, 440);
            this._planPanel.Size = new System.Drawing.Size(960, 440);
            this._planPanel.Text = "Plan";
            //
            // _planPanelContainer
            //
            this._planPanelContainer.Controls.Add(this._diagram);
            this._planPanelContainer.Location = new System.Drawing.Point(3, 26);
            this._planPanelContainer.Name = "_planPanelContainer";
            this._planPanelContainer.Size = new System.Drawing.Size(954, 411);
            this._planPanelContainer.TabIndex = 0;
            //
            // _diagram
            //
            this._diagram.Dock = System.Windows.Forms.DockStyle.Fill;
            this._diagram.Location = new System.Drawing.Point(0, 0);
            this._diagram.Name = "_diagram";
            this._diagram.Size = new System.Drawing.Size(954, 411);
            this._diagram.TabIndex = 0;
            this._diagram.MenuRequested += new System.Action<System.Drawing.Point>(this.OnDiagramMenuRequested);
            this._diagram.NodeClicked += new System.Action<int, int>(this.OnDiagramNodeClicked);
            //
            // _indexesPanel
            //
            this._indexesPanel.Controls.Add(this._indexesPanelContainer);
            this._indexesPanel.CustomHeaderButtons.AddRange(new DevExpress.XtraBars.Docking2010.IButton[] {
            new DevExpress.XtraBars.Docking.CustomHeaderButton("Clear filter", false, customHeaderButtonImageOptions9, DevExpress.XtraBars.Docking2010.ButtonStyle.PushButton, "Clear filter", -1, true, null, true, false, false, serializableAppearanceObject9, "ClearFilter", -1),
            new DevExpress.XtraBars.Docking.CustomHeaderButton("Filter", true, customHeaderButtonImageOptions10, DevExpress.XtraBars.Docking2010.ButtonStyle.PushButton, "", -1, true, null, true, false, true, serializableAppearanceObject10, "Filter", -1)});
            this._indexesPanel.Dock = DevExpress.XtraBars.Docking.DockingStyle.Fill;
            this._indexesPanel.ID = new System.Guid("a9d3f6c2-47e8-4b15-9c0a-6f2d8e1b3c74");
            this._indexesPanel.Location = new System.Drawing.Point(0, 440);
            this._indexesPanel.Name = "_indexesPanel";
            this._indexesPanel.Options.ShowCloseButton = false;
            this._indexesPanel.OriginalSize = new System.Drawing.Size(960, 240);
            this._indexesPanel.Size = new System.Drawing.Size(960, 240);
            this._indexesPanel.Text = "Indexes";
            //
            // _indexesPanelContainer
            //
            this._indexesPanelContainer.Controls.Add(this._indexes);
            this._indexesPanelContainer.Location = new System.Drawing.Point(3, 26);
            this._indexesPanelContainer.Name = "_indexesPanelContainer";
            this._indexesPanelContainer.Size = new System.Drawing.Size(954, 211);
            this._indexesPanelContainer.TabIndex = 0;
            //
            // _indexes
            //
            this._indexes.Dock = System.Windows.Forms.DockStyle.Fill;
            this._indexes.Location = new System.Drawing.Point(0, 0);
            this._indexes.Name = "_indexes";
            this._indexes.Padding = new System.Windows.Forms.Padding(1);
            this._indexes.Size = new System.Drawing.Size(954, 211);
            this._indexes.TabIndex = 0;
            //
            // DeadlockView
            //
            this.Controls.Add(this._dockHost);
            this.Name = "DeadlockView";
            this.Size = new System.Drawing.Size(1600, 900);
            this._dockHost.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)(this._dock)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this._dockController)).EndInit();
            this._rootGroup.ResumeLayout(false);
            this._sessionsPanel.ResumeLayout(false);
            this._sessionsPanelContainer.ResumeLayout(false);
            this._bottomGroup.ResumeLayout(false);
            this._graphPanel.ResumeLayout(false);
            this._graphPanelContainer.ResumeLayout(false);
            this._planGroup.ResumeLayout(false);
            this._planPanel.ResumeLayout(false);
            this._indexesPanel.ResumeLayout(false);
            this._indexesPanelContainer.ResumeLayout(false);
            this._planPanelContainer.ResumeLayout(false);
            this.ResumeLayout(false);

        }

        #endregion

        private System.Windows.Forms.UserControl _dockHost;
        private DevExpress.XtraBars.Docking.DockManager _dock;
        private DevExpress.Utils.ToolTipController _dockTips;
        private DevExpress.XtraBars.BarAndDockingController _dockController;
        private System.Windows.Forms.Timer _playTimer;
        private DevExpress.XtraBars.Docking.DockPanel _rootGroup;
        private DevExpress.XtraBars.Docking.DockPanel _sessionsPanel;
        private DevExpress.XtraBars.Docking.ControlContainer _sessionsPanelContainer;
        private DeadlockGrid _grid;
        private DevExpress.XtraBars.Docking.DockPanel _graphPanel;
        private DevExpress.XtraBars.Docking.ControlContainer _graphPanelContainer;
        private DeadlockGraphView _graph;
        private DevExpress.XtraBars.Docking.DockPanel _bottomGroup;
        private DevExpress.XtraBars.Docking.DockPanel _planPanel;
        private DevExpress.XtraBars.Docking.ControlContainer _planPanelContainer;
        private ExecutionPlan.Render.DiagramView _diagram;
        private DevExpress.XtraBars.Docking.DockPanel _planGroup;
        private DevExpress.XtraBars.Docking.DockPanel _indexesPanel;
        private DevExpress.XtraBars.Docking.ControlContainer _indexesPanelContainer;
        private IndexesGrid _indexes;
    }
}
