using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace ExecutionPlan.Core.Diagram
{
    // Operator nodes and arrow figures (by arrow mode) made for a statement; neither depends on the folds. Keyed by the
    // operator, not its NodeId: a plan may repeat or omit one
    internal sealed class LayoutPool
    {
        public readonly Dictionary<PlanOperator, DiagramNode> Nodes = new Dictionary<PlanOperator, DiagramNode>();
        public readonly Dictionary<(PlanOperator, bool), ArrowFigures> Arrows = new Dictionary<(PlanOperator, bool), ArrowFigures>();

        public sealed class ArrowFigures
        {
            public double Weight;
            public string RowsText, DataSizeText, ReadText;
            public bool Skew, NotRun;
            public int Divergence;
        }

        // A pool of what a layout holds (a stub's arrow is the folded operator's own)
        public static LayoutPool Of(StatementLayout layout)
        {
            var pool = new LayoutPool();
            foreach (var n in layout.Nodes) if (n.Operator != null && !n.IsStub) pool.Nodes[n.Operator] = n;
            foreach (var a in layout.Arrows) pool.Arrows[(a.Child.Operator, layout.EstimatedArrows)] = a.Figures;
            return pool;
        }
    }

    // Compact layout of a statement (Plan Explorer style) with its arrow routes. "The page" in the comments is the web page
    // it was first written for. Draws and measures nothing: widths come from an ITextMeasurer, so GDI+ and the tests share it
    // A child takes the first free row of its column, a parent the row of its first child; a column's icons share one axis, axes at least MinAxisDistance apart
    // An arrow runs from the parent icon's right edge to the child's left with ArrowGap of clearance: straight on one
    // row, else stub, diagonal (45 degrees when there is room) and a run with room for the row count
    public static partial class DiagramLayout
    {
        #region Sizes and limits

        // Geometry, in 96-dpi pixels (the values of the page's stylesheet)
        public const double CostLabelHeight = 17; // The cost label sits this far above the node box
        public const double StatLineHeight = 15; // One time line under the node
        public const double IconSize = 32;
        // Air between icon and name (the page had 3): 2 more keep the warning badge under the icon off the name
        public const double NameGap = 5;
        public const double NodePad = 2;
        public const double LineHeight = 15; // One text line in a node (line-height: normal of 11 px Segoe UI)
        public const double ColumnGap = 26, TopPad = 18, LeftPad = 6, MinAxisDistance = 128;
        public const double MinRowHeight = 96, RowGap = 14; // A row: TopPad, a node with its time lines, the gap under it
        public const double ArrowGap = 10, ArrowStub = 12, ChildStub = 6;
        public const double LabelInset = 3, LabelAbove = 5, LabelBelow = 12, LabelLine = 13;
        public const double ToggleSize = 15; // The collapse glyph, its border included
        public const double LineAir = 4; // Between a glyph's copy and the edge of the arrow it stands by
        // Characters of the alias beside the icon before it is cut with "…"
        public const int AliasMax = 12;
        // A share under this (percent) gets no colour
        public const double ShareMinPct = 2;
        // Least percent of a subtree that keeps it open (CriticalSkeleton), and of an operator or folded subtree that
        // makes a hotspot
        public const double CriticalMinPct = 1;
        // A statement with more operators starts folded to its skeleton (JoinSkeleton)
        public const int AutoFoldOperators = 1500;
        // The folded operators a stub's tooltip lists, the costliest first
        public const int StubLines = 12;

        #endregion

        #region Folding by default

        // "Collapse all": every operator with two or more inputs keeps its leaf inputs and folds the others; a nested join is inside its parent's stub
        public static HashSet<int> JoinSkeleton(PlanStatement statement)
        {
            var folded = new HashSet<int>();
            foreach (var op in statement.Operators)
            {
                if (op.Children.Count < 2) continue;
                foreach (var c in op.Children) if (c.Children.Count > 0) folded.Add(c.NodeId);
            }
            return folded;
        }

        // What "Compact plan" folds: from the leaves up own figures (HeatShares weighed by part) add up, the cost only where
        // there is no time, CPU or reads. A subtree stays open from CriticalMinPct % of any of them, else is folded at its top
        public static HashSet<int> CriticalSkeleton(PlanStatement statement, double[] part) =>
            DeepTree.Walk(statement, () => CriticalSkeletonOf(statement, part));

        private static HashSet<int> CriticalSkeletonOf(PlanStatement statement, double[] part)
        {
            var shares = HeatShares(statement);
            var folded = new HashSet<int>();
            // Subtree's shares; inputs under the least are folded by a parent that has it (or here, at the root)
            double[] Visit(PlanOperator op)
            {
                var sum = new double[HeatKinds.Length];
                if (op.ActualExecutions == 0) return sum;
                AddCritical(sum, op, shares, part);
                var cold = new List<PlanOperator>();
                foreach (var c in op.Children)
                {
                    var input = Visit(c);
                    for (var k = 0; k < sum.Length; k++) sum[k] += input[k];
                    if (!Open(input) && c.Children.Count > 0) cold.Add(c);
                }
                if (Open(sum)) foreach (var c in cold) folded.Add(c.NodeId);
                return sum;
            }
            bool Open(double[] sum) => sum.Any(v => v >= CriticalMinPct);
            if (statement.Root != null && !Open(Visit(statement.Root)) && statement.Root.Children.Count > 0) folded.Add(statement.Root.NodeId);
            return folded;
        }

        // Adds an operator's own shares to its subtree's: nothing of one that never ran, the cost only where the plan has no time, CPU or reads
        private static void AddCritical(double[] sum, PlanOperator op, Dictionary<int, double[]> shares, double[] part)
        {
            if (op.ActualExecutions == 0 || !shares.TryGetValue(op.NodeId, out var own)) return;
            var st = op.Statement;
            var measured = st.Plan.IsActual && (st.OperatorElapsedTotal.HasValue || st.OperatorCpuTotal.HasValue || st.OperatorReadsTotal.HasValue);
            for (var k = 0; k < sum.Length; k++)
                if (!(measured && HeatKinds[k] == ShareKind.Cost)) sum[k] += own[k] * part[k];
        }

        #endregion

        #region Compact plan

        // Operators "Compact plan" hides (NodeIds): CompactKinds with one input; in an actual plan only ones that ran
        // with no time, CPU or reads of their own (what never ran is folded: CriticalSkeleton)
        public static HashSet<int> CompactHidden(PlanStatement statement)
        {
            var actual = statement.Plan.IsActual;
            var hidden = new HashSet<int>();
            foreach (var op in statement.Operators)
                if (op.Children.Count == 1 && CompactKinds.Contains(op.PhysicalOp) && !(actual && (op.ActualExecutions == 0 || HasOwnCost(op)))) hidden.Add(op.NodeId);
            return hidden;
        }

        private static bool HasOwnCost(PlanOperator op) => op.ElapsedStepMs > 0 || op.CpuStepMs > 0 || op.ActualReads > 0;

        private static readonly HashSet<string> CompactKinds = new HashSet<string> { "Compute Scalar", "UDX", "Segment", "Sequence Project" };

        // Between the "+" glyphs of hidden operators side by side on an arrow
        public const double HiddenGap = 2;

        // Room on an arrow's run for count "+" glyphs side by side with air around them, beside its labels
        public static double HiddenRoom(int count) => count * ToggleSize + (count - 1) * HiddenGap + 2 * LineAir;

        // What the glyphs keep from the parent's stub when it has other inputs: their arrows leave the row there, past the glyphs' lower half
        public const double HiddenJunction = ToggleSize / 2 + 4 + LineAir;

        #endregion

        #region Layout

        public static double ArrowHeadLength(int strokeWidth) => Math.Max(6, 4 + strokeWidth);
        public static double ArrowHeadHalf(int strokeWidth) => Math.Max(3.5, 2.5 + strokeWidth * 0.6);

        // Placed diagram of a statement. collapsed: folded with their whole input subtree into a stub; hidden: replaced
        // by their one input, a "+" on the arrow ("Compact plan"); arrowMode: DiagramArrowMode
        // previous: an earlier layout whose nodes are taken over (texts and sizes depend on neither folds nor arrows,
        // so a fold only places them anew); not to be used after this
        public static StatementLayout Layout(PlanStatement statement, ITextMeasurer measurer, ICollection<int> collapsed = null, string arrowMode = null, StatementLayout previous = null,
            ICollection<int> hidden = null)
        {
            if (statement == null) throw new ArgumentNullException(nameof(statement));
            if (measurer == null) throw new ArgumentNullException(nameof(measurer));
            if (previous != null && previous.Statement != statement) throw new ArgumentException("a layout of another statement", nameof(previous));
            // Laid out recursively: a deep tree on a stack of its own (DeepTree)
            return DeepTree.Walk(statement, () => LayoutOf(statement, measurer, collapsed, arrowMode, previous, hidden));
        }

        private static StatementLayout LayoutOf(PlanStatement statement, ITextMeasurer measurer, ICollection<int> collapsed, string arrowMode, StatementLayout previous, ICollection<int> hidden)
        {
            var folded = new HashSet<int>(collapsed ?? new int[0]);
            // A first layout keeps no pool, most are never laid out again: the first relayout makes it
            var pool = previous == null ? null : previous.Pool ?? LayoutPool.Of(previous);
            var stmt = BuildTree(statement, measurer, folded, new HashSet<int>(hidden ?? new int[0]), previous?.StatementNode, pool?.Nodes);
            var all = new List<DiagramNode>();
            Collect(stmt, all);
            var estimated = statement.Plan.IsActual && DiagramArrowMode.Normalize(arrowMode) == DiagramArrowMode.EstimatedRows;
            var result = new StatementLayout(statement) { Collapsed = folded, StatementNode = stmt, Nodes = all, Pool = pool, EstimatedArrows = estimated };
            Place(result, stmt, all, estimated, measurer);
            result.Arrows = Arrows(stmt, all, estimated, measurer, pool?.Arrows);
            return result;
        }

        // Statement's sums of the operators' own figures, the denominators of their shares (null: none has the figure)
        private struct StatementTotals
        {
            public double? Duration, Cpu, Io;
        }

        #endregion

        #region The tree

        // Statement node at the root, operators by the model links; a stub stops the descent and is made anew, as it
        // depends on the folds. Nodes of an earlier layout (statementNode, pool) are taken over unlinked, new ones go
        // into the pool (none: a first layout)
        // A hidden operator stands as its input, its node kept on the arrow (DiagramNode.Passed: the glyph's tooltip)
        private static DiagramNode BuildTree(PlanStatement statement, ITextMeasurer measurer, HashSet<int> folded, HashSet<int> hidden, DiagramNode statementNode,
            Dictionary<PlanOperator, DiagramNode> pool)
        {
            var totals = new StatementTotals { Duration = statement.OperatorElapsedTotal, Cpu = statement.OperatorCpuTotal, Io = statement.OperatorReadsTotal };

            DiagramNode Reused(DiagramNode n)
            {
                n.Parent = null;
                n._children.Clear();
                return n;
            }
            var stmt = statementNode != null ? Reused(statementNode) : StatementNode(statement, measurer);

            DiagramNode NodeOf(PlanOperator op)
            {
                if (pool != null && pool.TryGetValue(op, out var n)) return Reused(n);
                n = OperatorNode(statement, op, totals, measurer);
                if (pool != null) pool[op] = n;
                return n;
            }
            // passed: the hidden operators' nodes above it, the top one first
            DiagramNode Build(PlanOperator op, List<DiagramNode> passed)
            {
                if (folded.Contains(op.NodeId)) return Passing(Stub(statement, op, totals, measurer), passed);
                if (op.Children.Count == 1 && hidden.Contains(op.NodeId))
                {
                    var past = passed == null ? new List<DiagramNode>() : new List<DiagramNode>(passed);
                    past.Add(NodeOf(op));
                    return Build(op.Children[0], past);
                }
                var n = Passing(NodeOf(op), passed);
                foreach (var c in op.Children) Attach(n, Build(c, null));
                return n;
            }
            DiagramNode Passing(DiagramNode n, List<DiagramNode> passed)
            {
                n.Passed = passed;
                return n;
            }
            foreach (var op in statement.Operators)
                if (op.Parent == null) Attach(stmt, Build(op, null));
            return stmt;
        }

        // The nodes of the tree in pre-order
        private static void Collect(DiagramNode n, List<DiagramNode> all)
        {
            all.Add(n);
            foreach (var c in n._children) Collect(c, all);
        }

        // The statement's own node, left of its operators
        private static DiagramNode StatementNode(PlanStatement statement, ITextMeasurer measurer)
        {
            var n = new DiagramNode(statement, null) { IconKey = OperatorCatalog.IconKey(statement), Label = OperatorCatalog.Label(statement) ?? "" };
            SetWarnings(n, statement.Warnings);
            // Coloured by what the statement adds on top of its operators ("+58 ms = 125 ms"); its total alone is theirs
            SetStat(n, statement.DurationMs, statement.ElapsedStepMs, statement.CpuMs, statement.CpuStepMs, true, null, null,
                Part(statement.ElapsedStepMs, n.Heaviest.Own(ShareKind.Duration)), Part(statement.CpuStepMs, n.Heaviest.Own(ShareKind.Cpu)), measurer);
            SetSize(n, measurer);
            return n;
        }

        // An operator on screen: its icon, labels, badges, time lines and shares
        private static DiagramNode OperatorNode(PlanStatement statement, PlanOperator op, StatementTotals totals, ITextMeasurer measurer)
        {
            var n = new DiagramNode(statement, op);
            var hasInputs = op.Children.Count > 0;
            n.HasToggle = hasInputs;
            n.IconKey = OperatorCatalog.IconKey(op);
            n.Label = OperatorCatalog.Label(op) ?? "";
            var label2 = OperatorCatalog.Label2(op);
            n.Label2 = string.IsNullOrEmpty(label2) ? null : label2;
            var alias = op.Object?.Alias;
            if (!string.IsNullOrEmpty(alias) && !hasInputs) n.Alias = alias.Length > AliasMax ? alias.Substring(0, AliasMax - 1) + "…" : alias;
            SetWarnings(n, op.Warnings);
            n.Parallel = op.Parallel;
            n.Batch = op.ExecutionMode == "Batch";
            n.NotRun = op.ActualExecutions == 0;
            SetStat(n, op.ElapsedCumulativeMs, op.ElapsedStepMs, op.CpuCumulativeMs, op.CpuStepMs, hasInputs,
                Pct(op.ElapsedStepMs, totals.Duration), Pct(op.CpuStepMs, totals.Cpu),
                Part(op.ElapsedStepMs, n.Heaviest.Own(ShareKind.Duration)), Part(op.CpuStepMs, n.Heaviest.Own(ShareKind.Cpu)), measurer);
            var reads = op.ActualReads;
            SetReads(n, reads, !hasInputs, measurer);
            SetSize(n, measurer);
            n.IoPct = Pct(reads, totals.Io);
            n.CostPct = op.CostPercent;
            return n;
        }

        // A folded operator with its subtree: totals of all of them (depth first, the last input first), its own output
        // on the arrow, its cumulative figures under the stub
        private static DiagramNode Stub(PlanStatement statement, PlanOperator op, StatementTotals totals, ITextMeasurer measurer)
        {
            var inside = new List<PlanOperator>();
            double cost = 0; double? duration = null, cpu = null, io = null;
            var warnings = new List<PlanWarning>();
            void Take(PlanOperator o)
            {
                inside.Add(o);
                cost += o.CostPercent;
                duration = Figures.Add(duration, o.ElapsedStepMs);
                cpu = Figures.Add(cpu, o.CpuStepMs);
                io = Figures.Add(io, o.ActualReads);
                warnings.AddRange(o.Warnings);
            }
            Take(op);
            var stack = new List<PlanOperator>(op.Children);
            var seenInside = new HashSet<int>();
            while (stack.Count > 0)
            {
                var o = stack[stack.Count - 1];
                stack.RemoveAt(stack.Count - 1);
                if (!seenInside.Add(o.NodeId)) continue;
                Take(o);
                stack.AddRange(o.Children);
            }

            var count = inside.Count;
            var label2Of = OperatorCatalog.Label2(op);
            var n = new DiagramNode(statement, op)
            {
                IsStub = true,
                HasToggle = true,
                FoldedCount = count,
                IconKey = "Collapsed",
                Label = count + " operator" + (count == 1 ? "" : "s"),
                Label2 = (OperatorCatalog.Label(op) ?? "") + (string.IsNullOrEmpty(label2Of) ? "" : " " + label2Of),
                Batch = op.ExecutionMode == "Batch",
                NotRun = op.ActualExecutions == 0,
                CostPct = cost,
                IoPct = Pct(io, totals.Io),
                Inside = inside
            };
            SetWarnings(n, warnings);
            // Under the stub the folded operator's cumulative figures, on the arrow its own output; a stub has no inputs
            SetStat(n, op.ElapsedCumulativeMs, 0, op.CpuCumulativeMs, 0, false, Pct(duration, totals.Duration), Pct(cpu, totals.Cpu),
                Part(duration, n.Heaviest.Own(ShareKind.Duration)), Part(cpu, n.Heaviest.Own(ShareKind.Cpu)), measurer);
            SetReads(n, io, false, measurer); // The folded operators' together, under the stub
            SetSize(n, measurer);
            return n;
        }

        // A stub's tooltip, built when first shown: the folded operator's output and cumulative figures, then the
        // folded operators (DiagramNode.Costliest) and the rest
        internal static DiagramTooltip StubTooltipOf(DiagramNode stub)
        {
            var op = stub.Operator;
            var count = stub.FoldedCount;
            var tip = new DiagramTooltip
            {
                Header = count + (count == 1 ? " operator collapsed" : " operators collapsed"),
                Description = (OperatorCatalog.Label(op) ?? "") + " (node " + op.NodeId.ToString(CultureInfo.InvariantCulture) + ") with its inputs. Click + to expand."
            };
            tip.Props.Add(new KeyValuePair<string, string>("Operators", count.ToString(CultureInfo.InvariantCulture)));
            tip.Props.Add(new KeyValuePair<string, string>("Estimated Rows (output)", DiagramText.Rows(op.EstimateRowsTotal)));
            if (op.ActualRows.HasValue) tip.Props.Add(new KeyValuePair<string, string>("Actual Rows (output)", DiagramText.Rows(op.ActualRows.Value)));
            tip.Props.Add(new KeyValuePair<string, string>("Cost share", Figures.Percent(stub.CostPct)));
            if (op.ElapsedCumulativeMs.HasValue) tip.Props.Add(new KeyValuePair<string, string>("Duration up to here", Figures.Duration(op.ElapsedCumulativeMs.Value)));
            if (op.CpuCumulativeMs.HasValue) tip.Props.Add(new KeyValuePair<string, string>("CPU up to here", Figures.Duration(op.CpuCumulativeMs.Value)));
            // The logical reads (LOB ones too) of the branch: the folded operators' together
            if (op.ActualReadsCumulative.HasValue) tip.Props.Add(new KeyValuePair<string, string>("Logical reads up to here", Figures.Count(op.ActualReadsCumulative.Value)));
            var lines = stub.Costliest.Select(o =>
            {
                var l2 = OperatorCatalog.Label2(o);
                return o.NodeId.ToString(CultureInfo.InvariantCulture) + "  " + (OperatorCatalog.Label(o) ?? "") + (string.IsNullOrEmpty(l2) ? "" : " " + l2) + "  " + Figures.Percent(o.CostPercent);
            }).ToList();
            if (count > StubLines) lines.Add("… and " + (count - StubLines) + " more");
            tip.Sections.Add(new TooltipSection("Operators", lines, null));
            return tip;
        }

        #endregion

        #region Placing nodes

        // Top-most free row of the column for a node, first child's row for a parent; axes as far apart as the widest
        // nodes need, a row as high as its tallest node (StatementLayout.RowHeights). A column whose arrows carry the
        // rows read moves further for that label (LabelRoom)
        private static void Place(StatementLayout result, DiagramNode stmt, List<DiagramNode> all, bool estimated, ITextMeasurer measurer)
        {
            var nextFree = new List<int>();
            var halfW = new List<double>();
            var labelRoom = new List<double>();
            var inCol = new List<List<DiagramNode>>(); // By row: a column's rows are taken top down
            int maxRow = 0, maxCol = 0;
            int Cell(DiagramNode t, int col, int minRow)
            {
                while (nextFree.Count <= col) { nextFree.Add(0); halfW.Add(0); labelRoom.Add(0); inCol.Add(new List<DiagramNode>()); }
                var row = Math.Max(minRow, nextFree[col]);
                if (t._children.Count > 0)
                {
                    row = Cell(t._children[0], col + 1, row);
                    var prev = row;
                    for (var k = 1; k < t._children.Count; k++) prev = Cell(t._children[k], col + 1, prev + 1);
                }
                t.Column = col;
                t.Row = row;
                inCol[col].Add(t);
                nextFree[col] = row + 1;
                halfW[col] = Math.Max(halfW[col], t.Wide / 2);
                var read = t.Operator == null ? null : ReadText(t.Operator, estimated);
                if (read != null) labelRoom[col] = Math.Max(labelRoom[col], LabelRoom + measurer.Width(read, DiagramFont.Small));
                // An arrow past hidden operators: its labels and the glyph beside them
                if (t.Passed != null)
                {
                    var f = FiguresOf(t.Operator, estimated);
                    var need = LabelRoom + HiddenRoom(t.Passed.Count) + LabelsWidth(f.RowsText, f.ReadText, f.DataSizeText, measurer);
                    labelRoom[col] = Math.Max(labelRoom[col], need + (t.Parent._children.Count > 1 ? HiddenJunction : 0));
                }
                if (row > maxRow) maxRow = row;
                if (col > maxCol) maxCol = col;
                return row;
            }
            Cell(stmt, 0, 0);
            var besideRoom = BesideRoom(all, inCol, estimated, measurer);
            var axis = new double[maxCol + 1];
            for (var col = 0; col <= maxCol; col++)
                axis[col] = col == 0 ? LeftPad + halfW[0] : axis[col - 1] + Math.Max(Math.Max(Math.Max(MinAxisDistance, labelRoom[col]), besideRoom[col]),
                    halfW[col - 1] + ColumnGap + halfW[col]);
            result.Width = (int)Math.Ceiling(axis[maxCol] + halfW[maxCol] + LeftPad);
            var rowHeights = new double[maxRow + 1];
            foreach (var t in all) rowHeights[t.Row] = Math.Max(rowHeights[t.Row], Math.Max(MinRowHeight, TopPad + t.Height + StatLineHeight * t.StatLines + RowGap));
            var rowTops = new double[maxRow + 2]; // The last one: the canvas' end
            for (var row = 0; row <= maxRow; row++) rowTops[row + 1] = rowTops[row] + rowHeights[row];
            result.RowHeights = rowHeights;
            result.Height = (int)Math.Ceiling(rowTops[maxRow + 1]);
            foreach (var t in all)
            {
                t.Left = RoundHalfUp(axis[t.Column] - t.Width / 2);
                t.Top = RoundHalfUp(rowTops[t.Row] + TopPad);
            }
        }

        // Distance between a column's axis and the one before it where an arrow passes a node with an alias or reads
        // beside its icon (DiagramNode.Beside, kept clear by Corridor): icon half, label, air and head's half, then the
        // child side's gap, stub and boxes and a short descent; on the child's row the arrow's labels too
        private static double[] BesideRoom(List<DiagramNode> all, List<List<DiagramNode>> inCol, bool estimated, ITextMeasurer m)
        {
            var room = new double[inCol.Count];
            if (!all.Any(n => n.Beside > 0)) return room;
            foreach (var p in all)
            {
                var col = inCol[p.Column];
                foreach (var ch in p._children)
                {
                    if (ch.Row == p.Row) continue;
                    double descent = -1, label = -1;
                    for (var i = FirstAtRow(col, p.Row + 1); i < col.Count && col[i].Row <= ch.Row; i++)
                    {
                        var o = col[i];
                        if (o.Beside <= 0) continue;
                        if (descent < 0)
                        {
                            var right = IconSize / 2 + ArrowGap + ChildStub;
                            var cc = inCol[ch.Column];
                            for (var k = FirstAtRow(cc, p.Row); k < cc.Count && cc[k].Row < ch.Row; k++) right = Math.Max(right, cc[k].Width / 2 + 6);
                            descent = right + ArrowStub;
                        }
                        var need = descent;
                        if (o.Row == ch.Row)
                        {
                            if (label < 0)
                            {
                                var f = FiguresOf(ch.Operator, estimated);
                                label = m.Width(f.RowsText, DiagramFont.Small);
                                if (f.ReadText != null) label = Math.Max(label, m.Width(f.ReadText, DiagramFont.Small));
                                if (!string.IsNullOrEmpty(f.DataSizeText)) label = Math.Max(label, m.Width(f.DataSizeText, DiagramFont.Small));
                            }
                            need = Math.Max(need, IconSize / 2 + ArrowGap + LabelInset + label + 6);
                        }
                        room[ch.Column] = Math.Max(room[ch.Column], IconSize / 2 + o.Beside + 4 + ArrowHeadHalf(7) + need);
                    }
                }
            }
            return room;
        }

        // Rows read by an operator with a residual I/O warning, for its arrow ("910,411"); null without the warning,
        // for estimated rows, or without the counter
        private static string ReadText(PlanOperator op, bool estimated)
        {
            if (estimated || !op.ActualRows.HasValue || !(op.ActualRowsRead > op.ActualRows)) return null;
            return op.Warnings.Any(w => w.Type == "ResidualIO") ? DiagramText.Rows(op.ActualRowsRead.Value) : null;
        }

        // The widest of an arrow's labels: the rows, the rows read, the data size
        private static double LabelsWidth(string rows, string read, string size, ITextMeasurer m)
        {
            var w = string.IsNullOrEmpty(rows) ? 0 : m.Width(rows, DiagramFont.Small);
            if (read != null) w = Math.Max(w, m.Width(read, DiagramFont.Small));
            if (!string.IsNullOrEmpty(size)) w = Math.Max(w, m.Width(size, DiagramFont.Small));
            return w;
        }

        // Distance of the axes, besides the label's width, for a label over an arrow bent at the parent's stub: icon
        // halves, gaps, the heaviest head, stub, the label's inset and air
        private static readonly double LabelRoom = IconSize + 2 * ArrowGap + ArrowHeadLength(7) + ArrowStub + LabelInset + 6;

        #endregion

        #region Arrows

        // Arrows, thin first (heavy ones are drawn on top): one per operator by NodeId, then one per stub; widths,
        // routes, heads under a sibling's. What an arrow carries is taken from made when an earlier layout worked it
        // out, and kept there (none: a first layout)
        private static List<DiagramArrow> Arrows(DiagramNode stmt, List<DiagramNode> all, bool estimated, ITextMeasurer measurer, Dictionary<(PlanOperator, bool), LayoutPool.ArrowFigures> made)
        {
            var byOperator = new Dictionary<PlanOperator, DiagramNode>(); // The operator nodes on screen (not the stubs); not by NodeId, a malformed plan may repeat one
            foreach (var n in all) if (n.Operator != null && !n.IsStub) byOperator[n.Operator] = n;
            // The columns sorted by row (stable: the pre-order breaks ties), for the corridor scans
            var byCol = all.GroupBy(n => n.Column).ToDictionary(g => g.Key, g => g.OrderBy(n => n.Row).ToList());

            var arrows = new List<DiagramArrow>();
            foreach (var child in all.Where(n => n.Operator != null && !n.IsStub).OrderBy(n => n.Operator.NodeId).Concat(all.Where(n => n.IsStub)))
            {
                var op = child.Operator;
                var up = op.Parent; // Past the hidden operators
                for (var i = 0; child.Passed != null && i < child.Passed.Count && up != null; i++) up = up.Parent;
                var parent = up != null ? (byOperator.TryGetValue(up, out var p) ? p : null) : stmt;
                if (parent == null) continue;
                if (made == null || !made.TryGetValue((op, estimated), out var f))
                {
                    f = FiguresOf(op, estimated);
                    if (made != null) made[(op, estimated)] = f;
                }
                arrows.Add(new DiagramArrow(child, parent, f) { Hidden = child.Passed });
            }
            double heaviest = 0;
            foreach (var a in arrows) heaviest = Math.Max(heaviest, a.Weight);
            foreach (var a in arrows)
            {
                a.StrokeWidth = StrokeWidth(a.Weight, heaviest);
                Route(a, byCol, measurer);
            }
            PlaceToggles(arrows, byCol, measurer);
            var ordered = arrows.OrderBy(a => a.Weight).ToList(); // Stable
            var lastAtTip = new Dictionary<(double, double), DiagramArrow>();
            foreach (var a in ordered) lastAtTip[TipKey(a)] = a;
            foreach (var a in ordered) a.HeadCovered = !ReferenceEquals(lastAtTip[TipKey(a)], a);
            return ordered;
        }

        // What an operator's arrow carries: rows (estimated, else actual when known), size, rows read, colour
        private static LayoutPool.ArrowFigures FiguresOf(PlanOperator op, bool estimated)
        {
            var rowsVal = op.ActualRows.HasValue && !estimated ? op.ActualRows.Value : op.EstimateRowsTotal;
            return new LayoutPool.ArrowFigures
            {
                Weight = double.IsNaN(rowsVal) ? 0 : rowsVal,
                RowsText = DiagramText.Rows(rowsVal),
                DataSizeText = estimated ? (op.EstimatedDataSize > 0 ? Figures.Bytes(op.EstimatedDataSize.Value) : null) : DiagramData.DataSize(op),
                ReadText = ReadText(op, estimated),
                Skew = op.HasEstimateSkew,
                Divergence = op.ArrowDivergence,
                NotRun = op.ActualExecutions == 0
            };
        }

        #endregion

        #region For the browser page

        // For a host that lays out itself (the browser page, WebDiagram): what the layout places, without the places

        // Operator's arrow with figures only, no ends or route; estimated: the estimated rows (DiagramArrowMode.EstimatedRows)
        public static DiagramArrow ArrowOf(PlanOperator op, bool estimated) => new DiagramArrow(null, null, FiguresOf(op, estimated));

        // Every node a layout may show: the statement's, each operator's (by the operator itself) and the stub of each
        // one with inputs
        public static DiagramNode NodesOf(PlanStatement statement, ITextMeasurer measurer, out Dictionary<PlanOperator, DiagramNode> operators, out Dictionary<PlanOperator, DiagramNode> stubs)
        {
            var totals = new StatementTotals { Duration = statement.OperatorElapsedTotal, Cpu = statement.OperatorCpuTotal, Io = statement.OperatorReadsTotal };
            operators = new Dictionary<PlanOperator, DiagramNode>();
            stubs = new Dictionary<PlanOperator, DiagramNode>();
            foreach (var op in statement.Operators)
            {
                if (!operators.ContainsKey(op)) operators[op] = OperatorNode(statement, op, totals, measurer);
                if (op.Children.Count > 0 && !stubs.ContainsKey(op)) stubs[op] = Stub(statement, op, totals, measurer);
            }
            return StatementNode(statement, measurer);
        }

        #endregion

        #region Filling a node

        private static void Attach(DiagramNode parent, DiagramNode child)
        {
            child.Parent = parent;
            parent._children.Add(child);
        }

        private static void SetWarnings(DiagramNode n, IReadOnlyList<PlanWarning> warnings)
        {
            n.Warnings = WarningTexts(warnings);
            n.Badge = DiagramIcons.WarningBadge(warnings);
        }

        public static IReadOnlyList<string> WarningTexts(IReadOnlyList<PlanWarning> warnings)
        {
            var texts = new List<string>(warnings.Count);
            foreach (var w in warnings) { var t = DiagramData.WarningText(w); if (t != null) texts.Add(t); }
            return texts;
        }

        private static void SetStat(DiagramNode n, long? elapsed, long? step, long? cpu, long? cpuStep, bool hasInputs, double? durationPct, double? cpuPct,
            double? durationShade, double? cpuShade, ITextMeasurer m)
        {
            n.DurationPct = durationPct;
            n.CpuPct = cpuPct;
            n.DurationShade = durationShade;
            n.CpuShade = cpuShade;
            n.StatLines = (elapsed.HasValue ? 1 : 0) + (cpu.HasValue ? 1 : 0);
            double statW = 0;
            if (elapsed.HasValue)
            {
                n.DurationText = DiagramText.Cumulative(elapsed.Value, step, hasInputs);
                statW = m.Width(n.DurationText, DiagramFont.Small) + (Tinted(durationShade) ? 6 : 0); // A coloured line is a span with 3 px padding each side
            }
            if (cpu.HasValue)
            {
                n.CpuText = DiagramText.Cumulative(cpu.Value, cpuStep, hasInputs);
                statW = Math.Max(statW, m.Width(n.CpuText, DiagramFont.Small) + 6); // The CPU line is always a span
            }
            n.StatWidth = statW;
        }

        // Logical reads of a node: beside the icon, or a line under the time lines (as wide as their span when coloured)
        private static void SetReads(DiagramNode n, double? reads, bool beside, ITextMeasurer m)
        {
            if (!(reads > 0)) return;
            n.ReadsText = DiagramText.Reads(reads.Value);
            n.ReadsShade = Part(reads, n.Heaviest.Own(ShareKind.Reads));
            n.ReadsBeside = beside;
            if (beside) return;
            n.StatLines++;
            n.StatWidth = Math.Max(n.StatWidth, m.Width(n.ReadsText, DiagramFont.Small) + (Tinted(n.ReadsShade) ? 6 : 0));
        }

        // Node's box from its texts: width of the widest line plus padding; height of icon, NameGap and the lines
        private static void SetSize(DiagramNode n, ITextMeasurer m)
        {
            var nameW = m.Width(n.Label, DiagramFont.Node) + 6;
            var w = Math.Max(Math.Max(IconSize, nameW), n.Label2 != null ? m.Width(n.Label2, DiagramFont.Node) : 0) + 2 * NodePad;
            n.Width = w;
            n.Height = 2 * NodePad + IconSize + NameGap + LineHeight * (n.Label2 != null ? 2 : 1);
            n.Wide = Math.Max(w, n.StatWidth);
            // The alias and the reads start 7 px right of the icon; the reads are a span with 3 px padding each side
            var beside = n.Alias != null ? m.Width(n.Alias, DiagramFont.Node) : 0;
            if (n.ReadsBeside) beside = Math.Max(beside, m.Width(n.ReadsText, DiagramFont.Small) + 6);
            n.Beside = beside > 0 ? 7 + beside : 0;
        }

        #endregion

        #region Arrow routes

        // Border of a coloured arrow's head, width pixels outside its two sides (the base stays at the shaft): how much
        // further the base corners (Corner) and the tip (Tip) reach
        public static (double Corner, double Tip) HeadRim(int strokeWidth, double width)
        {
            double len = ArrowHeadLength(strokeWidth), half = ArrowHeadHalf(strokeWidth), side = Math.Sqrt(len * len + half * half);
            return (width * side / len, width * side / half);
        }

        // Where an arrow's head points, to the hundredth of a pixel
        private static (double, double) TipKey(DiagramArrow a) => (Math.Round(a.TipX, 2), Math.Round(a.TipY, 2));

        // Thickness by row count: logarithmic, relative to the statement's biggest arrow, 1..7; one row is drawn like zero
        public static int StrokeWidth(double rows, double maxRows)
        {
            if (!(maxRows > 1) || !(rows > 1)) return 1;
            var t = Math.Log(rows + 1) / Math.Log(maxRows + 1);
            return (int)RoundHalfUp(Math.Min(7, Math.Max(1, 1 + 6 * t * t)));
        }

        private static void Route(DiagramArrow ar, Dictionary<int, List<DiagramNode>> byCol, ITextMeasurer m)
        {
            ar.TipX = ar.Parent.IconRight + ArrowGap;
            ar.ShaftStart = ar.TipX + ArrowHeadLength(ar.StrokeWidth);
            ar.EndX = ar.Child.IconLeft - ArrowGap;
            ar.TipY = ar.Parent.IconCenterY;
            ar.EndY = ar.Child.IconCenterY;
            if (Math.Abs(ar.TipY - ar.EndY) < 0.5) ar.EndY = ar.TipY;
            ar.Half = ar.StrokeWidth / 2.0;
            ar.Lower = ar.EndY > ar.TipY + 0.5;
            ar.BendStart = ar.BendEnd = ar.ShaftStart;
            if (!ar.Lower)
            {
                ar.Points = new[] { new DiagramPoint(ar.EndX, ar.EndY), new DiagramPoint(ar.ShaftStart, ar.TipY) };
                PlaceHidden(ar, m);
                return;
            }
            Corridor(ar, byCol, out var left, out var right);
            var bendStart = Math.Min(ar.ShaftStart + ArrowStub, right - 2);
            if (bendStart < left) bendStart = Math.Min(left, right - 2);
            if (bendStart < ar.ShaftStart + 2) bendStart = Math.Min(ar.ShaftStart + 2, ar.EndX - ChildStub);
            var run = Math.Min(ar.EndY - ar.TipY, Math.Max(0, right - bendStart)); // 45 degrees when the room allows
            var bendEnd = bendStart + run;
            // Row count (and rows read) sits above the run: bend earlier (steeper) if the run is too short for it
            var labelWidth = m.Width(ar.RowsText, DiagramFont.Small);
            if (ar.ReadText != null) labelWidth = Math.Max(labelWidth, m.Width(ar.ReadText, DiagramFont.Small));
            // Past hidden operators the glyph sits on the run too, the data size under it as well
            if (ar.Hidden != null && !string.IsNullOrEmpty(ar.DataSizeText)) labelWidth = Math.Max(labelWidth, m.Width(ar.DataSizeText, DiagramFont.Small));
            var needBendEnd = ar.EndX - LabelInset - labelWidth - 6 - (ar.Hidden != null ? HiddenRoom(ar.Hidden.Count) : 0);
            if (bendEnd > needBendEnd) bendEnd = Math.Max(bendStart, needBendEnd);
            ar.BendStart = bendStart;
            ar.BendEnd = bendEnd;
            ar.Points = new[] { new DiagramPoint(ar.EndX, ar.EndY), new DiagramPoint(bendEnd, ar.EndY), new DiagramPoint(bendStart, ar.TipY), new DiagramPoint(ar.ShaftStart, ar.TipY) };
            PlaceHidden(ar, m);
        }

        #endregion

        #region Hidden operators and toggles

        // "+" glyphs of the hidden operators, the top one first: on the run at the child's row past the head or the
        // stub (siblings' arrows leave there), clear of the labels; a short run puts them up the descent, the last just
        // above the corner
        private static void PlaceHidden(DiagramArrow ar, ITextMeasurer m)
        {
            if (ar.Hidden == null) return;
            const double step = ToggleSize + HiddenGap;
            var n = ar.Hidden.Count;
            var glyphs = n * ToggleSize + (n - 1) * HiddenGap;
            var left = ar.EndX - LabelInset - LabelsWidth(ar.RowsText, ar.ReadText, ar.DataSizeText, m) - LineAir - glyphs;
            var start = (ar.Lower ? ar.BendEnd : ar.ShaftStart) + LineAir;
            var top = ar.EndY - ar.Half - LineAir - glyphs; // The first one's on the descent
            if (left < start && ar.Lower && top >= ar.TipY + ar.Half + LineAir)
            {
                var slope = (ar.BendEnd - ar.BendStart) / (ar.EndY - ar.TipY);
                var centre = ar.BendStart + (top + ToggleSize / 2 - ar.TipY) * slope;
                ar.HiddenAt = new DiagramPoint(centre - ToggleSize / 2, top);
                ar.HiddenStep = new DiagramPoint(step * slope, step);
                return;
            }
            var past = !ar.Lower && ar.Parent._children.Count > 1 ? ar.ShaftStart + ArrowStub + HiddenJunction : start;
            ar.HiddenAt = new DiagramPoint(Math.Max(start, Math.Min(past, left)), ar.EndY - ToggleSize / 2);
            ar.HiddenStep = new DiagramPoint(step, 0);
        }

        // Repeated collapse glyphs (DiagramArrow.Toggle): a parent's in a column in its arrows' order, left of the
        // descents, the first at its lower border; clear of nodes, arrows, labels and earlier copies
        // No room for the column: each at the first free place down its descent, left of the line, else right, else none
        private static void PlaceToggles(List<DiagramArrow> arrows, Dictionary<int, List<DiagramNode>> byCol, ITextMeasurer m)
        {
            const double gap = 3, step = 2;
            // Copies, nodes and arrows by height: a copy looks only at its own height. Scanning the whole statement for
            // every place made large layouts quadratic
            var placed = new Bands<DiagramPoint>();
            var nodesIn = new Dictionary<int, Bands<DiagramNode>>();
            foreach (var col in byCol)
            {
                var bands = nodesIn[col.Key] = new Bands<DiagramNode>();
                foreach (var n in col.Value) bands.Add(n, n.BoxTop, n.BoxBottom);
            }
            var overColumn = new Dictionary<int, Bands<DiagramArrow>>();
            foreach (var a in arrows)
                for (var c = Math.Min(a.Parent.Column, a.Child.Column); c <= Math.Max(a.Parent.Column, a.Child.Column); c++)
                {
                    if (!overColumn.TryGetValue(c, out var over)) overColumn[c] = over = new Bands<DiagramArrow>();
                    over.Add(a, Math.Min(a.TipY, a.EndY) - 20, Math.Max(a.TipY, a.EndY) + 20); // 20: the labels over and under the line
                }
            var labels = new Dictionary<DiagramArrow, (double Rows, double Read, double Size)>();
            (double Rows, double Read, double Size) LabelWidths(DiagramArrow o)
            {
                if (!labels.TryGetValue(o, out var w))
                    labels[o] = w = (string.IsNullOrEmpty(o.RowsText) ? 0 : m.Width(o.RowsText, DiagramFont.Small),
                        string.IsNullOrEmpty(o.ReadText) ? 0 : m.Width(o.ReadText, DiagramFont.Small),
                        string.IsNullOrEmpty(o.DataSizeText) ? 0 : m.Width(o.DataSizeText, DiagramFont.Small));
                return w;
            }
            bool Meets(double l, double t, double r, double b, double x0, double y0, double x1, double y1) => l < x1 && r > x0 && t < y1 && b > y0;

            var nearNodes = new HashSet<DiagramNode>();
            var nearArrows = new HashSet<DiagramArrow>();
            DiagramNode parent;
            bool Free(double l, double t)
            {
                double r = l + ToggleSize, b = t + ToggleSize;
                foreach (var p in placed.Near(t - gap - ToggleSize, b + gap))
                    if (Meets(l - gap, t - gap, r + gap, b + gap, p.X, p.Y, p.X + ToggleSize, p.Y + ToggleSize)) return false;
                foreach (var n in nearNodes)
                    if (n.Covers(l, t, r, b)) return false;
                foreach (var o in nearArrows)
                {
                    // Labels at the child end: rows (and rows read) above the line, size below; a label's box is 11 px
                    // above its baseline, 3 below
                    var w = LabelWidths(o);
                    if (w.Rows > 0 && Meets(l, t, r, b, o.LabelRight - w.Rows, o.RowsLabelBaseline - 11, o.LabelRight, o.RowsLabelBaseline + 3)) return false;
                    if (w.Read > 0 && Meets(l, t, r, b, o.LabelRight - w.Read, o.ReadLabelBaseline - 11, o.LabelRight, o.ReadLabelBaseline + 3)) return false;
                    if (w.Size > 0 && Meets(l, t, r, b, o.LabelRight - w.Size, o.SizeLabelBaseline - 11, o.LabelRight, o.SizeLabelBaseline + 3)) return false;
                    for (var k = 0; o.Hidden != null && k < o.Hidden.Count; k++)
                    {
                        var h = o.HiddenGlyph(k);
                        if (Meets(l - gap, t - gap, r + gap, b + gap, h.X, h.Y, h.X + ToggleSize, h.Y + ToggleSize)) return false;
                    }
                    // Its line, not a sibling's: a sibling's descent runs along it from the same bend and is kept clear
                    // of the same way
                    if (ReferenceEquals(o.Parent, parent)) continue;
                    var reach = o.Half + 1;
                    for (var i = 0; i < o.Points.Count; i++)
                    {
                        var p0 = o.Points[i];
                        var p1 = i + 1 < o.Points.Count ? o.Points[i + 1] : new DiagramPoint(o.TipX, o.TipY);
                        if (SegmentMeets(p0, p1, l - reach, t - reach, r + reach, b + reach)) return false;
                    }
                }
                return true;
            }

            double LineX(DiagramArrow a, double y) => a.BendStart + (a.BendEnd - a.BendStart) * (y - a.TipY) / (a.EndY - a.TipY);
            // Room between a copy and the line's edge: half stroke, 1 px border of a coloured arrow, air; measured
            // where the descent comes nearest (it leans right going down: top on its left, bottom on its right)
            double LeftOf(DiagramArrow a, double top) => LineX(a, top) - a.Half - 1 - LineAir - ToggleSize;
            double RightOf(DiagramArrow a, double top) => LineX(a, top + ToggleSize) + a.Half + 1 + LineAir;
            // What lies by a parent's descents between two heights: nodes and arrows of its column and the next one
            void Near(DiagramNode of, double first, double last)
            {
                nearNodes.Clear();
                nearArrows.Clear();
                parent = of;
                for (var c = of.Column; c <= of.Column + 1; c++)
                {
                    if (nodesIn.TryGetValue(c, out var nodes))
                        foreach (var n in nodes.Near(first, last + ToggleSize))
                            if (n.BoxBottom > first && n.BoxTop < last + ToggleSize) nearNodes.Add(n);
                    if (overColumn.TryGetValue(c, out var over))
                        foreach (var o in over.Near(first, last + ToggleSize))
                            if (Math.Max(o.TipY, o.EndY) + 20 > first && Math.Min(o.TipY, o.EndY) - 20 < last + ToggleSize)
                                nearArrows.Add(o);
                }
            }

            foreach (var group in arrows.Where(x => x.Lower && x.Child.HasToggle).GroupBy(x => x.Parent)
                .OrderBy(g => g.Key.Column).ThenBy(g => g.Key.Row))
            {
                // Descents in the order of the arrows, the nearer child first: a column of copies left of them all, the first at the parent's lower border
                var list = group.OrderBy(x => x.EndY).ToList();
                var top0 = Math.Max(list[0].TipY + list[0].Half, group.Key.BoxBottom) + 1;
                var left0 = list.Min(x => LeftOf(x, top0));
                Near(group.Key, top0, list.Max(x => x.EndY));
                var stacked = true;
                for (var i = 0; i < list.Count && stacked; i++)
                {
                    var top = top0 + i * (ToggleSize + gap);
                    stacked = top + ToggleSize <= list[i].EndY - list[i].Half - gap && Free(left0, top);
                }
                if (stacked)
                {
                    for (var i = 0; i < list.Count; i++)
                    {
                        list[i].Toggle = new DiagramPoint(left0, top0 + i * (ToggleSize + gap));
                        placed.Add(list[i].Toggle.Value, list[i].Toggle.Value.Y, list[i].Toggle.Value.Y);
                    }
                    continue;
                }
                // No room for the column: each copy on its own, the first free place down its descent
                foreach (var a in list)
                {
                    double first = top0, last = a.EndY - a.Half - gap - ToggleSize;
                    for (var top = first; top <= last; top += step)
                    {
                        // Left of the line, else right of it
                        var left = LeftOf(a, top);
                        if (!Free(left, top)) left = RightOf(a, top);
                        if (!Free(left, top)) continue;
                        a.Toggle = new DiagramPoint(left, top);
                        placed.Add(a.Toggle.Value, top, top);
                        break;
                    }
                }
            }
        }

        // Things by bands of height (Band pixels): those between two heights without a look at the others. One over
        // several bands comes once per band; the caller tests what it gets
        private sealed class Bands<T>
        {
            private const double Band = 128;
            private readonly Dictionary<int, List<T>> _bands = new Dictionary<int, List<T>>();

            private static int Of(double y) => (int)Math.Floor(y / Band);

            public void Add(T item, double top, double bottom)
            {
                for (var k = Of(top); k <= Of(bottom); k++)
                {
                    if (!_bands.TryGetValue(k, out var list)) _bands[k] = list = new List<T>();
                    list.Add(item);
                }
            }

            public IEnumerable<T> Near(double top, double bottom)
            {
                for (var k = Of(top); k <= Of(bottom); k++)
                    if (_bands.TryGetValue(k, out var list))
                        foreach (var item in list) yield return item;
            }
        }

        #endregion

        #region Geometry

        // Whether the segment from p0 to p1 crosses the rectangle (Liang-Barsky)
        private static bool SegmentMeets(DiagramPoint p0, DiagramPoint p1, double l, double t, double r, double b)
        {
            double dx = p1.X - p0.X, dy = p1.Y - p0.Y, t0 = 0, t1 = 1;
            bool Clip(double p, double q)
            {
                if (p == 0) return q >= 0;
                var u = q / p;
                if (p < 0) { if (u > t1) return false; if (u > t0) t0 = u; }
                else { if (u < t0) return false; if (u < t1) t1 = u; }
                return true;
            }
            return Clip(-dx, p0.X - l) && Clip(dx, r - p0.X) && Clip(-dy, p0.Y - t) && Clip(dy, b - p0.Y);
        }

        // Free corridor for a lower child's descent: from the parent's shaft to the child's stub, narrowed by the boxes
        // of both columns on the rows it crosses and what stands beside their icons
        private static void Corridor(DiagramArrow ar, Dictionary<int, List<DiagramNode>> byCol, out double left, out double right)
        {
            double yTop = ar.TipY + 0.5, yBottom = ar.EndY - 0.5;
            left = ar.ShaftStart + 2;
            right = ar.EndX - ChildStub;
            var cols = ar.Parent.Column == ar.Child.Column ? new[] { ar.Parent.Column } : new[] { ar.Parent.Column, ar.Child.Column };
            foreach (var c in cols)
            {
                if (!byCol.TryGetValue(c, out var colArr)) continue;
                for (var ci = FirstAtRow(colArr, ar.Parent.Row); ci < colArr.Count && colArr[ci].Row <= ar.Child.Row; ci++)
                {
                    var o = colArr[ci];
                    if (o == ar.Parent || o == ar.Child) continue;
                    if (o.BoxBottom <= yTop || o.BoxTop >= yBottom) continue;
                    if (o.BoxLeft >= ar.Parent.IconRight) right = Math.Min(right, o.BoxLeft - 6);
                    else if (o.BoxRight <= ar.Child.IconLeft) left = Math.Max(left, Math.Max(o.BoxRight + 4, o.IconRight + o.Beside + 4 + ar.Half));
                }
            }
        }

        private static int FirstAtRow(List<DiagramNode> col, int row)
        {
            int lo = 0, hi = col.Count;
            while (lo < hi) { var mid = (lo + hi) >> 1; if (col[mid].Row < row) lo = mid + 1; else hi = mid; }
            return lo;
        }

        // The nearest integer, halves up (towards +infinity): what the positions and figures of the diagram round to
        public static double RoundHalfUp(double x)
        {
            var f = Math.Floor(x);
            return x - f >= 0.5 ? f + 1 : f;
        }

        #endregion
    }
}
