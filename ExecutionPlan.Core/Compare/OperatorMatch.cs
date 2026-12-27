using ExecutionPlan.Core.Diagram;
using ExecutionPlan.Core.Text;
using System;
using System.Collections.Generic;
using System.Linq;

namespace ExecutionPlan.Core.Compare
{
    // What became of an operator of a statement pair (OperatorMatch)
    public enum OperatorChange
    {
        // The same operation on the same object in both plans
        Same,
        // Counterpart does it another way: another operator (Nested Loops became Hash Match), logical operation (Inner Join became Left Semi Join) or index
        Changed,
        // Only in A: gone in B
        Removed,
        // Only in B: new
        Added
    }

    // Operators of a statement pair's two sides matched one to one, so a change in the plan's shape is seen at once. First
    // the readers of a table (same index and operator first, then the nearest), then up and down from every pair, stepping
    // over one operator put in between (a new Sort over a scan), then the rest of one operation, the nearest first
    // Without a counterpart: removed or added
    public sealed class OperatorMatch
    {
        #region Setup

        private readonly IReadOnlyList<PlanStatement> _a, _b;
        private readonly Dictionary<PlanOperator, PlanOperator> _counterpart = new Dictionary<PlanOperator, PlanOperator>();
        private readonly Dictionary<PlanOperator, double> _place = new Dictionary<PlanOperator, double>(); // 0..1 through its side, the trees in order
        private readonly Dictionary<PlanOperator, int> _depth = new Dictionary<PlanOperator, int>();
        private readonly List<PlanOperator> _opsA, _opsB;

        // A larger group of one operation is matched in order: its pairs are its size squared
        private const int MaxGroup = 300;

        private OperatorMatch(IReadOnlyList<PlanStatement> a, IReadOnlyList<PlanStatement> b)
        {
            _a = a;
            _b = b;
            _opsA = Walk(a);
            _opsB = Walk(b);
        }

        // The operators of a (A's statements of a pair) matched to those of b
        public static OperatorMatch Of(IReadOnlyList<PlanStatement> a, IReadOnlyList<PlanStatement> b)
        {
            var m = new OperatorMatch(a, b);
            // The tables read: the same index and operator first
            m.Greedy(op => op.Object != null && (Role(op) == "access" || Role(op) == "lookup") ? Role(op) + "|" + TableOf(op) : null,
                (x, y) => (SameIndex(x, y) ? 4 : 0) + (x.PhysicalOp == y.PhysicalOp ? 2 : 0) + (Same(x.Object.Alias, y.Object.Alias) ? 1 : 0));
            // The roots of the statements side by side
            for (var i = 0; i < Math.Min(a.Count, b.Count); i++)
            {
                var x = a[i].Root;
                var y = b[i].Root;
                if (x != null && y != null && m.Free(x, y) && Role(x) == Role(y)) m.Pair(x, y);
            }
            m.Spread();
            // The rest: the same operation
            m.Greedy(op => op.PhysicalOp + "|" + op.LogicalOp, (x, y) => m.Neighbours(x, y));
            m.Spread();
            return m;
        }

        #endregion

        #region Counterparts and changes

        // The operator's counterpart on the other side; null for one removed or added
        public PlanOperator CounterpartOf(PlanOperator op) => op != null && _counterpart.TryGetValue(op, out var c) ? c : null;

        // The statement's counterpart in the same place on the other side (the last for a split's or merge's extra
        // statements); null when there is none
        public PlanStatement CounterpartOf(PlanStatement st)
        {
            var ofA = _a.Contains(st);
            var side = ofA ? _a : _b;
            var other = ofA ? _b : _a;
            return other.Count == 0 ? null : other[Math.Min(side.ToList().IndexOf(st), other.Count - 1)];
        }

        // Whether the operator is one of A's
        public bool IsOfA(PlanOperator op) => _a.Contains(op.Statement);

        public OperatorChange ChangeOf(PlanOperator op)
        {
            var c = CounterpartOf(op);
            if (c == null) return IsOfA(op) ? OperatorChange.Removed : OperatorChange.Added;
            return WhatChanged(op, c) == null ? OperatorChange.Same : OperatorChange.Changed;
        }

        // What another operator does differently ("Nested Loops → Hash Match", "[IX_A] → [IX_B]", in the order given);
        // null when nothing
        public static string WhatChanged(PlanOperator from, PlanOperator to)
        {
            var parts = new List<string>();
            if (Name(from) != Name(to)) parts.Add(Name(from) + " → " + Name(to));
            else if (!Same(from.LogicalOp, to.LogicalOp)) parts.Add(from.LogicalOp + " → " + to.LogicalOp);
            if (from.Object != null && to.Object != null && !SameIndex(from, to))
                parts.Add((from.Object.Index ?? "heap") + " → " + (to.Object.Index ?? "heap"));
            return parts.Count == 0 ? null : string.Join("; ", parts);
        }

        #endregion

        #region Tooltip

        // Node's tooltip with the counterpart ahead of its own rows: what changed, each figure A's → B's with the
        // change in percent. The statement's node has its own
        public DiagramTooltip Tooltip(DiagramNode node)
        {
            var op = node.Operator;
            if (op == null) return node.Tooltip;
            var ofA = IsOfA(op);
            var c = CounterpartOf(op);
            var other = StatementPair.Letter(!ofA);
            var rows = new List<KeyValuePair<string, string>>();
            void Row(string key, string value) { if (!string.IsNullOrEmpty(value)) rows.Add(new KeyValuePair<string, string>(key, value)); }
            if (c == null)
            {
                Row("Compared", (ofA ? "Removed" : "Added") + ": not in " + other);
                return node.Tooltip.Leading(rows);
            }
            PlanOperator a = ofA ? op : c, b = ofA ? c : op;
            Row("In " + other, Side(c) + ", node " + c.NodeId + ": " + DiagramData.Operation(c).Value);
            Row("Changed", WhatChanged(a, b));
            var actual = a.Statement.Plan.IsActual && b.Statement.Plan.IsActual;
            if (actual)
            {
                Row("Duration", Against(a, b, ShareKind.Duration));
                Row("CPU", Against(a, b, ShareKind.Cpu));
                Row("Actual Rows", Against(a.ActualRows, b.ActualRows, v => Figures.Count((long)v)));
                Row("Logical Reads", Against(a, b, ShareKind.Reads));
                Row("Executions", Against(a.ActualExecutions, b.ActualExecutions, v => Figures.Count((long)v)));
            }
            else Row("Estimated Rows", Against(a.EstimateRowsTotal, b.EstimateRowsTotal, DiagramText.Rows));
            Row("Estimated Cost", Against(a, b, ShareKind.Cost));
            return node.Tooltip.Leading(rows);
        }

        // "B3", "A5": the operator's statement
        private string Side(PlanOperator op) => StatementPair.Name(IsOfA(op), op.Statement);

        private static string Against(PlanOperator a, PlanOperator b, ShareKind kind) =>
            Against(DiagramLayout.Own(a, kind), DiagramLayout.Own(b, kind), v => kind == ShareKind.Duration || kind == ShareKind.Cpu ? DiagramText.Ms(v)
                : kind == ShareKind.Reads ? Figures.Count((long)v) : Figures.Cost(v));

        // "0.9 s → 0.1 s (−89%)", "48,210 → 48,210", "0 → N/A" when one has no figure; null when neither has it
        private static string Against(double? a, double? b, Func<double, string> write)
        {
            if (a == null && b == null) return null;
            string Of(double? v) => v.HasValue ? write(v.Value) : "N/A";
            var text = Of(a) + " → " + Of(b);
            if (a > 0 && b.HasValue && Of(a) != Of(b))
            {
                var change = (b.Value - a.Value) / a.Value * 100;
                text += " (" + (change > 0 ? "+" : "−") + Math.Abs(change).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + "%)";
            }
            return text;
        }

        #endregion

        #region Matching

        private bool Free(PlanOperator x, PlanOperator y) => !_counterpart.ContainsKey(x) && !_counterpart.ContainsKey(y);

        private void Pair(PlanOperator x, PlanOperator y)
        {
            _counterpart[x] = y;
            _counterpart[y] = x;
        }

        // Unmatched operators of each side grouped by key (null: not matched here), pairs taken best first: score, then the nearest in the trees
        private void Greedy(Func<PlanOperator, string> key, Func<PlanOperator, PlanOperator, double> score)
        {
            var left = _opsB.Where(op => !_counterpart.ContainsKey(op)).ToLookup(op => key(op) ?? "");
            foreach (var group in _opsA.Where(op => !_counterpart.ContainsKey(op)).GroupBy(op => key(op) ?? ""))
            {
                if (group.Key == "") continue;
                var xs = group.ToList();
                var ys = left[group.Key].ToList();
                if (ys.Count == 0) continue;
                if (xs.Count > MaxGroup || ys.Count > MaxGroup)
                {
                    for (var i = 0; i < Math.Min(xs.Count, ys.Count); i++) Pair(xs[i], ys[i]);
                    continue;
                }
                var pairs = from x in xs from y in ys select (x, y, s: score(x, y) - Distance(x, y));
                foreach (var (x, y, _) in pairs.OrderByDescending(p => p.s).ToList())
                    if (Free(x, y)) Pair(x, y);
            }
        }

        // How far apart two operators are in their trees: their place through their side and their depth
        private double Distance(PlanOperator x, PlanOperator y) => Math.Abs(_place[x] - _place[y]) + 0.1 * Math.Abs(_depth[x] - _depth[y]);

        // Pairs around this pair: its parents matched to each other, children of each matched to each other
        private double Neighbours(PlanOperator x, PlanOperator y) =>
            (y.Parent != null && CounterpartOf(x.Parent) == y.Parent ? 2 : 0) + x.Children.Count(cx => y.Children.Contains(CounterpartOf(cx)));

        // Up and down from the pairs until no pair is added
        private void Spread()
        {
            bool more;
            do more = Up() | Down();
            while (more);
        }

        // Parents of a pair matched when they do the same kind of work; an operator over a single input only one side has (a Sort over a scan) is stepped over
        private bool Up()
        {
            var added = false;
            foreach (var x in _opsA.Where(op => _counterpart.ContainsKey(op)).ToList())
            {
                var y = _counterpart[x];
                PlanOperator px = x.Parent, py = y.Parent;
                if (px == null || py == null || !Free(px, py)) continue;
                if (Role(px) == Role(py)) { Pair(px, py); added = true; }
                else if (py.Children.Count == 1 && py.Parent != null && Free(px, py.Parent) && Role(py.Parent) == Role(px)) { Pair(px, py.Parent); added = true; }
                else if (px.Children.Count == 1 && px.Parent != null && Free(px.Parent, py) && Role(px.Parent) == Role(py)) { Pair(px.Parent, py); added = true; }
            }
            return added;
        }

        // Children of a pair matched kind by kind in their order; one only one side has, over a single input of the other's kind, is stepped over
        private bool Down()
        {
            var added = false;
            foreach (var x in _opsA.Where(op => _counterpart.ContainsKey(op)).ToList())
            {
                var y = _counterpart[x];
                var xs = x.Children.Where(c => !_counterpart.ContainsKey(c)).ToList();
                var ys = y.Children.Where(c => !_counterpart.ContainsKey(c)).ToList();
                if (xs.Count == 0 || ys.Count == 0) continue;
                var paired = false;
                foreach (var role in xs.Select(Role).Distinct().ToList())
                {
                    var xr = xs.Where(c => Role(c) == role).ToList();
                    var yr = ys.Where(c => Role(c) == role).ToList();
                    for (var i = 0; i < Math.Min(xr.Count, yr.Count); i++) { Pair(xr[i], yr[i]); paired = added = true; }
                }
                if (!paired && xs.Count == 1 && ys.Count == 1)
                {
                    PlanOperator cx = xs[0], cy = ys[0];
                    if (cy.Children.Count == 1 && Free(cx, cy.Children[0]) && Role(cy.Children[0]) == Role(cx)) { Pair(cx, cy.Children[0]); added = true; }
                    else if (cx.Children.Count == 1 && Free(cx.Children[0], cy) && Role(cx.Children[0]) == Role(cy)) { Pair(cx.Children[0], cy); added = true; }
                }
            }
            return added;
        }

        // Operators of the statements, each tree from its root down, with their place through the side and depth
        private List<PlanOperator> Walk(IReadOnlyList<PlanStatement> statements)
        {
            var all = new List<PlanOperator>();
            void Visit(PlanOperator op, int depth)
            {
                all.Add(op);
                _depth[op] = depth;
                foreach (var c in op.Children) Visit(c, depth + 1);
            }
            foreach (var st in statements) if (st.Root != null) Visit(st.Root, 0);
            for (var i = 0; i < all.Count; i++) _place[all[i]] = all.Count == 1 ? 0 : (double)i / (all.Count - 1);
            return all;
        }

        // Kind of work: join, aggregate, sort, spool, read of a table (a lookup apart), else the operator itself
        private static string Role(PlanOperator op)
        {
            if (op.Lookup) return "lookup";
            string logical = op.LogicalOp ?? "", physical = op.PhysicalOp ?? "";
            if (logical.Contains("Join") || logical.Contains("Apply") || physical == "Nested Loops" || physical == "Merge Join" || physical == "Adaptive Join") return "join";
            if (logical.Contains("Aggregate") || (logical.Contains("Distinct") && !physical.Contains("Sort"))) return "aggregate";
            if (physical.Contains("Sort")) return "sort";
            if (physical.Contains("Spool")) return "spool";
            if (op.Object != null && (physical.Contains("Scan") || physical.Contains("Seek"))) return "access";
            return physical;
        }

        // The operator as its node names it: "Key Lookup", else the physical operator
        private static string Name(PlanOperator op) => op.LookupKind ?? op.PhysicalOp;

        // The table read, its schema with it (the database left out: the same table in two copies of a database)
        private static string TableOf(PlanOperator op) => (op.Object.Schema + "." + op.Object.Table).ToLowerInvariant();

        // The key of a temporary table has another name on every run
        private static bool SameIndex(PlanOperator x, PlanOperator y) => Same(SqlVocabulary.IndexName(x.Object.Index), SqlVocabulary.IndexName(y.Object.Index));

        private static bool Same(string x, string y) => string.Equals(x ?? "", y ?? "", StringComparison.OrdinalIgnoreCase);

        #endregion
    }
}
