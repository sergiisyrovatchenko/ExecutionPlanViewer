namespace ExecutionPlan.Viewer
{
    // What the main window's one diagram menu shows and acts on: a plan tab's diagram, each plan of a compare tab, a
    // deadlock tab's plan. Zoom is the diagram's own; figures and arrows are the window's, for every diagram
    internal interface IPlanDiagram : IZoomable
    {
        // An actual plan: an estimated one has the cost alone, no arrow modes
        bool IsActual { get; }

        // "Heaviest by ...": the steps through the operators the diagram shows
        HeaviestSteps Heaviest { get; }

        void CollapseAllJoins();
        void CompactPlan();
        void ExpandAll();
    }
}
