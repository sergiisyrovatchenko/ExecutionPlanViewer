using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ExecutionPlan.Core.Diagram;

namespace ExecutionPlan.Tests
{
    // Tiles of the Heavy Operators panel: the groups of a plan, each tile's area, colour part, name and figure
    [TestClass]
    public class TreeMapTileTests
    {
        [TestMethod]
        public void Groups_ActualPlan_HasTimesReadsAndCost_EstimatedPlan_HasTheCostOnly()
        {
            var actual = Samples.Plan(Samples.Example02).Statements.First(s => s.Plan.IsActual);
            CollectionAssert.AreEqual(new[] { DiagramCostMode.Duration, DiagramCostMode.Cpu, DiagramCostMode.Io, DiagramCostMode.Cost },
                TreeMapTiles.Groups(actual).Select(g => g.Mode).ToArray(), "an actual plan");
            var estimated = Samples.Plan(Samples.Example04).Statements[0];
            CollectionAssert.AreEqual(new[] { DiagramCostMode.Cost },
                TreeMapTiles.Groups(estimated).Select(g => g.Mode).ToArray(), "an estimated plan");
        }

        // Tiles of a statement or of all of a plan's: operators with a figure, heaviest first as "Heaviest by ..."
        // orders them, named as the plan names them; the areas add up to 100 % and the heaviest is full; one
        // statement's cost tiles are the operators' cost percentages
        [TestMethod]
        public void Tiles_AreTheHeaviestOperators_OfOneStatementOrAll()
        {
            var tiled = 0;
            foreach (var name in new[] { Samples.Example02, Samples.Example04 })
            {
                var plan = Samples.Plan(name);
                foreach (var shown in plan.Statements.Select(st => new[] { st }).Concat(new[] { plan.Statements.ToArray() }))
                    foreach (var group in TreeMapTiles.Groups(shown[0]))
                    {
                        var tiles = TreeMapTiles.Build(shown, group.Mode);
                        var what = name + " (" + shown.Length + " statements) " + group.Mode;
                        if (tiles.Count == 0) continue;
                        tiled++;
                        if (tiles.Count < TreeMapTiles.MaxTiles)
                            CollectionAssert.AreEqual(DiagramLayout.Heaviest(shown, DiagramCostMode.Kind(group.Mode)), tiles.Select(t => t.Operator).ToList(), what + ": the heaviest operators, in order");
                        for (var i = 1; i < tiles.Count; i++) Assert.IsTrue(tiles[i].Operator == null || tiles[i - 1].Share >= tiles[i].Share, what + ": heaviest first (the rest last)");
                        Assert.AreEqual(100, tiles.Sum(t => t.Share), 1e-6, what + ": the areas are all of them");
                        Assert.AreEqual(1, tiles[0].Part, 1e-9, what + ": the heaviest is full");
                        foreach (var t in tiles.Where(t => t.Operator != null))
                        {
                            Assert.AreEqual(OperatorCatalog.Label(t.Operator), t.Label, what + ": the operator's name alone");
                            Assert.IsFalse(string.IsNullOrEmpty(t.Figure), what + ": node " + t.Operator.NodeId + " has its figure");
                            Assert.AreEqual(t.Share / tiles[0].Share, t.Part, 1e-9, what + ": its part of the heaviest");
                            if (shown.Length == 1 && group.Mode == DiagramCostMode.Cost && tiles.Count < TreeMapTiles.MaxTiles)
                                Assert.AreEqual(t.Operator.CostPercent, t.Share, 1e-6, what + ": node " + t.Operator.NodeId + ", the plan's percentage");
                        }
                    }
            }
            Assert.IsTrue(tiled > 3, "tree maps in both kinds of plan: " + tiled);
        }

        // More operators than the tiles allow: the largest, and one tile for the rest with their share
        [TestMethod]
        public void Crowded_KeepsTheLargest_AndOneTileForTheRest()
        {
            var st = Samples.Plan(Samples.Example02).Statements.OrderByDescending(s => s.Operators.Count).First();
            var mode = DiagramCostMode.Cost;
            var all = TreeMapTiles.Build(new[] { st }, mode);
            Assert.IsTrue(all.Count > 4, "the sample has operators to leave out: " + all.Count);

            var tiles = TreeMapTiles.Build(new[] { st }, mode, 4);
            Assert.AreEqual(4, tiles.Count, "the limit, the rest as the last tile");
            CollectionAssert.AreEqual(all.Take(3).Select(t => t.Operator).ToArray(), tiles.Take(3).Select(t => t.Operator).ToArray(), "the largest kept");
            var rest = tiles[3];
            Assert.IsNull(rest.Operator, "the rest is not an operator");
            Assert.AreEqual(all.Count - 3, rest.Count, "the operators left out");
            Assert.AreEqual(0, rest.Part, "no colour for the rest");
            Assert.AreEqual(all.Sum(t => t.Share), tiles.Sum(t => t.Share), 1e-9, "the shares add up to the same");
        }

        [TestMethod]
        public void NoStatement_NoTiles()
        {
            Assert.AreEqual(0, TreeMapTiles.Build(null, DiagramCostMode.Cost).Count);
        }
    }
}
