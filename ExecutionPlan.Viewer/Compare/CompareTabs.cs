using DevExpress.XtraBars;
using ExecutionPlan.Core;
using ExecutionPlan.Core.Compare;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace ExecutionPlan.Viewer
{
    // The main window's compare tabs, one per pair of plans (Compare with in the menu of an Overview row or a tab), a
    // CompareView in the page's Tag. Shown in the Overview's container, over the panels; named "A vs B", turned round once the sides are swapped
    // A pair compared again (in either order) selects its tab. The tab keeps its plans when their tabs are closed; a
    // statement double-clicked in its map is shown in its plan's tab when that is open
    internal sealed class CompareTabs
    {
        private readonly TabFormControl _tabs;
        private readonly Control _container, _overview;
        private readonly TabFormContentContainer _content;
        private readonly UserSettings _settings;

        // container: the Overview's, over the panels; content: the empty one every tab shares; settings: keep the compare tabs' panel layout
        public CompareTabs(TabFormControl tabs, Control container, Control overview, TabFormContentContainer content, UserSettings settings)
        {
            _settings = settings;
            _tabs = tabs;
            _container = container;
            _overview = overview;
            _content = content;
            _tabs.PageClosed += OnPageClosed;
        }

        // Compare tab shown swapped its sides, changed its zoom, knows its open time or memory: the status bar shows it again
        public event Action ShownChanged;

        // A right click on a plan of a compare tab: the window's diagram menu for it
        public event Action<IPlanDiagram, Point> DiagramMenuRequested;

        // Every compare tab's view (the window sets their figures and arrows as every tab's)
        public IEnumerable<CompareView> Views => _container.Controls.OfType<CompareView>();

        // A compare tab's view, null for any other tab
        public static CompareView ViewOf(TabFormPage page) => page?.Tag as CompareView;

        // Plan a against plan b in a tab of their own, selected
        public void Open(OverviewEntry a, OverviewEntry b)
        {
            var page = _tabs.Pages.Cast<TabFormPage>().FirstOrDefault(p => ViewOf(p) is CompareView v
                && (v.PlanA == a.Plan && v.PlanB == b.Plan || v.PlanA == b.Plan && v.PlanB == a.Plan));
            if (page == null)
            {
                var view = new CompareView(_settings);
                var titles = new[] { a.Title, b.Title };
                page = Add(view, titles[0] + " vs " + titles[1], Icons.Compare);
                view.Compare(a.Plan, b.Plan);
                view.StatementOpened += ShowStatement;
                view.DiagramMenuRequested += (diagram, screen) => DiagramMenuRequested?.Invoke(diagram, screen);
                var named = page;
                view.Swapped += () =>
                {
                    Array.Reverse(titles);
                    named.Text = titles[0] + " vs " + titles[1];
                    Changed(view);
                };
                view.CompareFailed += () => _tabs.ClosePage(named);
                view.ZoomChanged += () => Changed(view);
                view.StateChanged += () => Changed(view);
            }
            _tabs.SelectedPage = page;
        }

        // A tab whose view is shown in the Overview's place, not selected: a compare tab's, a deadlock's
        public TabFormPage Add(Control view, string title, string icon)
        {
            view.Dock = DockStyle.Fill;
            view.Visible = false;
            _container.Controls.Add(view);
            var page = new TabFormPage { Text = title, Tag = view, ContentContainer = _content, ImageOptions = { SvgImage = Icons.Get(icon) } };
            _tabs.Pages.Add(page);
            return page;
        }

        private void Changed(CompareView view)
        {
            if (ViewOf(_tabs.SelectedPage) == view) ShownChanged?.Invoke();
        }

        // The tab of the statement's plan selected, the statement in it
        private void ShowStatement(PlanStatement st)
        {
            var page = _tabs.Pages.Cast<TabFormPage>().FirstOrDefault(p => p.Tag is PlanView v && v.Plan == st.Plan);
            if (page == null) return;
            _tabs.SelectedPage = page;
            ((PlanView)page.Tag).SelectStatement(st);
        }

        // The views in the Overview's place: the compare and the deadlock tabs'
        private IEnumerable<Control> TabViews => _container.Controls.Cast<Control>().Where(c => c != _overview);

        // The tab just selected (MainForm.OnTabChanged): its view in the Overview's place, or the Overview
        public void Show(TabFormPage page)
        {
            var shown = TabViews.FirstOrDefault(v => v == page?.Tag);
            foreach (var view in TabViews) view.Visible = view == shown;
            _overview.Visible = shown == null;
        }

        // A closed tab's view goes with it (the window clears the closed page's Tag first: the views no tab holds)
        private void OnPageClosed(object sender, PageClosedEventArgs e)
        {
            foreach (var view in TabViews.ToList())
                if (!_tabs.Pages.Cast<TabFormPage>().Any(p => p.Tag == view)) view.Dispose();
        }
    }
}
