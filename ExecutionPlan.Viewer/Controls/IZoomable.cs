namespace ExecutionPlan.Viewer
{
    // What the status bar's zoom slider, percentage and presets show and set: a plan tab's diagram, a compare tab's two plans, a deadlock tab's plan
    internal interface IZoomable
    {
        bool HasPlan { get; }
        double ZoomFactor { get; }
        void SetZoom(double factor);
    }
}
