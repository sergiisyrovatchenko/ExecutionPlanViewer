using DevExpress.Utils;
using DevExpress.XtraBars;
using DevExpress.XtraEditors.Repository;
using ExecutionPlan.Core;
using ExecutionPlan.Core.Diagram;
using ExecutionPlan.Render;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace ExecutionPlan.Viewer
{
    // Main window's status bar. Left: a newer release, open, parse and render times, the diagram's paint time per
    // frame, source size, the tab's memory and the passing message; right: the plan's figures (a compare tab's B
    // against A), SQL Server and the zoom. On the Overview the application's start time and memory
    // A label without a value is hidden with its separator; tooltips tell what times and memory are made of. The items are the designer's, this class only fills them
    public sealed class MainStatusBar
    {
        #region Fields

        // The items, given by the main window
        public BarManager Bars;
        public ToolTipController Tips;
        public BarButtonItem Update, Zoom;
        public BarStaticItem Info, OpenTime, ParseTime, RenderTime, FrameTime, Source, Memory, Kind, Version;
        public BarStaticItem[] PlanFigures; // In the order of DiagramData.StatusFigures
        public BarEditItem ZoomSlider;
        public RepositoryItemZoomTrackBar ZoomSliderEdit;
        public Timer FrameTimer, AppTimer;
        // The plans of every main window (the Overview's memory counts them all)
        public Func<IEnumerable<PlanView>> OpenPlans;

        // What is shown (Show): a plan tab's view, a compare tab's view or the Overview
        private PlanView _view;
        private CompareView _compare;
        private IZoomable _diagram; // Another tab's diagram: a deadlock tab's plan
        private bool _overview;
        private bool _syncingZoom;
        private DiagramTooltipWindow _figureTip;

        // From the process start to the first window on screen (the CLR's own start included); null until then
        private static long? _startupMs;

        #endregion

        #region Setup and the tab shown

        // Hooks the items once the main window has created them
        public void Attach()
        {
            Tips.BeforeShow += OnTipBeforeShow;
            Update.ItemClick += OnUpdateClick;
            ZoomSliderEdit.EditValueChanged += OnZoomSliderChanged;
            FrameTimer.Tick += OnFrameTimerTick;
            AppTimer.Tick += OnAppTimerTick;
        }

        // The first window is on screen: the application's start time, once per process
        public static void Started()
        {
            if (_startupMs != null) return;
            try { _startupMs = (long)(DateTime.Now - System.Diagnostics.Process.GetCurrentProcess().StartTime).TotalMilliseconds; }
            catch (Exception) { _startupMs = 0; }
        }

        // What the zoom slider shows and sets: the plan tab's diagram, the compare tab's plans, a deadlock tab's plan
        internal IZoomable Zoomed => (IZoomable)_view ?? _compare ?? _diagram;

        // Labels of the tab shown: view a plan tab's, compare a compare tab's, overview the Overview (its passing message
        // kept), none for a tab being set up; diagram: another tab's, its zoom alone
        internal void Show(PlanView view, CompareView compare, bool overview, IZoomable diagram = null)
        {
            _view = view;
            _compare = compare;
            _diagram = diagram;
            _overview = overview;
            _batch = true;
            try
            {
                var compared = compare?.Comparison;
                var plan = view?.Plan;
                var figures = plan != null ? DiagramData.StatusFigures(plan)
                    : compared != null ? PlanTotalsView.StatusFigures(compared) : null; // A compare tab: B's figures against A's
                if (view != null || !overview) SetStatus(Info, view?.StatusText);
                SetStatus(OpenTime, Figures.Duration(view?.OpenMs ?? compare?.OpenMs));
                SetStatus(ParseTime, Figures.Duration(view?.ParseMs));
                SetStatus(RenderTime, Figures.Duration(view?.RenderMs));
                if (view?.OpenMs is long openMs && view.Steps is PlanView.LoadSteps steps)
                {
                    SetHint(OpenTime, OpenDetail(steps, openMs));
                    SetHint(ParseTime, ParseDetail(steps));
                    SetHint(RenderTime, RenderDetail(steps, openMs));
                }
                else if (compare?.OpenMs is long compareMs && compare.CompareMs is long comparedMs)
                    SetHint(OpenTime, Rows(("Plans compared", DiagramText.Ms(comparedMs)), ("First pair laid out", DiagramText.Ms(compareMs - comparedMs))));
                ShowFrames();
                SetStatus(Source, plan != null ? Figures.Bytes(view.SourceLength) : null);
                var memory = view != null ? view.MemoryBytes : compare?.MemoryBytes;
                var memoryParts = view != null ? view.MemoryParts : compare?.MemoryParts;
                SetStatus(Memory, memory is long bytes ? Figures.Bytes(bytes) : null);
                if (memoryParts != null)
                    SetHint(Memory, Rows(memoryParts.Where(p => p.Bytes > 0).Select(p => (p.Part, Figures.Bytes(p.Bytes))).ToArray()));
                for (var i = 0; i < PlanFigures.Length; i++) SetStatus(PlanFigures[i], figures?[i]);
                if (figures != null)
                {
                    var kind = Icons.Get(plan?.IsActual ?? compared.ByDuration ? Icons.Actual : Icons.Estimated);
                    if (Kind.ImageOptions.SvgImage != kind)
                    {
                        BeginChange();
                        Kind.ImageOptions.SvgImage = kind;
                    }
                }
                SetStatus(Version, plan != null ? plan.SqlServerVersion : compared?.B.SqlServerVersion);
                ShowZoom();
                if (view == null && overview) ShowApp();
            }
            finally { EndBatch(); }
        }

        // A newer release (UpdateCheck): offered at the left end, there whatever tab is shown; a click opens its page
        public void ShowRelease(UpdateCheck.Release release)
        {
            Update.Caption = @"Version " + release.Version.ToString(3) + @" is available";
            Update.Hint = release.Url;
            Update.Tag = release.Url;
            Update.Visibility = BarItemVisibility.Always;
        }

        private void OnUpdateClick(object sender, ItemClickEventArgs e)
        {
            if (Update.Tag is string url && UpdateCheck.IsReleasePage(url)) Program.OpenLink(Bars.Form, url);
        }

        // Tooltips (kept while the pointer rests on the label): the hint without the caption as a title, in the
        // controller's font, as a super tip (it wraps wider than a plain one)
        private void OnTipBeforeShow(object sender, ToolTipControllerShowEventArgs e)
        {
            if (string.IsNullOrEmpty(e.ToolTip)) return;
            if (ShowFigureTip()) { e.Show = false; return; }
            var tip = new SuperToolTip { MaxWidth = 640 };
            tip.Items.Add(e.ToolTip).Appearance.Font = Tips.Appearance.Font;
            e.SuperTip = tip;
            e.ToolTipType = ToolTipType.SuperTip;
        }

        // What the plan's figure under the pointer is made of, as the Overview tells it; false when there is nothing to tell
        private bool ShowFigureTip()
        {
            if (!(_view?.Plan is PlanDocument plan)) return false;
            for (var i = 0; i < PlanFigures.Length; i++)
                foreach (BarItemLink link in PlanFigures[i].Links)
                {
                    if (!link.ScreenBounds.Contains(Control.MousePosition)) continue;
                    var tip = DiagramData.StatusFigureTip(plan, i);
                    if (tip == null) return false;
                    if (_figureTip == null || _figureTip.IsDisposed)
                    {
                        _figureTip = new DiagramTooltipWindow();
                        _figureTip.ClickedInside += _figureTip.Hide;
                    }
                    _figureTip.ShowOver(tip, link.ScreenBounds, Bars.Form.FindForm());
                    return true;
                }
            return false;
        }

        #endregion

        #region The Overview's labels

        // Application's start time and memory (private bytes: its own, committed). The tooltip: the open plans (every
        // window's tabs), the managed heap and the working set, what is in RAM with pages of DLLs shared with other
        // processes (Task Manager's Memory column is its private part alone). Every two seconds while shown
        private void ShowApp()
        {
            SetStatus(OpenTime, Figures.Duration(_startupMs));
            SetHint(OpenTime, @"Time to start the application");
            var plansBytes = OpenPlans().Where(v => v.HasPlan).Sum(v => v.MemoryBytes ?? 0);
            using (var process = System.Diagnostics.Process.GetCurrentProcess())
            {
                SetStatus(Memory, Figures.Bytes(process.PrivateMemorySize64));
                SetHint(Memory, Rows(
                    ("Open plans", Figures.Bytes(plansBytes)),
                    ("Managed heap", Figures.Bytes(GC.GetTotalMemory(false))),
                    ("Private bytes", Figures.Bytes(process.PrivateMemorySize64)),
                    ("Working set with DLLs", Figures.Bytes(process.WorkingSet64))));
            }
        }

        private void OnAppTimerTick(object sender, EventArgs e)
        {
            if (_view != null || !_overview) return;
            _batch = true;
            try { ShowApp(); }
            finally { EndBatch(); }
        }

        #endregion

        #region The times of a plan

        // Tooltip of what a figure is made of, a row each: names left, values right-aligned (the tooltips are in a fixed-width font, Tips)
        private static string Rows(params (string Name, string Value)[] rows)
        {
            int nameWidth = rows.Max(r => r.Name.Length) + 2, valueWidth = rows.Max(r => r.Value.Length);
            return string.Join("\n", rows.Select(r => (r.Name + ":").PadRight(nameWidth) + r.Value.PadLeft(valueWidth)));
        }

        private static string OpenDetail(PlanView.LoadSteps s, long openMs) => Rows(
            ("Parsed", DiagramText.Ms(s.Handed)),
            ("First diagram", DiagramText.Ms(openMs - s.Handed)));

        // Steps behind the load's times: what the plan waited for, one after another, and the packing that ran beside them (the plan does not wait for it)
        private static string ParseDetail(PlanView.LoadSteps s) => Rows(
            ("Waiting for a slot", DiagramText.Ms(s.SlotTaken)),
            ("Parsing the XML", DiagramText.Ms(s.Parsed - s.SlotTaken)),
            ("Totals and rows", DiagramText.Ms(s.Prepared - s.Parsed)),
            ("To the UI thread", DiagramText.Ms(s.Handed - s.Prepared)),
            // Beside the parse, from the same start: the plan does not wait for it
            ("Compressing", s.PackMs < 0 ? "running" : DiagramText.Ms(s.PackMs)));

        private static string RenderDetail(PlanView.LoadSteps s, long openMs) => Rows(
            ("Panels filled", DiagramText.Ms(s.LayoutStart - s.Handed)),
            ("Layout (worker)", DiagramText.Ms(s.LayoutEnd - s.LayoutStart)),
            ("Waiting for UI", DiagramText.Ms(s.ShowStart - s.LayoutEnd)),
            ("Drawing", DiagramText.Ms(openMs - s.ShowStart)));

        // A frame's time goes to the bar a moment later, with the frames painted meanwhile: a glide or a drag paints sixty a second, each would set the label and its tooltip again
        public void FramePainted(PlanView view)
        {
            if (view == _view && view != null && !FrameTimer.Enabled) FrameTimer.Start();
        }

        private void OnFrameTimerTick(object sender, EventArgs e)
        {
            FrameTimer.Stop();
            ShowFrames();
        }

        // Diagram's paint time per frame: average of its last frames; count, last and slowest in the tooltip
        private void ShowFrames()
        {
            var view = _view?.HasPlan == true ? _view : null;
            var frames = view?.FrameTimes ?? Array.Empty<double>();
            SetStatus(FrameTime, frames.Length > 0 ? FrameMs(frames.Average()) : null);
            if (frames.Length > 0)
                SetHint(FrameTime, Rows(
                    ("Frames", view.FramesPainted.ToString(CultureInfo.InvariantCulture)),
                    ("Last", FrameMs(frames[frames.Length - 1]) + " ms"),
                    ("Max", FrameMs(frames.Max()) + " ms")));
        }

        private static string FrameMs(double ms) => ms.ToString("0.0", CultureInfo.InvariantCulture);

        #endregion

        #region The zoom

        // The zoom slider (10 % ... 500 %, 100 % in the middle) and its percentage, hidden while no diagram is shown
        public void ShowZoom()
        {
            var view = Zoomed;
            var shown = view?.HasPlan == true;
            SetVisible(ZoomSlider, shown);
            if (!shown)
            {
                SetVisible(Zoom, false);
                return;
            }
            var percent = (int)Math.Round(view.ZoomFactor * 100);
            SetStatus(Zoom, percent.ToString(CultureInfo.InvariantCulture) + "%");
            if (Equals(ZoomSlider.EditValue, percent)) return;
            _syncingZoom = true; // The slider follows the diagram: no SetZoom back
            try { ZoomSlider.EditValue = percent; }
            finally { _syncingZoom = false; }
        }

        // The slider moves in steps of 10 %: a drag lands on the nearest one
        private void OnZoomSliderChanged(object sender, EventArgs e)
        {
            if (_syncingZoom) return;
            var slider = sender as DevExpress.XtraEditors.ZoomTrackBarControl;
            var value = slider?.Value ?? Convert.ToInt32(ZoomSlider.EditValue, CultureInfo.InvariantCulture);
            var step = Math.Max(ZoomSliderEdit.Minimum, (int)Math.Round(value / 10.0) * 10);
            if (slider != null && slider.Value != step)
            {
                _syncingZoom = true;
                try { slider.Value = step; }
                finally { _syncingZoom = false; }
            }
            Zoomed?.SetZoom(step / 100.0);
        }

        #endregion

        #region Changes in one update

        // The bar is laid out again on every change (~2 ms each), and on EndUpdate even when nothing changed: in a batch (Show) the update begins at the first real change
        private bool _batch, _begun;

        private void BeginChange()
        {
            if (!_batch || _begun) return;
            _begun = true;
            Bars.BeginUpdate();
        }

        private void EndBatch()
        {
            _batch = false;
            if (!_begun) return;
            _begun = false;
            Bars.EndUpdate();
        }

        private void SetStatus(BarItem item, string text)
        {
            text = text ?? "";
            if (item.Caption != text)
            {
                BeginChange();
                item.Caption = text;
            }
            SetVisible(item, text.Length > 0);
        }

        private void SetVisible(BarItem item, bool visible)
        {
            var visibility = visible ? BarItemVisibility.Always : BarItemVisibility.Never;
            if (item.Visibility == visibility) return;
            BeginChange();
            item.Visibility = visibility;
        }

        // A tooltip needs no layout, but its setter is not free (~0.4 ms): only when it changes
        private static void SetHint(BarItem item, string hint)
        {
            if (item.Hint != hint) item.Hint = hint;
        }

        #endregion
    }
}
