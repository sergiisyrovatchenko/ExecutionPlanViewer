using System;
using System.Collections.Generic;
using System.Linq;

namespace ExecutionPlan.Core.Diagram
{
    // Operators' shares of their statement, "Heaviest by ...", heat and colour depth: for the layout, the tooltips, the Heavy Operators panel and the tree map
    public static partial class DiagramLayout
    {
        #region Shares

        // Operator's own share of its statement in percent by DiagramCostMode: cost, elapsed, CPU or logical reads (with LOB); null when the plan has no such figure
        public static double? Share(PlanOperator op, string mode)
        {
            var st = op.Statement;
            switch (DiagramCostMode.Normalize(mode))
            {
                case DiagramCostMode.Duration: return Pct(op.ElapsedStepMs, st.OperatorElapsedTotal);
                case DiagramCostMode.Cpu: return Pct(op.CpuStepMs, st.OperatorCpuTotal);
                case DiagramCostMode.Io: return Pct(op.ActualReads, st.OperatorReadsTotal);
                default: return op.CostPercent;
            }
        }

        // Operators by their own figure of kind (without the inputs), the heaviest first, ties in plan order; those with none of it left out. For "Heaviest by ..."
        public static List<PlanOperator> Heaviest(IEnumerable<PlanStatement> statements, ShareKind kind) =>
            Ranked(statements, op => Own(op, kind)).Select(x => x.Op).ToList();

        // Operators with their value, the largest first, ties in plan order; no value above zero or not finite: left
        // out. Orders both Heaviest and the Heavy Operators tiles (TreeMapTiles)
        public static List<(PlanOperator Op, double Value)> Ranked(IEnumerable<PlanStatement> statements, Func<PlanOperator, double?> value) =>
            statements.Where(s => s != null).SelectMany(s => s.Operators).Select(op => (Op: op, Value: value(op) ?? 0))
                .Where(x => x.Value > 0 && !double.IsInfinity(x.Value)).OrderByDescending(x => x.Value).ToList();

        // The heaviest operator by own duration, then CPU, reads, cost (Own); null for none
        public static PlanOperator HeaviestOperator(IEnumerable<PlanOperator> operators) =>
            operators.OrderByDescending(o => Own(o, ShareKind.Duration) ?? -1)
                .ThenByDescending(o => Own(o, ShareKind.Cpu) ?? -1)
                .ThenByDescending(o => Own(o, ShareKind.Reads) ?? -1)
                .ThenByDescending(o => o.OperatorCost)
                .FirstOrDefault();

        // The operator's own figure of kind that Heaviest orders by; null without one
        public static double? Own(PlanOperator op, ShareKind kind)
        {
            switch (kind)
            {
                case ShareKind.Duration: return op.ElapsedStepMs;
                case ShareKind.Cpu: return op.CpuStepMs;
                case ShareKind.Reads: return op.ActualReads;
                case ShareKind.Cost: return op.OperatorCost;
                default: return null;
            }
        }

        // Operator's figure with its inputs as a share of the statement's total: time (a batch-mode operator's counters
        // hold its own only), reads of all the operators', or subtree cost; null when the plan has none
        public static double? TotalShare(PlanOperator op, string mode)
        {
            var st = op.Statement;
            switch (mode)
            {
                case DiagramCostMode.Duration: return op.ElapsedCumulativeMs.HasValue ? Pct(op.ElapsedCumulativeMs, st.DurationMs) : null;
                case DiagramCostMode.Cpu: return op.CpuCumulativeMs.HasValue ? Pct(op.CpuCumulativeMs, st.CpuMs) : null;
                // The logical reads with the inputs' (PlanOperator.ActualReadsCumulative) of all the operators'
                case DiagramCostMode.Io: return op.ActualReadsCumulative.HasValue ? Pct(op.ActualReadsCumulative, st.OperatorReadsTotal) : null;
                case DiagramCostMode.Cost: return op.SubtreeCostPercent;
                default: return null; // An unknown mode, Share takes it as the cost
            }
        }

        // Statement's own time (PlanStatement.ElapsedStepMs / CpuStepMs) as a share of its total; null without it
        public static double? StatementShare(PlanStatement st, string mode) =>
            mode == DiagramCostMode.Duration ? (st.ElapsedStepMs.HasValue ? Pct(st.ElapsedStepMs, st.DurationMs) : null)
            : mode == DiagramCostMode.Cpu ? (st.CpuStepMs.HasValue ? Pct(st.CpuStepMs, st.CpuMs) : null) : null;

        #endregion

        #region Heat shades

        // What the navigator's hotspots show (DiagramNavigator.DrawHotspots), in the order their colour is picked (Heat)
        public static readonly ShareKind[] HeatKinds = { ShareKind.Duration, ShareKind.Cpu, ShareKind.Reads, ShareKind.Cost };

        // Own shares in percent by NodeId, in HeatKinds' order: elapsed, CPU, reads, cost; an estimated plan has only the cost
        public static Dictionary<int, double[]> HeatShares(PlanStatement st)
        {
            var shares = new Dictionary<int, double[]>();
            var actual = st.Plan.IsActual;
            foreach (var op in st.Operators)
            {
                var s = new double[HeatKinds.Length];
                if (actual)
                {
                    s[0] = Share(op, DiagramCostMode.Duration) ?? 0;
                    s[1] = Share(op, DiagramCostMode.Cpu) ?? 0;
                    s[2] = Share(op, DiagramCostMode.Io) ?? 0;
                }
                s[3] = double.IsNaN(op.CostPercent) ? 0 : op.CostPercent;
                shares[op.NodeId] = s;
            }
            return shares;
        }

        // Each statement's part of the shown statements' totals by HeatKinds (1 when alone): weighs the hotspots, so a
        // spot is a share of them all. One pass: a batch may show thousands
        public static Dictionary<PlanStatement, double[]> HeatWeights(IReadOnlyList<PlanStatement> shown)
        {
            var parts = new Dictionary<PlanStatement, double[]>(shown.Count);
            var sum = new double[HeatKinds.Length];
            foreach (var s in shown)
            {
                var t = new double[] { s.OperatorElapsedTotal ?? 0, s.OperatorCpuTotal ?? 0, s.OperatorReadsTotal ?? 0, s.OperatorCostTotal };
                for (var k = 0; k < sum.Length; k++) sum[k] += t[k];
                parts[s] = t;
            }
            foreach (var t in parts.Values)
                for (var k = 0; k < sum.Length; k++) t[k] = sum[k] > 0 ? t[k] / sum[k] : 0;
            return parts;
        }

        #endregion

        #region Hotspots

        // Spot of the navigator's picture: icon centre of the piece's heaviest operator (canvas pixels), what the colour stands for and its share
        public struct Hotspot
        {
            public double X, Y, Share;
            public ShareKind Kind;
        }

        // Hotspots of a statement, shares weighed by part (HeatWeights). Neighbours (operator and input) with CriticalMinPct
        // % or more each are one piece, shares summed; an operator hidden on an arrow counts with the arrow's
        // The spot is on the piece's heaviest operator: its centre of weight may fall on an arrow. A folded subtree is
        // a spot of its own, counted as CriticalSkeleton does
        public static List<Hotspot> Hotspots(StatementLayout layout, double[] part)
        {
            return DeepTree.Walk(layout.Statement, () => HotspotsOf(layout, part));
        }

        private static List<Hotspot> HotspotsOf(StatementLayout layout, double[] part)
        {
            var shares = HeatShares(layout.Statement);
            var kinds = HeatKinds.Length;
            // Hot operators by NodeId: node, weighed shares, own CPU and elapsed ms (a stub's with inputs); and the piece each is in (union-find)
            var hot = new Dictionary<int, (DiagramNode Node, double[] Shares, double Cpu, double Elapsed)>();
            var piece = new Dictionary<int, int>();
            foreach (var n in layout.Nodes)
            {
                if (n.Operator == null) continue;
                var s = new double[kinds];
                double cpu = 0, elapsed = 0;
                foreach (var o in n.IsStub ? n.Inside : (n.Passed ?? new List<DiagramNode>()).Select(h => h.Operator).Append(n.Operator))
                {
                    if (n.IsStub) AddCritical(s, o, shares, part);
                    else if (shares.TryGetValue(o.NodeId, out var own)) for (var k = 0; k < kinds; k++) s[k] += own[k] * part[k];
                    cpu += o.CpuStepMs ?? 0;
                    elapsed += o.ElapsedStepMs ?? 0;
                }
                if (!s.Any(v => v >= CriticalMinPct)) continue;
                hot[n.Operator.NodeId] = (n, s, cpu, elapsed);
                piece[n.Operator.NodeId] = n.Operator.NodeId;
            }
            int Root(int id) { while (piece[id] != id) id = piece[id] = piece[piece[id]]; return id; }
            foreach (var h in hot.Values)
            {
                var parent = h.Node.Parent?.Operator; // Past the hidden ones
                if (parent != null && !h.Node.IsStub && hot.ContainsKey(parent.NodeId)) piece[Root(h.Node.Operator.NodeId)] = Root(parent.NodeId);
            }
            var spots = new List<Hotspot>();
            foreach (var members in hot.Values.GroupBy(h => Root(h.Node.Operator.NodeId)))
            {
                var sum = new double[kinds];
                double heaviest = 0, cpu = 0, elapsed = 0;
                DiagramNode at = null;
                foreach (var h in members)
                {
                    cpu += h.Cpu;
                    elapsed += h.Elapsed;
                    var w = h.Shares.Sum();
                    for (var k = 0; k < kinds; k++) sum[k] += h.Shares[k];
                    if (w > heaviest) { heaviest = w; at = h.Node; }
                }
                if (at == null) continue;
                var heat = Heat(sum, cpu > elapsed);
                spots.Add(new Hotspot { X = at.CenterX, Y = at.IconCenterY, Kind = heat.Key, Share = heat.Value });
            }
            return spots;
        }

        #endregion

        #region Helpers

        // Share a spot shows: the first of elapsed, CPU, reads, cost with CriticalMinPct % or more; CPU first when it is over the elapsed time (parallel threads)
        private static KeyValuePair<ShareKind, double> Heat(double[] shares, bool cpuOverElapsed)
        {
            var i = cpuOverElapsed && shares[1] >= CriticalMinPct ? 1 : Array.FindIndex(shares, v => v >= CriticalMinPct);
            return new KeyValuePair<ShareKind, double>(HeatKinds[i], shares[i]);
        }

        // Null when the statement has no such figure, 0 for an operator without it
        private static double? Pct(double? value, double? total)
        {
            if (total == null) return null;
            if (!value.HasValue) return 0;
            return total > 0 ? value.Value / total.Value * 100 : 0;
        }

        // A colour's depth: value as a part (0 to 1) of heaviest; null without either
        public static double? Part(double? value, double heaviest) =>
            value.HasValue && heaviest > 0 ? Math.Max(0, Math.Min(1, value.Value / heaviest)) : (double?)null;

        // Whether a part (Part) gets a colour: under ShareMinPct % of the heaviest it does not
        public static bool Tinted(double? part) => part.HasValue && part.Value * 100 >= ShareMinPct;

        #endregion

        #region The heaviest of a statement

        // 100 % of the diagram's colours within a statement: the heaviest own figure of a kind (time lines) and the
        // highest percentage of a mode (above an operator); 0 without one
        // Worked out once per statement and read without a lock; a node keeps it (DiagramNode.Heaviest)
        public static double HeaviestOwn(PlanStatement statement, ShareKind kind) => HeaviestOf(statement).Own(kind);

        public static double HeaviestShare(PlanStatement statement, string mode) => HeaviestOf(statement).Share(mode);

        internal static StatementHeaviest HeaviestOf(PlanStatement statement) => Heaviests.GetValue(statement, NewHeaviest);

        internal sealed class StatementHeaviest
        {
            private readonly double[] _own = new double[Enum.GetValues(typeof(ShareKind)).Length];
            private readonly double[] _share = new double[DiagramCostMode.All.Length];

            public StatementHeaviest(PlanStatement statement)
            {
                foreach (var op in statement.Operators)
                {
                    for (var k = 0; k < _own.Length; k++)
                    {
                        var v = DiagramLayout.Own(op, (ShareKind)k);
                        if (v > _own[k]) _own[k] = v.Value;
                    }
                    for (var m = 0; m < _share.Length; m++)
                    {
                        var v = DiagramLayout.Share(op, DiagramCostMode.All[m]);
                        if (v > _share[m]) _share[m] = v.Value;
                    }
                }
            }

            public double Own(ShareKind kind) => _own[(int)kind];

            // A mode not of DiagramCostMode.All is the cost's, as DiagramCostMode.Normalize has it
            public double Share(string mode) => _share[Math.Max(0, Array.IndexOf(DiagramCostMode.All, mode))];
        }

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<PlanStatement, StatementHeaviest>.CreateValueCallback NewHeaviest = statement => new StatementHeaviest(statement);

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<PlanStatement, StatementHeaviest> Heaviests =
            new System.Runtime.CompilerServices.ConditionalWeakTable<PlanStatement, StatementHeaviest>();

        #endregion
    }
}
