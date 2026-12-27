using DevExpress.Utils.Svg;
using ExecutionPlan.Render;
using System.Collections.Generic;

namespace ExecutionPlan.Viewer
{
    // Window's icons: SVGs of the Visual Studio 2026 Image Library, embedded from Icons under their commands' names,
    // each parsed on first use. Monochrome strokes are in the DevExpress palette class Black (the skin recolours them), accents stay the library's
    // Only the icons the code sets are embedded; those the designer sets (its resx keeps a copy) are files of the project alone. The common ones are ExecutionPlan.Render's, taken from its assembly
    internal static class Icons
    {
        public const string Actual = nameof(Actual);
        public const string Estimated = nameof(Estimated);
        public const string Eraser = nameof(Eraser); // The connection dialog's Clear the recent connections
        public const string Cost = nameof(Cost);
        public const string Duration = nameof(Duration);
        public const string Cpu = nameof(Cpu);
        public const string Udf = nameof(Udf);
        public const string Waits = nameof(Waits);
        public const string Compile = nameof(Compile);
        public const string Reads = nameof(Reads);
        // Execution stats tab: its procedures (Statements marks its statements), last run, executions and writes (Duration, Cpu and Reads mark the other figures)
        public const string Procedures = nameof(Procedures);
        public const string LastRun = nameof(LastRun);
        public const string Executions = nameof(Executions);
        public const string Writes = nameof(Writes);
        public const string Statements = nameof(Statements);
        public const string Operators = nameof(Operators);
        public const string Warnings = nameof(Warnings);
        public const string MissingIndexes = nameof(MissingIndexes);
        // A deadlock tab's Indexes (a plan tab's panel wears it from the designer)
        public const string Indexes = nameof(Indexes);
        // A deadlock tab's Sessions: By session (the diagram's Compact plan)
        public const string CompactPlan = nameof(CompactPlan);
        public const string ResetLayout = nameof(ResetLayout);
        public const string PlanSize = nameof(PlanSize);
        public const string Granted = nameof(Granted);
        public const string Server = nameof(Server);
        public const string Close = nameof(Close);
        // The tab menu (MainForm.AddTabItems): Close All Tabs
        public const string CloseAll = nameof(CloseAll);
        // The Overview's row menu: two plans compared in a tab of their own (the recent files' menu too)
        public const string Compare = nameof(Compare);
        // An execution stats tab (MainForm.GetExecutionStats), in the list of the tabs too
        public const string ExecutionStats = nameof(ExecutionStats);
        // The recent files' menu (OverviewPage.RecentMenu): Open
        public const string Open = nameof(Open);
        // The compare tab's panels: the plans before and after, their texts; a deadlock tab's Plan
        public const string Diagram = nameof(Diagram);
        public const string OriginalText = nameof(OriginalText);
        // The connection dialog's Connect while it connects (Cancel); the Query panel's Get plan while it runs (Stop)
        public const string Cancel = nameof(Cancel);
        public const string Stop = nameof(Stop);
        // Server's plan tab (ServerPlanView): its tab, the connection's (Get plan wears Actual or Estimated, Stop while the query runs); a deadlock tab's Connection
        public const string Connect = nameof(Connect);
        // The column menu of the grids (GridLayout.ColumnMenu), the panels' filters (PanelHeaders)
        public const string SortAscending = nameof(SortAscending);
        public const string SortDescending = nameof(SortDescending);
        public const string ClearSort = nameof(ClearSort);
        public const string HideColumn = nameof(HideColumn);
        public const string ColumnChooser = nameof(ColumnChooser);
        public const string Filter = nameof(Filter);
        public const string ClearFilter = nameof(ClearFilter);
        // The panels' caption menu (DockLayout.PanelMenu)
        public const string Float = nameof(Float);
        public const string Dock = nameof(Dock);
        public const string AutoHide = nameof(AutoHide);
        // The Reads panel's rows (PanelHeaders.UpdateTableIo): per operator, per index, per table
        public const string GroupByOperator = nameof(GroupByOperator);
        public const string GroupByIndex = nameof(GroupByIndex);
        public const string GroupByTable = nameof(GroupByTable);
        // Deadlock tab, steps of its graph (DeadlockView): Play wears Actual, Next and Previous Expand all and Collapse all
        public const string Deadlock = nameof(Deadlock);
        public const string Pause = nameof(Pause);
        public const string ExpandAll = nameof(ExpandAll);
        public const string CollapseJoins = nameof(CollapseJoins);

        private static readonly Dictionary<string, SvgImage> Cache = new Dictionary<string, SvgImage>();

        public static SvgImage Get(string name)
        {
            if (Cache.TryGetValue(name, out var image)) return image;
            var render = typeof(SvgIcon).Assembly;
            var common = "ExecutionPlan.Render.Icons." + name + ".svg";
            return Cache[name] = render.GetManifestResourceInfo(common) != null
                ? SvgImage.FromResources(common, render)
                : SvgImage.FromResources("ExecutionPlan.Viewer.Icons." + name + ".svg", typeof(Icons).Assembly);
        }
    }
}
