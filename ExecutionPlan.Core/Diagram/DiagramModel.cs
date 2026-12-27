using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace ExecutionPlan.Core.Diagram
{
    // Two fonts of the diagram: node lines (11 px Segoe UI) and small print (10 px: time lines, arrow labels)
    public enum DiagramFont { Node, Small }

    // Text widths in pixels. The library has no UI framework: a host measures with what it draws with, the tests replay the widths the page measured
    public interface ITextMeasurer
    {
        double Width(string text, DiagramFont font);
    }

    // A point of the diagram canvas, in pixels
    public readonly struct DiagramPoint
    {
        public DiagramPoint(double x, double y) { X = x; Y = y; }
        public double X { get; }
        public double Y { get; }
        public override string ToString() => X.ToString("0.##", CultureInfo.InvariantCulture) + "," + Y.ToString("0.##", CultureInfo.InvariantCulture);
    }

    // A placed node, the statement's (Operator null) or an operator's, in canvas pixels: icon (DiagramLayout.IconSize)
    // centred at the top, name lines under it, cost label above, time lines below
    public sealed class DiagramNode
    {
        #region The node

        internal DiagramNode(PlanStatement statement, PlanOperator op)
        {
            Statement = statement;
            Operator = op;
            Heaviest = DiagramLayout.HeaviestOf(statement);
        }

        // Statement's heaviest figures, the 100 % of its colours: looked up once per node, not for every colour drawn
        internal DiagramLayout.StatementHeaviest Heaviest { get; }

        public PlanStatement Statement { get; }
        // The operator; null for the statement node. For a stub: the folded operator
        public PlanOperator Operator { get; }
        public bool IsStatement => Operator == null;
        // The node stands for a folded operator and its whole input subtree ("N operators")
        public bool IsStub { get; internal set; }
        // The page's node id: the NodeId, "stub:" + NodeId for a stub; null for the statement node
        public string Id => Operator == null ? null : (IsStub ? "stub:" : "") + Operator.NodeId.ToString(CultureInfo.InvariantCulture);
        // The node carries the collapse glyph: an operator with inputs ("−") or a stub ("+")
        public bool HasToggle { get; internal set; }
        // A stub: how many operators it stands for (the folded one included)
        public int FoldedCount { get; internal set; }
        // The warning texts on the icon's badge (a stub: those of every folded operator)
        public IReadOnlyList<string> Warnings { get; internal set; }
        // That badge; null without warnings
        public DiagramIcons.Overlay? Badge { get; internal set; }
        public bool Parallel { get; internal set; }
        public bool Batch { get; internal set; }
        // The never-run operator (drawn dimmed)
        public bool NotRun { get; internal set; }

        // A stub: the operators it stands for, in the order they were taken; null for the other nodes
        internal List<PlanOperator> Inside;
        private IReadOnlyList<PlanOperator> _costliest;
        // A stub's folded operators for its tooltip, the costliest first, at most DiagramLayout.StubLines, sorted on first use; null for other nodes
        public IReadOnlyList<PlanOperator> Costliest =>
            _costliest ?? (Inside == null ? null : _costliest = Inside.OrderByDescending(o => o.CostPercent).Take(DiagramLayout.StubLines).ToList());

        private DiagramTooltip _tooltip;
        // The node's tooltip (Plan Explorer format), built on first use; a stub's lists the folded operators
        public DiagramTooltip Tooltip =>
            _tooltip ?? (_tooltip = IsStub ? DiagramLayout.StubTooltipOf(this) : Operator == null ? DiagramData.Tooltip(Statement) : DiagramData.Tooltip(Operator));
        public DiagramNode Parent { get; internal set; }
        internal readonly List<DiagramNode> _children = new List<DiagramNode>();
        // Nodes of the hidden operators on its arrow, the top one first (set by each layout); null when none
        internal List<DiagramNode> Passed;

        #endregion

        #region What it shows

        public string IconKey { get; internal set; }
        // The name line (never null)
        public string Label { get; internal set; }
        // The second line, or null
        public string Label2 { get; internal set; }
        // Object's alias beside the icon (operators without inputs only), cut to DiagramLayout.AliasMax characters; or null
        public string Alias { get; internal set; }
        // Logical reads with LOB ("345K reads"), null without any: beside the icon for an operator without inputs (ReadsBeside), else a line under the time lines
        public string ReadsText { get; internal set; }
        public bool ReadsBeside { get; internal set; }
        // How far right of the icon the alias and reads reach (0 without them): arrows passing the node keep clear of it
        public double Beside { get; internal set; }
        // How deep their green is: a part (0 to 1) of the statement's heaviest operator's own reads; null without them
        public double? ReadsShade { get; internal set; }
        // The duration line under the node ("+4 ms = 14 ms"), or null
        public string DurationText { get; internal set; }
        // The CPU line, or null
        public string CpuText { get; internal set; }
        // Share of the statement's duration / CPU (the figure above the node in that mode); null without the figure
        public double? DurationPct { get; internal set; }
        public double? CpuPct { get; internal set; }
        // Colour depth of the time lines: own duration / CPU as a part (0 to 1) of the statement's heaviest (DiagramLayout.HeaviestOwn); null without the figure
        public double? DurationShade { get; internal set; }
        public double? CpuShade { get; internal set; }
        // Share of the statement's logical reads (the figure above the node in the I/O mode); null when it has none
        public double? IoPct { get; internal set; }
        // The operator's share of the estimated cost (%); 0 for the statement node
        public double CostPct { get; internal set; }

        // Percentage above the operator in a mode (DiagramCostMode); an estimated plan has the cost only, the others are null
        public double? SharePct(string costMode)
        {
            switch (DiagramCostMode.Normalize(costMode))
            {
                case DiagramCostMode.Duration: return DurationPct;
                case DiagramCostMode.Cpu: return CpuPct;
                case DiagramCostMode.Io: return IoPct;
                default: return CostPct;
            }
        }

        // Colour depth of that percentage: a part (0 to 1) of the statement's highest in the mode (DiagramLayout.HeaviestShare); null without one
        public double? ShareShade(string costMode) => DiagramLayout.Part(SharePct(costMode), Heaviest.Share(costMode));

        // Percentage with the inputs (Show Cumulative Costs, DiagramLayout.TotalShare), a stub's of the operator it folds; null where SharePct is
        public double? TotalPct(string costMode) =>
            Operator == null || SharePct(costMode) == null ? null : DiagramLayout.TotalShare(Operator, DiagramCostMode.Normalize(costMode));

        // How deep its colour is: a part of the whole statement
        public double? TotalShade(string costMode) => DiagramLayout.Part(TotalPct(costMode), 100);
        // Number of lines under the node (0 to 3): the duration, the CPU, the reads when they are not beside the icon
        public int StatLines { get; internal set; }

        #endregion

        #region Geometry

        public int Column { get; internal set; }
        public int Row { get; internal set; }
        // The node box (icon, name, second line): left / top, width and height
        public double Left { get; internal set; }
        public double Top { get; internal set; }
        public double Width { get; internal set; }
        public double Height { get; internal set; }
        // The width with the time lines, which hang centred under the node and may be wider than it
        public double Wide { get; internal set; }
        // Width of the widest time line (0 without lines)
        public double StatWidth { get; internal set; }

        public double IconLeft => Left + (Width - DiagramLayout.IconSize) / 2;
        public double IconTop => Top + DiagramLayout.NodePad;
        public double IconRight => IconLeft + DiagramLayout.IconSize;
        public double IconCenterY => Top + DiagramLayout.NodePad + DiagramLayout.IconSize / 2.0;
        // The axis of the node's column (the icon's centre)
        public double CenterX => Left + Width / 2;
        // The box the node occupies with its cost label above and its time lines below: what an arrow must not cross
        public double BoxLeft => Left;
        public double BoxRight => Left + Width;
        public double BoxTop => Top - DiagramLayout.CostLabelHeight;
        public double BoxBottom => Top + (StatLines > 0 ? Height + DiagramLayout.StatLineHeight * StatLines : Height + 2);

        // Whether the rectangle meets what the node draws, closer than its box: cost label, icon with glyph and alias, name lines, time lines
        public bool Covers(double left, double top, double right, double bottom)
        {
            bool Meets(double l, double t, double r, double b) => left < r && right > l && top < b && bottom > t;
            var namesTop = Top + DiagramLayout.NodePad + DiagramLayout.IconSize + DiagramLayout.NameGap;
            var upperRight = Math.Max(Math.Max(IconRight, CenterX + 30), HasToggle ? IconRight + 10 + DiagramLayout.ToggleSize : 0);
            upperRight = Math.Max(upperRight, IconRight + Beside);
            return Meets(Math.Min(IconLeft, CenterX - 30), BoxTop, upperRight, namesTop)
                || Meets(Left, namesTop, Left + Width, Top + Height)
                || Meets(CenterX - Wide / 2, Top + Height, CenterX + Wide / 2, BoxBottom);
        }

        public override string ToString() => (IsStatement ? "statement" : "node " + Operator.NodeId) + " " + Label + " @" + Column + "/" + Row;

        #endregion
    }

    // The arrow from an operator to its parent (the statement node for the root operator), routed
    public sealed class DiagramArrow
    {
        #region The arrow

        internal DiagramArrow(DiagramNode child, DiagramNode parent, LayoutPool.ArrowFigures figures) { Child = child; Parent = parent; Figures = figures; }

        // Shared with the pool and the statement's later layouts, never changed
        internal LayoutPool.ArrowFigures Figures { get; }

        public DiagramNode Child { get; }
        public DiagramNode Parent { get; }
        // Rows the arrow's thickness is drawn by (DiagramArrowMode): actual when known, else estimated, or the estimated ones
        public double Weight => Figures.Weight;
        // The row count above the arrow at the child end ("1,234"; empty when unknown)
        public string RowsText => Figures.RowsText;
        // The data size below it ("12 KB"), or null
        public string DataSizeText => Figures.DataSizeText;
        // Rows read ("910,411", under the row count, both red) when the child has a residual I/O warning, on arrows of actual rows; else null
        public string ReadText => Figures.ReadText;
        // The estimate is off (the row count is drawn red)
        public bool Skew => Figures.Skew;
        // Colour of the line (PlanOperator.ArrowDivergence, -3..3: rows read against returned, else the estimate); 0 the plain one
        public int Divergence => Figures.Divergence;
        // The child never ran (drawn dimmed)
        public bool NotRun => Figures.NotRun;
        // Nodes of the hidden operators it passes, the top one first (not placed: each has its "+", HiddenGlyph); null when none
        public IReadOnlyList<DiagramNode> Hidden { get; internal set; }
        // Top-left corner of the first "+" glyph (DiagramLayout.ToggleSize) on the run after the head or bend, or up
        // the descent when the run is short; null without hidden operators. The others follow it (HiddenGlyph)
        public DiagramPoint? HiddenAt { get; internal set; }
        // From one glyph to the next: rightwards on the run, down the descent (DiagramLayout.PlaceHidden)
        internal DiagramPoint HiddenStep;
        // The glyph of hidden operator k: one step on from the one before
        public DiagramPoint HiddenGlyph(int k) => new DiagramPoint(HiddenAt.Value.X + k * HiddenStep.X, HiddenAt.Value.Y + k * HiddenStep.Y);
        // Head under a sibling's drawn later (they share a tip, the last has the biggest head): not painted, it would only show at the edges in another colour
        public bool HeadCovered { get; internal set; }
        // Stroke width, whole pixels 1..7
        public int StrokeWidth { get; internal set; }

        #endregion

        #region Geometry

        // The tip of the head (ArrowGap right of the parent icon) and its row
        public double TipX { get; internal set; }
        public double TipY { get; internal set; }
        // Where the shaft begins: the base of the head, one head length right of the tip
        public double ShaftStart { get; internal set; }
        // The child end (ArrowGap left of the child icon)
        public double EndX { get; internal set; }
        public double EndY { get; internal set; }
        public double Half { get; internal set; }
        // The child sits on a lower row: stub, diagonal, horizontal run
        public bool Lower { get; internal set; }
        public double BendStart { get; internal set; }
        public double BendEnd { get; internal set; }
        // The polyline, child end first; the head continues from the last point to TipX
        public IReadOnlyList<DiagramPoint> Points { get; internal set; }
        // Child's collapse glyph repeated beside the descent near the parent's row (top-left corner): on a large plan the
        // child's own is far out of view. Only for a child with a glyph on a lower row where there is room, else null
        public DiagramPoint? Toggle { get; internal set; }

        public double HeadHalf => DiagramLayout.ArrowHeadHalf(StrokeWidth);
        // Right end of the labels: rows above the line (over the rows read), size below
        public double LabelRight => EndX - DiagramLayout.LabelInset;
        public double ReadLabelBaseline => EndY - Half - DiagramLayout.LabelAbove;
        public double RowsLabelBaseline => ReadLabelBaseline - (ReadText != null ? DiagramLayout.LabelLine : 0);
        public double SizeLabelBaseline => EndY + Half + DiagramLayout.LabelBelow;

        public override string ToString() => "arrow " + (Child.Operator?.NodeId.ToString(CultureInfo.InvariantCulture) ?? "?") + ": " + string.Join(" ", Points);

        #endregion
    }

    // The placed diagram of one statement: its nodes, its arrows and the canvas they need
    public sealed class StatementLayout
    {
        internal StatementLayout(PlanStatement statement) { Statement = statement; }

        public PlanStatement Statement { get; }
        public DiagramNode StatementNode { get; internal set; }
        // Every node, the statement node first, then the operators depth first (the layout tree's pre-order)
        public IReadOnlyList<DiagramNode> Nodes { get; internal set; }
        // The arrows in drawing order: the lightest first, so the heavy arrows (and their heads) end up on top
        public IReadOnlyList<DiagramArrow> Arrows { get; internal set; }
        // The height of each row, from the top: the icon, labels and time lines of the tallest node in it fit
        public IReadOnlyList<double> RowHeights { get; internal set; }
        public int Width { get; internal set; }
        public int Height { get; internal set; }

        private Dictionary<int, DiagramNode> _byNodeId, _stubs;
        // The node of an operator on screen (by its NodeId), or null (folded away, or no such operator)
        public DiagramNode NodeOf(int nodeId)
        {
            if (_byNodeId == null) _byNodeId = ByNodeId(Nodes.Where(x => x.Operator != null && !x.IsStub));
            return _byNodeId.TryGetValue(nodeId, out var node) ? node : null;
        }

        // The stub a folded operator stands as, or null
        public DiagramNode StubOf(int nodeId)
        {
            if (_stubs == null) _stubs = ByNodeId(Nodes.Where(x => x.IsStub));
            return _stubs.TryGetValue(nodeId, out var node) ? node : null;
        }

        // The first node of each NodeId, as PlanStatement.Operator: a malformed plan may repeat one
        private static Dictionary<int, DiagramNode> ByNodeId(IEnumerable<DiagramNode> nodes)
        {
            var map = new Dictionary<int, DiagramNode>();
            foreach (var n in nodes) if (!map.ContainsKey(n.Operator.NodeId)) map.Add(n.Operator.NodeId, n);
            return map;
        }

        // What shows an operator: its node, else the stub of the outermost folded operator on its path (the selection frame moves there); null when not in the statement
        public DiagramNode VisibleNodeOf(PlanOperator op)
        {
            if (op == null) return null;
            var own = NodeOf(op.NodeId);
            if (own != null) return own;
            DiagramNode outermost = null;
            for (var a = op; a != null; a = a.Parent) { var s = StubOf(a.NodeId); if (s != null) outermost = s; }
            return outermost;
        }

        // The operators folded in this layout (the set it was built with)
        public IReadOnlyCollection<int> Collapsed { get; internal set; }

        // Nodes and arrow figures made by the layouts so far, taken over by the next one (previous): folding or another arrow mode does not make them again. Null in a first layout
        internal LayoutPool Pool;
        // The arrows carry the estimated rows (DiagramArrowMode.EstimatedRows of an actual plan)
        internal bool EstimatedArrows;
    }
}
