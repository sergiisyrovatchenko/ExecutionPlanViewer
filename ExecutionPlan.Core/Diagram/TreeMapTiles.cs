using System;
using System.Collections.Generic;
using System.Linq;

namespace ExecutionPlan.Core.Diagram
{
    // One tree map of the Heavy Operators panel: a figure of the operators (DiagramCostMode) and its colour
    // (ShareKind), which tells the untitled maps apart. An actual plan has four, an estimated one only the cost
    public sealed class TreeMapGroup
    {
        public TreeMapGroup(string mode, ShareKind kind)
        {
            Mode = mode;
            Kind = kind;
        }

        // The DiagramCostMode the group shows
        public string Mode { get; }
        // The colour the group's tiles take (their depth comes from their part of the heaviest operator)
        public ShareKind Kind { get; }
    }

    // A tile: one operator, sized by its share of the shown statements, coloured by its part of their heaviest
    // (DiagramView's Tint). The last of a crowded plan stands for those left out (Operator null, Count)
    public sealed class TreeMapTile
    {
        public TreeMapTile(PlanOperator op, string label, string figure, double share, double part, int count)
        {
            Operator = op;
            Label = label;
            Figure = figure;
            Share = share;
            Part = part;
            Count = count;
        }

        // The operator the tile shows; null for the tile of the operators left out
        public PlanOperator Operator { get; }
        // The operator's name ("NonClustered Index Scan"); the rest's count
        public string Label { get; }
        // The operator's own figure of the group ("480 ms", "1,234 reads", "0.0123 cost"); null for the rest
        public string Figure { get; }
        // The operator's share of the operators shown in percent (the tile's area)
        public double Share { get; }
        // The colour depth: a part (0 to 1) of the heaviest operator's figure; 0 for the tile of the rest
        public double Part { get; }
        // Operators the tile stands for: 1, or the number left out
        public int Count { get; }
    }

    public static class TreeMapTiles
    {
        // Most tiles of one map, the rest as one tile: a plan of 10,000 operators stays readable and quick to paint; more would be specks too small to name
        public const int MaxTiles = 75;

        // Groups of a plan: times, reads and cost; an estimated one has the cost only. Its CPU and I/O are one
        // execution's: times the executions they overstate a repeated operator (spool, lookup) far beyond its cost
        public static IReadOnlyList<TreeMapGroup> Groups(PlanStatement st)
        {
            if (st != null && st.Plan.IsActual)
                return new[]
                {
                    new TreeMapGroup(DiagramCostMode.Duration, ShareKind.Duration),
                    new TreeMapGroup(DiagramCostMode.Cpu, ShareKind.Cpu),
                    new TreeMapGroup(DiagramCostMode.Io, ShareKind.Reads),
                    new TreeMapGroup(DiagramCostMode.Cost, ShareKind.Cost),
                };
            return new[] { new TreeMapGroup(DiagramCostMode.Cost, ShareKind.Cost) };
        }

        // Tiles of one group: operators with a figure above zero, ordered as "Heaviest by ..." (DiagramLayout.Ranked).
        // Area is the share of them all, colour the part of the heaviest. Empty when there are none
        public static List<TreeMapTile> Build(IEnumerable<PlanStatement> statements, string mode, int maxTiles = MaxTiles)
        {
            var tiles = new List<TreeMapTile>();
            if (statements == null) return tiles;
            var kind = DiagramCostMode.Kind(DiagramCostMode.Normalize(mode));
            var shown = DiagramLayout.Ranked(statements, op => DiagramLayout.Own(op, kind));
            if (shown.Count == 0) return tiles;
            var total = shown.Sum(x => x.Value);
            var heaviest = shown[0].Value;

            var limit = Math.Max(1, maxTiles);
            var direct = shown.Count > limit ? limit - 1 : shown.Count;
            for (var i = 0; i < direct; i++)
            {
                var op = shown[i].Op;
                var value = shown[i].Value;
                tiles.Add(new TreeMapTile(op, OperatorCatalog.Label(op) ?? "", DiagramText.Own(op, kind), value / total * 100, value / heaviest, 1));
            }
            if (shown.Count > direct)
            {
                var rest = shown.Skip(direct).ToList();
                tiles.Add(new TreeMapTile(null, rest.Count + " more operators", null, rest.Sum(x => x.Value) / total * 100, 0, rest.Count));
            }
            return tiles;
        }
    }
}
