using ExecutionPlan.Core;
using ExecutionPlan.Render;
using System;
using System.Collections.Generic;
using System.Linq;

namespace ExecutionPlan.Viewer
{
    // Diagram of a tab that is not a plan tab (compare, deadlock): the window's diagram menu and keys (Ctrl+1 .. Ctrl+3, Alt+1 .. Alt+4) act on it as on a plan tab's
    internal sealed class DiagramSide : IPlanDiagram
    {
        private readonly Func<IReadOnlyList<PlanStatement>> _statements;
        private readonly Action _zoomed;

        // statements: what the diagram shows (null: nothing); zoomed: zoom set from the menu; follow: what a heaviest step selects besides the diagram's highlight
        public DiagramSide(DiagramView diagram, Func<IReadOnlyList<PlanStatement>> statements, Action zoomed, Action<PlanOperator> follow = null)
        {
            _statements = statements;
            _zoomed = zoomed;
            Diagram = diagram;
            Heaviest = new HeaviestSteps(statements, () => diagram, follow);
        }

        public DiagramView Diagram { get; }
        public HeaviestSteps Heaviest { get; }
        public bool HasPlan => Diagram.Content != null;
        public bool IsActual => _statements()?.Any(s => s.Plan.IsActual) == true;
        public double ZoomFactor => Diagram.ZoomFactor;

        public void SetZoom(double factor)
        {
            Diagram.ZoomFactor = factor;
            _zoomed?.Invoke();
        }

        public void CollapseAllJoins() => Diagram.CollapseAllJoins();
        public void CompactPlan() => Diagram.CompactPlan();
        public void ExpandAll() => Diagram.ExpandAll();
    }
}
