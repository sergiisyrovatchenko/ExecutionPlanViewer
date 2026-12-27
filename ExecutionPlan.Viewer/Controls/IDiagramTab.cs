namespace ExecutionPlan.Viewer
{
    // A tab with a diagram, whose figures and arrows are the window's: a plan, a compare or a deadlock tab
    internal interface IDiagramTab
    {
        string CostMode { set; }
        string ArrowMode { set; }
        bool CumulativeCosts { set; }
    }
}
