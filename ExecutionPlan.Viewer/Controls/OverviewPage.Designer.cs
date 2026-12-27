namespace ExecutionPlan.Viewer
{
    partial class OverviewPage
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
            System.ComponentModel.ComponentResourceManager resources = new System.ComponentModel.ComponentResourceManager(typeof(OverviewPage));
            this._startPanel = new DevExpress.XtraEditors.PanelControl();
            this._logo = new DevExpress.XtraEditors.PictureEdit();
            this._logoTitle = new DevExpress.XtraEditors.LabelControl();
            this._logoSubtitle = new DevExpress.XtraEditors.LabelControl();
            this._logoTarget = new DevExpress.XtraEditors.LabelControl();
            this._openButton = new DevExpress.XtraEditors.SimpleButton();
            this._pasteButton = new DevExpress.XtraEditors.SimpleButton();
            this._serverButton = new DevExpress.XtraEditors.SimpleButton();
            this._statsButton = new DevExpress.XtraEditors.SimpleButton();
            this._recentHeader = new DevExpress.XtraEditors.LabelControl();
            this._recentClear = new DevExpress.XtraEditors.LabelControl();
            this._recentList = new DevExpress.XtraEditors.ListBoxControl();
            this._recentTips = new DevExpress.Utils.ToolTipController(this.components);
            this._recentEmpty = new DevExpress.XtraEditors.LabelControl();
            this._footer = new DevExpress.XtraEditors.PanelControl();
            this._footerLine = new DevExpress.XtraEditors.PanelControl();
            this._copyright = new DevExpress.XtraEditors.LabelControl();
            this._version = new DevExpress.XtraEditors.LabelControl();
            this._gitHub = new DevExpress.XtraEditors.LabelControl();
            this._linkedIn = new DevExpress.XtraEditors.LabelControl();
            this._startPanelEdge = new DevExpress.XtraEditors.PanelControl();
            this._grid = new ExecutionPlan.Viewer.OverviewGrid();
            ((System.ComponentModel.ISupportInitialize)(this._startPanel)).BeginInit();
            this._startPanel.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)(this._logo.Properties)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this._recentList)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this._footer)).BeginInit();
            this._footer.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)(this._footerLine)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this._startPanelEdge)).BeginInit();
            this.SuspendLayout();
            // 
            // _startPanel
            // 
            this._startPanel.Appearance.BackColor = System.Drawing.Color.FromArgb(((int)(((byte)(243)))), ((int)(((byte)(243)))), ((int)(((byte)(243)))));
            this._startPanel.Appearance.Options.UseBackColor = true;
            this._startPanel.BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder;
            this._startPanel.Controls.Add(this._logo);
            this._startPanel.Controls.Add(this._logoTitle);
            this._startPanel.Controls.Add(this._logoSubtitle);
            this._startPanel.Controls.Add(this._logoTarget);
            this._startPanel.Controls.Add(this._openButton);
            this._startPanel.Controls.Add(this._pasteButton);
            this._startPanel.Controls.Add(this._serverButton);
            this._startPanel.Controls.Add(this._statsButton);
            this._startPanel.Controls.Add(this._recentHeader);
            this._startPanel.Controls.Add(this._recentClear);
            this._startPanel.Controls.Add(this._recentList);
            this._startPanel.Controls.Add(this._recentEmpty);
            this._startPanel.Controls.Add(this._footer);
            this._startPanel.Controls.Add(this._startPanelEdge);
            this._startPanel.Dock = System.Windows.Forms.DockStyle.Left;
            this._startPanel.Location = new System.Drawing.Point(0, 0);
            this._startPanel.Name = "_startPanel";
            this._startPanel.Size = new System.Drawing.Size(280, 500);
            this._startPanel.TabIndex = 0;
            this._startPanel.Resize += new System.EventHandler(this.OnStartPanelResize);
            // 
            // _logo
            // 
            this._logo.Location = new System.Drawing.Point(14, 23);
            this._logo.Name = "_logo";
            this._logo.Properties.AllowFocused = false;
            this._logo.Properties.Appearance.BackColor = System.Drawing.Color.Transparent;
            this._logo.Properties.Appearance.Options.UseBackColor = true;
            this._logo.Properties.BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder;
            this._logo.Properties.ReadOnly = true;
            this._logo.Properties.ShowMenu = false;
            this._logo.Properties.SizeMode = DevExpress.XtraEditors.Controls.PictureSizeMode.Zoom;
            this._logo.Size = new System.Drawing.Size(62, 53);
            this._logo.TabIndex = 0;
            // 
            // _logoTitle
            // 
            this._logoTitle.Appearance.Font = new System.Drawing.Font("Segoe UI", 16F);
            this._logoTitle.Appearance.ForeColor = System.Drawing.Color.FromArgb(((int)(((byte)(30)))), ((int)(((byte)(30)))), ((int)(((byte)(30)))));
            this._logoTitle.Appearance.Options.UseFont = true;
            this._logoTitle.Appearance.Options.UseForeColor = true;
            this._logoTitle.Location = new System.Drawing.Point(89, 19);
            this._logoTitle.Name = "_logoTitle";
            this._logoTitle.Size = new System.Drawing.Size(136, 30);
            this._logoTitle.TabIndex = 12;
            this._logoTitle.Text = "Execution Plan";
            // 
            // _logoSubtitle
            // 
            this._logoSubtitle.Appearance.Font = new System.Drawing.Font("Segoe UI", 15F);
            this._logoSubtitle.Appearance.ForeColor = System.Drawing.Color.FromArgb(((int)(((byte)(30)))), ((int)(((byte)(30)))), ((int)(((byte)(30)))));
            this._logoSubtitle.Appearance.Options.UseFont = true;
            this._logoSubtitle.Appearance.Options.UseForeColor = true;
            this._logoSubtitle.Location = new System.Drawing.Point(89, 46);
            this._logoSubtitle.Name = "_logoSubtitle";
            this._logoSubtitle.Size = new System.Drawing.Size(58, 28);
            this._logoSubtitle.TabIndex = 13;
            this._logoSubtitle.Text = "Viewer";
            // 
            // _logoTarget
            // 
            this._logoTarget.Appearance.Font = new System.Drawing.Font("Segoe UI", 10F);
            this._logoTarget.Appearance.ForeColor = System.Drawing.Color.FromArgb(((int)(((byte)(110)))), ((int)(((byte)(110)))), ((int)(((byte)(110)))));
            this._logoTarget.Appearance.Options.UseFont = true;
            this._logoTarget.Appearance.Options.UseForeColor = true;
            this._logoTarget.Location = new System.Drawing.Point(153, 55);
            this._logoTarget.Name = "_logoTarget";
            this._logoTarget.Size = new System.Drawing.Size(91, 17);
            this._logoTarget.TabIndex = 14;
            this._logoTarget.Text = "for SQL Server";
            // 
            // _openButton
            // 
            this._openButton.AllowFocus = false;
            this._openButton.Appearance.Font = new System.Drawing.Font("Segoe UI", 10F);
            this._openButton.Appearance.Options.UseFont = true;
            this._openButton.Appearance.Options.UseTextOptions = true;
            this._openButton.Appearance.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Near;
            this._openButton.ImageOptions.SvgImage = ((DevExpress.Utils.Svg.SvgImage)(resources.GetObject("_openButton.ImageOptions.SvgImage")));
            this._openButton.ImageOptions.ImageToTextAlignment = DevExpress.XtraEditors.ImageAlignToText.LeftCenter;
            this._openButton.ImageOptions.ImageToTextIndent = 8;
            this._openButton.ImageOptions.SvgImageSize = new System.Drawing.Size(16, 16);
            this._openButton.Location = new System.Drawing.Point(14, 105);
            this._openButton.Name = "_openButton";
            this._openButton.Padding = new System.Windows.Forms.Padding(10, 0, 0, 0);
            this._openButton.Size = new System.Drawing.Size(252, 36);
            this._openButton.TabIndex = 1;
            this._openButton.Tag = "Ctrl+O";
            this._openButton.Text = "Open...";
            this._openButton.Click += new System.EventHandler(this.OnOpenClick);
            this._openButton.Paint += new System.Windows.Forms.PaintEventHandler(this.OnButtonPaint);
            // 
            // _pasteButton
            // 
            this._pasteButton.AllowFocus = false;
            this._pasteButton.Appearance.Font = new System.Drawing.Font("Segoe UI", 10F);
            this._pasteButton.Appearance.Options.UseFont = true;
            this._pasteButton.Appearance.Options.UseTextOptions = true;
            this._pasteButton.Appearance.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Near;
            this._pasteButton.ImageOptions.SvgImage = ((DevExpress.Utils.Svg.SvgImage)(resources.GetObject("_pasteButton.ImageOptions.SvgImage")));
            this._pasteButton.ImageOptions.ImageToTextAlignment = DevExpress.XtraEditors.ImageAlignToText.LeftCenter;
            this._pasteButton.ImageOptions.ImageToTextIndent = 8;
            this._pasteButton.ImageOptions.SvgImageSize = new System.Drawing.Size(16, 16);
            this._pasteButton.Location = new System.Drawing.Point(14, 149);
            this._pasteButton.Name = "_pasteButton";
            this._pasteButton.Padding = new System.Windows.Forms.Padding(10, 0, 0, 0);
            this._pasteButton.Size = new System.Drawing.Size(252, 36);
            this._pasteButton.TabIndex = 2;
            this._pasteButton.Tag = "Ctrl+V";
            this._pasteButton.Text = "Paste from clipboard";
            this._pasteButton.Click += new System.EventHandler(this.OnPasteClick);
            this._pasteButton.Paint += new System.Windows.Forms.PaintEventHandler(this.OnButtonPaint);
            // 
            // _serverButton
            // 
            this._serverButton.AllowFocus = false;
            this._serverButton.Appearance.Font = new System.Drawing.Font("Segoe UI", 10F);
            this._serverButton.Appearance.Options.UseFont = true;
            this._serverButton.Appearance.Options.UseTextOptions = true;
            this._serverButton.Appearance.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Near;
            this._serverButton.ImageOptions.SvgImage = ((DevExpress.Utils.Svg.SvgImage)(resources.GetObject("_serverButton.ImageOptions.SvgImage")));
            this._serverButton.ImageOptions.ImageToTextAlignment = DevExpress.XtraEditors.ImageAlignToText.LeftCenter;
            this._serverButton.ImageOptions.ImageToTextIndent = 8;
            this._serverButton.ImageOptions.SvgImageSize = new System.Drawing.Size(16, 16);
            this._serverButton.Location = new System.Drawing.Point(14, 193);
            this._serverButton.Name = "_serverButton";
            this._serverButton.Padding = new System.Windows.Forms.Padding(10, 0, 0, 0);
            this._serverButton.Size = new System.Drawing.Size(252, 36);
            this._serverButton.TabIndex = 3;
            this._serverButton.Tag = "Ctrl+E";
            this._serverButton.Text = "Connect to server...";
            this._serverButton.Click += new System.EventHandler(this.OnServerClick);
            this._serverButton.Paint += new System.Windows.Forms.PaintEventHandler(this.OnButtonPaint);
            // 
            // _statsButton
            // 
            this._statsButton.AllowFocus = false;
            this._statsButton.Appearance.Font = new System.Drawing.Font("Segoe UI", 10F);
            this._statsButton.Appearance.Options.UseFont = true;
            this._statsButton.Appearance.Options.UseTextOptions = true;
            this._statsButton.Appearance.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Near;
            this._statsButton.ImageOptions.SvgImage = ((DevExpress.Utils.Svg.SvgImage)(resources.GetObject("_statsButton.ImageOptions.SvgImage")));
            this._statsButton.ImageOptions.ImageToTextAlignment = DevExpress.XtraEditors.ImageAlignToText.LeftCenter;
            this._statsButton.ImageOptions.ImageToTextIndent = 8;
            this._statsButton.ImageOptions.SvgImageSize = new System.Drawing.Size(16, 16);
            this._statsButton.Location = new System.Drawing.Point(14, 237);
            this._statsButton.Name = "_statsButton";
            this._statsButton.Padding = new System.Windows.Forms.Padding(10, 0, 0, 0);
            this._statsButton.Size = new System.Drawing.Size(252, 36);
            this._statsButton.TabIndex = 5;
            this._statsButton.Tag = "Ctrl+R";
            this._statsButton.Text = "Get execution stats...";
            this._statsButton.Click += new System.EventHandler(this.OnStatsClick);
            this._statsButton.Paint += new System.Windows.Forms.PaintEventHandler(this.OnButtonPaint);
            // 
            // _recentHeader
            // 
            this._recentHeader.Appearance.Font = new System.Drawing.Font("Segoe UI", 13F);
            this._recentHeader.Appearance.ForeColor = System.Drawing.Color.FromArgb(((int)(((byte)(30)))), ((int)(((byte)(30)))), ((int)(((byte)(30)))));
            this._recentHeader.Appearance.Options.UseFont = true;
            this._recentHeader.Appearance.Options.UseForeColor = true;
            this._recentHeader.Location = new System.Drawing.Point(14, 301);
            this._recentHeader.Name = "_recentHeader";
            this._recentHeader.Size = new System.Drawing.Size(86, 23);
            this._recentHeader.TabIndex = 6;
            this._recentHeader.Text = "Recent files";
            // 
            // _recentClear
            // 
            this._recentClear.Cursor = System.Windows.Forms.Cursors.Hand;
            this._recentClear.ImageOptions.SvgImage = ((DevExpress.Utils.Svg.SvgImage)(resources.GetObject("_recentClear.ImageOptions.SvgImage")));
            this._recentClear.ImageOptions.SvgImageSize = new System.Drawing.Size(16, 16);
            this._recentClear.Location = new System.Drawing.Point(244, 305);
            this._recentClear.Name = "_recentClear";
            this._recentClear.Size = new System.Drawing.Size(16, 16);
            this._recentClear.TabIndex = 7;
            this._recentClear.Click += new System.EventHandler(this.OnRecentClearClick);
            // 
            // _recentList
            // 
            this._recentList.Appearance.BackColor = System.Drawing.Color.FromArgb(((int)(((byte)(243)))), ((int)(((byte)(243)))), ((int)(((byte)(243)))));
            this._recentList.Appearance.Options.UseBackColor = true;
            this._recentList.BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder;
            this._recentList.Cursor = System.Windows.Forms.Cursors.Hand;
            this._recentList.ItemHeight = 40;
            this._recentList.Location = new System.Drawing.Point(8, 331);
            this._recentList.Name = "_recentList";
            this._recentList.Size = new System.Drawing.Size(264, 124);
            this._recentList.TabIndex = 8;
            this._recentList.ToolTipController = this._recentTips;
            this._recentList.DrawItem += new DevExpress.XtraEditors.ListBoxDrawItemEventHandler(this.OnRecentDrawItem);
            this._recentList.KeyDown += new System.Windows.Forms.KeyEventHandler(this.OnRecentKeyDown);
            this._recentList.MouseClick += new System.Windows.Forms.MouseEventHandler(this.OnRecentMouseClick);
            this._recentList.MouseLeave += new System.EventHandler(this.OnRecentMouseLeave);
            this._recentList.MouseMove += new System.Windows.Forms.MouseEventHandler(this.OnRecentMouseMove);
            // 
            // _recentTips
            // 
            this._recentTips.GetActiveObjectInfo += new DevExpress.Utils.ToolTipControllerGetActiveObjectInfoEventHandler(this.OnRecentTip);
            // 
            // _recentEmpty
            // 
            this._recentEmpty.Appearance.ForeColor = System.Drawing.Color.FromArgb(((int)(((byte)(110)))), ((int)(((byte)(110)))), ((int)(((byte)(110)))));
            this._recentEmpty.Appearance.Options.UseForeColor = true;
            this._recentEmpty.Appearance.Options.UseTextOptions = true;
            this._recentEmpty.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;
            this._recentEmpty.AutoSizeMode = DevExpress.XtraEditors.LabelAutoSizeMode.Vertical;
            this._recentEmpty.Location = new System.Drawing.Point(14, 354);
            this._recentEmpty.Name = "_recentEmpty";
            this._recentEmpty.Size = new System.Drawing.Size(252, 13);
            this._recentEmpty.TabIndex = 9;
            this._recentEmpty.Text = "The plan files you open are listed here.";
            // 
            // _footer
            // 
            this._footer.Appearance.BackColor = System.Drawing.Color.FromArgb(((int)(((byte)(243)))), ((int)(((byte)(243)))), ((int)(((byte)(243)))));
            this._footer.Appearance.Options.UseBackColor = true;
            this._footer.AutoSize = true;
            this._footer.AutoSizeMode = System.Windows.Forms.AutoSizeMode.GrowAndShrink;
            this._footer.BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder;
            this._footer.Controls.Add(this._footerLine);
            this._footer.Controls.Add(this._copyright);
            this._footer.Controls.Add(this._version);
            this._footer.Controls.Add(this._gitHub);
            this._footer.Controls.Add(this._linkedIn);
            this._footer.Dock = System.Windows.Forms.DockStyle.Bottom;
            this._footer.Location = new System.Drawing.Point(0, 413);
            this._footer.Name = "_footer";
            this._footer.Padding = new System.Windows.Forms.Padding(0, 0, 0, 10);
            this._footer.Size = new System.Drawing.Size(279, 87);
            this._footer.TabIndex = 4;
            // 
            // _footerLine
            // 
            this._footerLine.Appearance.BackColor = System.Drawing.Color.FromArgb(((int)(((byte)(218)))), ((int)(((byte)(218)))), ((int)(((byte)(218)))));
            this._footerLine.Appearance.Options.UseBackColor = true;
            this._footerLine.BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder;
            this._footerLine.Dock = System.Windows.Forms.DockStyle.Top;
            this._footerLine.Location = new System.Drawing.Point(0, 0);
            this._footerLine.LookAndFeel.Style = DevExpress.LookAndFeel.LookAndFeelStyle.Flat;
            this._footerLine.LookAndFeel.UseDefaultLookAndFeel = false;
            this._footerLine.Name = "_footerLine";
            this._footerLine.Size = new System.Drawing.Size(279, 1);
            this._footerLine.TabIndex = 0;
            // 
            // _copyright
            // 
            this._copyright.Appearance.ForeColor = System.Drawing.SystemColors.WindowText;
            this._copyright.Appearance.Options.UseForeColor = true;
            this._copyright.Location = new System.Drawing.Point(14, 12);
            this._copyright.Name = "_copyright";
            this._copyright.Size = new System.Drawing.Size(114, 13);
            this._copyright.TabIndex = 1;
            this._copyright.Text = "© Sergii Syrovatchenko";
            // 
            // _version
            // 
            this._version.Appearance.ForeColor = System.Drawing.Color.FromArgb(((int)(((byte)(14)))), ((int)(((byte)(99)))), ((int)(((byte)(156)))));
            this._version.Appearance.Options.UseForeColor = true;
            this._version.Cursor = System.Windows.Forms.Cursors.Hand;
            this._version.Location = new System.Drawing.Point(14, 32);
            this._version.Name = "_version";
            this._version.Size = new System.Drawing.Size(64, 13);
            this._version.TabIndex = 2;
            this._version.Text = "Version 0.0.0";
            this._version.Click += new System.EventHandler(this.OnVersionClick);
            // 
            // _gitHub
            // 
            this._gitHub.AutoSizeMode = DevExpress.XtraEditors.LabelAutoSizeMode.None;
            this._gitHub.Cursor = System.Windows.Forms.Cursors.Hand;
            this._gitHub.ImageOptions.SvgImage = ((DevExpress.Utils.Svg.SvgImage)(resources.GetObject("_gitHub.ImageOptions.SvgImage")));
            this._gitHub.ImageOptions.SvgImageSize = new System.Drawing.Size(16, 16);
            this._gitHub.Location = new System.Drawing.Point(218, 7);
            this._gitHub.Name = "_gitHub";
            this._gitHub.Size = new System.Drawing.Size(24, 24);
            this._gitHub.TabIndex = 3;
            this._gitHub.Click += new System.EventHandler(this.OnGitHubClick);
            // 
            // _linkedIn
            // 
            this._linkedIn.AutoSizeMode = DevExpress.XtraEditors.LabelAutoSizeMode.None;
            this._linkedIn.Cursor = System.Windows.Forms.Cursors.Hand;
            this._linkedIn.ImageOptions.SvgImage = ((DevExpress.Utils.Svg.SvgImage)(resources.GetObject("_linkedIn.ImageOptions.SvgImage")));
            this._linkedIn.ImageOptions.SvgImageSize = new System.Drawing.Size(16, 16);
            this._linkedIn.Location = new System.Drawing.Point(242, 7);
            this._linkedIn.Name = "_linkedIn";
            this._linkedIn.Size = new System.Drawing.Size(24, 24);
            this._linkedIn.TabIndex = 4;
            this._linkedIn.Click += new System.EventHandler(this.OnLinkedInClick);
            // 
            // _startPanelEdge
            // 
            this._startPanelEdge.Appearance.BackColor = System.Drawing.Color.FromArgb(((int)(((byte)(218)))), ((int)(((byte)(218)))), ((int)(((byte)(218)))));
            this._startPanelEdge.Appearance.Options.UseBackColor = true;
            this._startPanelEdge.BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder;
            this._startPanelEdge.Dock = System.Windows.Forms.DockStyle.Right;
            this._startPanelEdge.Location = new System.Drawing.Point(279, 0);
            this._startPanelEdge.LookAndFeel.Style = DevExpress.LookAndFeel.LookAndFeelStyle.Flat;
            this._startPanelEdge.LookAndFeel.UseDefaultLookAndFeel = false;
            this._startPanelEdge.Name = "_startPanelEdge";
            this._startPanelEdge.Size = new System.Drawing.Size(1, 500);
            this._startPanelEdge.TabIndex = 10;
            // 
            // _grid
            // 
            this._grid.Dock = System.Windows.Forms.DockStyle.Fill;
            this._grid.Location = new System.Drawing.Point(280, 0);
            this._grid.Name = "_grid";
            this._grid.Padding = new System.Windows.Forms.Padding(1);
            this._grid.Size = new System.Drawing.Size(520, 500);
            this._grid.TabIndex = 1;
            // 
            // OverviewPage
            // 
            this.Controls.Add(this._grid);
            this.Controls.Add(this._startPanel);
            this.Name = "OverviewPage";
            this.Size = new System.Drawing.Size(800, 500);
            ((System.ComponentModel.ISupportInitialize)(this._startPanel)).EndInit();
            this._startPanel.ResumeLayout(false);
            this._startPanel.PerformLayout();
            ((System.ComponentModel.ISupportInitialize)(this._logo.Properties)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this._recentList)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this._footer)).EndInit();
            this._footer.ResumeLayout(false);
            this._footer.PerformLayout();
            ((System.ComponentModel.ISupportInitialize)(this._footerLine)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this._startPanelEdge)).EndInit();
            this.ResumeLayout(false);

        }

        #endregion

        private ExecutionPlan.Viewer.OverviewGrid _grid;
        private DevExpress.XtraEditors.PanelControl _startPanel;
        private DevExpress.XtraEditors.PictureEdit _logo;
        private DevExpress.XtraEditors.LabelControl _logoTitle;
        private DevExpress.XtraEditors.LabelControl _logoSubtitle;
        private DevExpress.XtraEditors.LabelControl _logoTarget;
        private DevExpress.XtraEditors.SimpleButton _openButton;
        private DevExpress.XtraEditors.SimpleButton _pasteButton;
        private DevExpress.XtraEditors.SimpleButton _serverButton;
        private DevExpress.XtraEditors.SimpleButton _statsButton;
        private DevExpress.XtraEditors.LabelControl _version;
        private DevExpress.XtraEditors.LabelControl _copyright;
        private DevExpress.XtraEditors.LabelControl _gitHub;
        private DevExpress.XtraEditors.LabelControl _linkedIn;
        private DevExpress.XtraEditors.PanelControl _footer;
        private DevExpress.XtraEditors.PanelControl _footerLine;
        private DevExpress.XtraEditors.LabelControl _recentHeader;
        private DevExpress.XtraEditors.LabelControl _recentClear;
        private DevExpress.XtraEditors.ListBoxControl _recentList;
        private DevExpress.Utils.ToolTipController _recentTips;
        private DevExpress.XtraEditors.LabelControl _recentEmpty;
        private DevExpress.XtraEditors.PanelControl _startPanelEdge;
    }
}
