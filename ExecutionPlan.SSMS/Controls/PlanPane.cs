using ExecutionPlan.Core;
using ExecutionPlan.Core.Diagram;
using ExecutionPlan.Render;
using Microsoft.VisualStudio.Shell;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ExecutionPlan.SSMS
{
    // The viewer over SSMS's plan; below, a newer release, the project's page, the link
    // that switches between the two, the plan's totals and the zoom
    public sealed partial class PlanPane : UserControl
    {
        // SSMS's last diagram of the plan shown; null for a query's plans (AddPlan) and a file
        internal object Source { get; set; }

        // A query's plans, one a statement as they come, and what draws them in SSMS's own way
        private readonly List<string> _plans = new List<string>();
        private readonly List<Action> _undrawn = new List<Action>();
        private bool _loading;
        private Func<Task> _next; // Asked for while another is loaded or SSMS's plan is chosen, the last one

        private readonly ToolStripStatusLabel[] _figures; // In the order of DiagramData.StatusFigures

        // The plan's own file, null for a query's, and what writes the plan to another
        private string _file;
        private Action<string> _write;

        // Chosen in a diagram's menu: the next plans', each run of a query makes a new pane
        private static string _costMode, _arrowMode;
        private static bool _showGrid = true, _showAll = true, _cumulativeCosts;

        // The plan chosen with the link, ours at first: the next ones come up in it. The other one is not made meanwhile
        private static bool _prefersSsms;
        internal bool ChoseSsms { get; private set; } = _prefersSsms;
        private bool _showsSsms = _prefersSsms; // Chosen, or a plan that cannot be read

        public PlanPane()
        {
            InitializeComponent();
            _gitHub.Text += " v" + typeof(PlanPane).Assembly.GetName().Version.ToString(3);
            _view.ShowGrid = _showGrid;
            _view.ShowAll = _showAll;
            _view.CostMode = _costMode;
            _view.ArrowMode = _arrowMode;
            _view.CumulativeCosts = _cumulativeCosts;
            _view.ModesChanged += v =>
            {
                _showGrid = v.ShowGrid;
                _showAll = v.ShowAll;
                _costMode = v.CostMode;
                _arrowMode = v.ArrowMode;
                _cumulativeCosts = v.CumulativeCosts;
            };
            _view.OpenInViewer += OpenInViewer;
            _view.ZoomChanged += ShowZoom;
            _zoom.Width = _zoom.GetPreferredSize(Size.Empty).Width; // Of the longest: the slider does not move under the mouse
            _figures = new[] { _cost, _kind, _compile, _duration, _cpu, _udf, _waits, _reads, _statements, _missing, _warnings };
            // Not the designer's: it would keep copies of the icons
            foreach (var (label, icon) in new[]
            {
                (_cost, "Cost"), (_compile, "Compile"), (_duration, "Duration"), (_cpu, "Cpu"), (_udf, "Udf"), (_waits, "Waits"), (_reads, "Reads")
            })
                label.Image = SvgIcon.Picture(icon, 16);
            foreach (var figure in _figures)
            {
                figure.MouseEnter += OnFigureEnter;
                figure.MouseHover += OnFigureHover;
            }
            _status.SizeChanged += (s, e) => ShowBar();
            ShowViewer(!_showsSsms);
        }

        // One more plan of the query; drawSsms: draws it in SSMS's control, called once that is shown; null: it is there
        public void AddPlan(string xml, Action drawSsms)
        {
            _plans.Add(xml);
            if (drawSsms != null) _undrawn.Add(drawSsms);
            if (IsHandleCreated) Wait();
        }

        // Nothing is read until the tab is looked at
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (_plans.Count > 0) BeginInvoke(new Action(ReadPlans));
            if (_showsSsms) BeginInvoke(new Action(DrawSsms));
        }

        protected override void OnParentChanged(EventArgs e)
        {
            base.OnParentChanged(e);
            Place();
        }

        // Plans that come while the tab is looked at are read once they stop
        private void Wait()
        {
            _settled.Stop();
            _settled.Start();
        }

        private void OnSettled(object sender, EventArgs e) => ReadPlans();

        private void ReadPlans()
        {
            _settled.Stop();
            ShowPlan(_plans.ToArray());
        }

        public void ShowPlan(params string[] plans)
        {
            string Text() => plans.Length == 1 ? plans[0] : ShowplanXml.Merge(plans);
            _file = null;
            _write = file => File.WriteAllText(file, Text());
            Show(async () => await _view.LoadPlanAsync(await Task.Run((Func<string>)Text), "Execution plan", more: _plans.Count > 0));
        }

        // drawSsms: as AddPlan's
        public void ShowFile(byte[] content, string path, Action drawSsms)
        {
            _undrawn.Add(drawSsms);
            _file = path;
            _write = file => File.WriteAllBytes(file, content);
            Show(() => _view.LoadContentAsync(content, Path.GetFileName(path)));
        }

        // The plan's file, else a copy under the time: a query's plan has none, SSMS deletes that of a plan clicked in the results
        private async void OpenInViewer(string program)
        {
            Cursor.Current = Cursors.WaitCursor;
            try
            {
                var file = _file;
                if (file == null || !File.Exists(file))
                {
                    var write = _write;
                    file = Path.Combine(Path.GetTempPath(), "ExecutionPlanViewer", "ExecutionPlan " + DateTime.Now.ToString("HH-mm-ss") + ".sqlplan");
                    await Task.Run(() =>
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(file));
                        write(file);
                    });
                }
                ViewerProgram.Open(program, file);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is Win32Exception)
            {
                if (!IsDisposed) MessageBox.Show(this, ex.Message, "Open in Execution Plan Viewer", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // A plan that cannot be read, or one without operators (SELECT 1, SET), is left to SSMS until a better one comes: the
        // batches of a script come one by one (USE, GO, a query)
        private async void Show(Func<Task> load)
        {
            if (_loading || ChoseSsms) { _next = load; return; }
            _loading = true;
            var loaded = false;
            try
            {
                await _view.EnsureDiagramAsync();
                await load();
                if (IsDisposed) return;
                if (_showsSsms && !ChoseSsms) ShowViewer(true);
                _view.FitStatements();
                ShowFigures();
                loaded = true;
            }
            catch (Exception ex)
            {
                ActivityLog.TryLogError("ExecutionPlan.SSMS", ex.ToString());
                if (!IsDisposed && _next == null && !_settled.Enabled) ShowViewer(false); // Else more of it is here already
            }
            finally { _loading = false; }
            if (IsDisposed) return;
            if (_next != null) ShowNext();
            else if (loaded) await OfferUpdateAsync();
        }

        private void ShowNext()
        {
            var next = _next;
            _next = null;
            if (next != null) Show(next);
        }

        // As the application's status bar: a figure the plan has not is hidden
        private void ShowFigures()
        {
            var texts = DiagramData.StatusFigures(_view.Plan);
            _kind.Image = SvgIcon.Picture(_view.Plan.IsActual ? "Actual" : "Estimated", 16);
            for (var i = 0; i < _figures.Length; i++) _figures[i].Text = texts[i];
            _version.Text = _view.Plan.SqlServerVersion;
            ShowZoom();
            ShowBar();
        }

        // Under SSMS's plan the link back alone. What a narrow window has no room for is left out, the last items first: the
        // strip draws one over another
        private void ShowBar()
        {
            var room = _status.DisplayRectangle.Width;
            void Show(bool shown, params ToolStripItem[] items)
            {
                if (shown) room -= items.Sum(i => (i.AutoSize ? i.GetPreferredSize(Size.Empty).Width : i.Width) + i.Margin.Horizontal);
                foreach (var item in items) item.Visible = shown && (room >= 0 || item == _switch);
            }
            Show(true, _switch);
            Show(!_showsSsms && !string.IsNullOrEmpty(_update.Text), _update);
            Show(!_showsSsms, _gitHub);
            foreach (var figure in _figures) Show(!_showsSsms && !string.IsNullOrEmpty(figure.Text), figure);
            Show(!_showsSsms && _view.Plan != null, _zoomOut, _zoomSlider, _zoomIn, _zoom);
            Show(!_showsSsms && !string.IsNullOrEmpty(_version.Text), _version);
        }

        private void ShowZoom()
        {
            _zoom.Text = Math.Round(_view.ZoomFactor * 100) + "%";
            _zoomSlider.Zoom = _view.ZoomFactor;
        }

        private void OnZoomChosen(double zoom) => _view.SetZoom(zoom);
        private void OnZoomOutClick(object sender, EventArgs e) => _view.SetZoom(DiagramView.ZoomStep(_view.ZoomFactor, false));
        private void OnZoomInClick(object sender, EventArgs e) => _view.SetZoom(DiagramView.ZoomStep(_view.ZoomFactor, true));
        private void OnZoomClick(object sender, EventArgs e) => _view.ShowZoomMenu(_status.PointToScreen(new Point(_zoom.Bounds.Right, _zoom.Bounds.Top)));

        // The slider took the focus: back to the diagram, its keys work there
        private void OnZoomSliderMouseUp(object sender, MouseEventArgs e)
        {
            _view.FocusDiagram();
            ShowZoom();
        }

        // What a figure is made of, in the plan's tooltip window; its name alone when there is nothing to tell
        private DiagramTooltipWindow _tip;
        private DiagramTooltip _parts;

        private void OnFigureEnter(object sender, EventArgs e)
        {
            _parts = DiagramData.StatusFigureTip(_view.Plan, Array.IndexOf(_figures, sender));
            _status.ShowItemToolTips = _parts == null;
        }

        private void OnFigureHover(object sender, EventArgs e)
        {
            if (_parts == null) return;
            if (_tip == null)
            {
                _tip = new DiagramTooltipWindow();
                _tip.ClickedInside += _tip.Hide;
            }
            _tip.ShowOver(_parts, _status.RectangleToScreen(((ToolStripItem)sender).Bounds), this);
        }

        // A newer release, as on the application's status bar; without an answer nothing, the plan stays whatever fails
        private async Task OfferUpdateAsync()
        {
            try
            {
                var release = await UpdateCheck.FindAsync();
                if (release == null || IsDisposed) return;
                _update.Text = "Version " + release.Version.ToString(3) + " is available";
                _update.ToolTipText = release.Url;
                ShowBar();
            }
            catch (Exception ex) { ActivityLog.TryLogError("ExecutionPlan.SSMS", ex.ToString()); }
        }

        private void OnUpdateClick(object sender, EventArgs e) => VsShellUtilities.OpenSystemBrowser(_update.ToolTipText);
        private void OnGitHubClick(object sender, EventArgs e) => VsShellUtilities.OpenSystemBrowser(UpdateCheck.GitHubUrl);
        private void OnSwitchClick(object sender, EventArgs e)
        {
            _prefersSsms = ChoseSsms = !_showsSsms;
            ShowViewer(_showsSsms);
        }

        private void DrawSsms()
        {
            var draws = _undrawn.ToArray();
            _undrawn.Clear();
            Cursor.Current = Cursors.WaitCursor; // Seconds for the plans of a long script
            try { foreach (var draw in draws) draw(); }
            catch (Exception ex) { ActivityLog.TryLogError("ExecutionPlan.SSMS", ex.ToString()); }
        }

        // Without the viewer only the link is left, under SSMS's plan
        private void ShowViewer(bool show)
        {
            _showsSsms = !show;
            _view.Visible = show;
            _switch.Text = show ? "Show native plan viewer" : "Show Execution Plan Viewer for SSMS";
            ShowBar();
            Place();
            if (show) ShowNext();
            else DrawSsms();
        }

        // Over SSMS's plan, or a bar under it
        private void Place()
        {
            Dock = _showsSsms ? DockStyle.Bottom : DockStyle.Fill;
            Height = _status.Height;
            if (_showsSsms) SendToBack();
            else BringToFront();
        }
    }
}
