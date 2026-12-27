using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ExecutionPlan.Core;
using ExecutionPlan.Core.Diagram;

namespace ExecutionPlan.Tests
{
    // DiagramLayout and the texts and figures it is built from
    [TestClass]
    public class LayoutTests
    {
        #region Snapshot

        // Set to 1, rewrites the snapshots from the current layout instead of comparing with them
        private const string UpdateVariable = "EXECUTIONPLAN_UPDATE_LAYOUT";

        // Layout of every statement of a sample, whole and folded to its skeleton, against Layout\<sample>.txt: every
        // node's cell, box, texts and figures, every arrow's width, route and labels, the canvas. FixedMeasurer keeps
        // the figures independent of the machine's fonts. A missing snapshot is written (the test is then inconclusive).
        // After an intended change run once with EXECUTIONPLAN_UPDATE_LAYOUT=1 and look at the diff before committing
        [DataTestMethod]
        [DataRow(Samples.Actual)]
        [DataRow(Samples.Estimated)]
        [DataRow(Samples.Example01)]
        [DataRow(Samples.Example02)]
        [DataRow(Samples.Example05)]
        public void Layout_IsTheSnapshot(string sample)
        {
            var actual = Snapshot(Samples.Plan(sample));
            var path = Path.Combine(Path.GetDirectoryName(Samples.Dir), "ExecutionPlan.AutoTests", "ExecutionPlan.AutoTests.Core", "Layout", Path.GetFileNameWithoutExtension(sample) + ".txt");
            if (Environment.GetEnvironmentVariable(UpdateVariable) == "1" || !File.Exists(path))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, actual, new UTF8Encoding(false));
                Assert.Inconclusive(sample + ": the snapshot was written: " + path);
            }
            var expected = File.ReadAllText(path).Replace("\r\n", "\n");
            if (expected == actual) return;

            // First lines that differ, and the whole layout in a file to compare with the snapshot
            var copy = Path.Combine(Path.GetTempPath(), "ExecutionPlan.AutoTests.Core", "Layout", Path.GetFileName(path));
            Directory.CreateDirectory(Path.GetDirectoryName(copy));
            File.WriteAllText(copy, actual, new UTF8Encoding(false));
            string[] e = expected.Split('\n'), a = actual.Split('\n');
            var differences = Enumerable.Range(0, Math.Max(e.Length, a.Length))
                .Where(i => i >= e.Length || i >= a.Length || e[i] != a[i]).Take(6)
                .Select(i => "line " + (i + 1) + ":\n  snapshot: " + (i < e.Length ? e[i] : "(none)") + "\n  now:      " + (i < a.Length ? a[i] : "(none)"));
            Assert.Fail(sample + ": the layout differs from its snapshot (" + path + "); the layout now: " + copy + "\n" + string.Join("\n", differences)
                + "\nA change that is meant: set " + UpdateVariable + "=1, run the test once, look at the diff of the snapshot.");
        }

        // Every statement laid out whole, then folded to its skeleton: a line per node and per arrow
        private static string Snapshot(PlanDocument plan)
        {
            var sb = new StringBuilder();
            var measurer = new FixedMeasurer();
            foreach (var st in plan.Statements.Where(s => s.Root != null))
            {
                Write(sb, "statement " + st.Index, DiagramLayout.Layout(st, measurer));
                Write(sb, "statement " + st.Index + " skeleton", DiagramLayout.Layout(st, measurer, DiagramLayout.JoinSkeleton(st)));
            }
            return sb.ToString();
        }

        private static void Write(StringBuilder sb, string title, StatementLayout layout)
        {
            sb.Append(title).Append(": canvas ").Append(layout.Width).Append('x').Append(layout.Height).Append(", rows ").Append(string.Join(" ", layout.RowHeights.Select(F))).Append('\n');
            foreach (var n in layout.Nodes)
            {
                sb.Append("  node ").Append(n.Id ?? "statement").Append(" @").Append(n.Column).Append('/').Append(n.Row)
                    .Append(" box ").Append(F(n.Left)).Append(',').Append(F(n.Top)).Append(' ').Append(F(n.Width)).Append('x').Append(F(n.Height))
                    .Append(" wide ").Append(F(n.Wide)).Append(" lines ").Append(n.StatLines)
                    .Append(" | ").Append(n.IconKey).Append(" | ").Append(n.Label).Append(" | ").Append(n.Label2).Append(" | ").Append(n.Alias)
                    .Append(" | ").Append(n.DurationText).Append(" | ").Append(n.CpuText).Append(" | ").Append(n.ReadsText).Append(n.ReadsBeside ? " beside" : "")
                    .Append(" | cost ").Append(F(n.CostPct)).Append(" io ").Append(F(n.IoPct)).Append(" dur ").Append(F(n.DurationPct)).Append(" cpu ").Append(F(n.CpuPct))
                    .Append(Flags(("stub " + n.FoldedCount, n.IsStub), ("toggle", n.HasToggle), ("parallel", n.Parallel), ("batch", n.Batch), ("notrun", n.NotRun),
                        ("warnings " + (n.Warnings?.Count ?? 0), (n.Warnings?.Count ?? 0) > 0)))
                    .Append('\n');
            }
            foreach (var a in layout.Arrows)
            {
                sb.Append("  arrow ").Append(a.Child.Id).Append(" width ").Append(a.StrokeWidth).Append(" rows ").Append(F(a.Weight))
                    .Append(" [").Append(a.RowsText).Append("] [").Append(a.DataSizeText).Append("]").Append(a.ReadText != null ? " [" + a.ReadText + "]" : "").Append(" div ").Append(a.Divergence)
                    .Append(" tip ").Append(F(a.TipX)).Append(',').Append(F(a.TipY)).Append(" shaft ").Append(F(a.ShaftStart))
                    .Append(" end ").Append(F(a.EndX)).Append(',').Append(F(a.EndY)).Append(" bend ").Append(F(a.BendStart)).Append("..").Append(F(a.BendEnd))
                    .Append(" route ").Append(string.Join(" ", a.Points.Select(p => F(p.X) + "," + F(p.Y))))
                    .Append(Flags(("skew", a.Skew), ("notrun", a.NotRun), ("covered", a.HeadCovered)))
                    .Append(a.Toggle != null ? " toggle " + F(a.Toggle.Value.X) + "," + F(a.Toggle.Value.Y) : "")
                    .Append('\n');
            }
        }

        #endregion

        #region Rows, arrows and hotspots

        // A row is as high as its own nodes need: a folded subtree's line of reads (Compact plan) makes only its own
        // row higher; rows follow each other without a gap and no node reaches into the next one
        [TestMethod]
        public void Rows_AreAsHighAsTheirOwnNodes()
        {
            var measurer = new FixedMeasurer();
            var mixed = 0;
            foreach (var plan in Samples.PlanFiles.Select(Samples.Plan))
            {
                var parts = DiagramLayout.HeatWeights(plan.Statements);
                foreach (var st in plan.Statements.Where(s => s.Root != null))
                    foreach (var collapsed in new[] { new HashSet<int>(), DiagramLayout.JoinSkeleton(st), DiagramLayout.CriticalSkeleton(st, parts[st]) })
                    {
                        var layout = DiagramLayout.Layout(st, measurer, collapsed);
                        double top = 0;
                        for (var row = 0; row < layout.RowHeights.Count; row++)
                        {
                            var at = "statement " + st.Index + " (" + collapsed.Count + " folded), row " + row;
                            var nodes = layout.Nodes.Where(n => n.Row == row).ToList();
                            var needed = nodes.Select(n => DiagramLayout.TopPad + n.Height + DiagramLayout.StatLineHeight * n.StatLines + DiagramLayout.RowGap).DefaultIfEmpty(0).Max();
                            Assert.AreEqual(Math.Max(DiagramLayout.MinRowHeight, needed), layout.RowHeights[row], at);
                            Assert.IsTrue(nodes.All(n => n.Top == top + DiagramLayout.TopPad && n.BoxBottom <= top + layout.RowHeights[row]), at + ": in its row");
                            top += layout.RowHeights[row];
                        }
                        Assert.AreEqual(top, layout.Height, "statement " + st.Index + ": the canvas");
                        if (layout.Nodes.Any(n => n.IsStub && n.StatLines == 3) && layout.RowHeights.Distinct().Count() > 1) mixed++;
                    }
            }
            Assert.IsTrue(mixed > 0, "folded subtrees with reads beside lower rows");
        }

        // Collapse glyph repeated beside the arrow of a child on a lower row: by the descent, clear of every node, the
        // other copies and the other parents' arrows; nearly every such child has one
        [TestMethod]
        public void ArrowToggles_StayClearOfNodesAndEachOther()
        {
            var measurer = new FixedMeasurer();
            int seen = 0, missing = 0;
            foreach (var sample in new[] { Samples.Example01, Samples.Example02, Samples.Actual, Samples.Estimated, Samples.Example04 })
                foreach (var st in Samples.Plan(sample).Statements.Where(s => s.Root != null))
                    foreach (var layout in new[] { DiagramLayout.Layout(st, measurer), DiagramLayout.Layout(st, measurer, DiagramLayout.JoinSkeleton(st)) })
                    {
                        var copies = layout.Arrows.Where(a => a.Toggle != null).ToList();
                        seen += copies.Count;
                        foreach (var a in copies)
                        {
                            var where = sample + " #" + st.StatementId + " " + a;
                            double l = a.Toggle.Value.X, t = a.Toggle.Value.Y, s = DiagramLayout.ToggleSize;
                            Assert.IsTrue(a.Lower && a.Child.HasToggle, where);
                            Assert.IsTrue(t > a.TipY && t + s < a.EndY, where + ": on the descent, between the parent's row and the child's");
                            // Line's edge (its border included) at the copy's top and bottom: the air kept on the side it stands
                            double LineX(double y) => a.BendStart + (a.BendEnd - a.BendStart) * (y - a.TipY) / (a.EndY - a.TipY);
                            var air = DiagramLayout.LineAir - 0.01;
                            Assert.IsTrue(l + s <= LineX(t) - a.Half - 1 - air || l >= LineX(t + s) + a.Half + 1 + air, where + ": beside its descent, " + DiagramLayout.LineAir + " px off its edge");
                            var over = layout.Nodes.FirstOrDefault(n => n.Covers(l, t, l + s, t + s));
                            Assert.IsNull(over, where + ": over " + over);
                            var other = copies.FirstOrDefault(o => !ReferenceEquals(o, a) && Math.Abs(o.Toggle.Value.X - l) < s && Math.Abs(o.Toggle.Value.Y - t) < s);
                            Assert.IsNull(other, where + ": over the copy of " + other);
                            // Other parents' lines, sampled along each segment: no point inside the glyph
                            bool Crosses(DiagramArrow o)
                            {
                                for (var i = 0; i < o.Points.Count; i++)
                                {
                                    var p1 = i + 1 < o.Points.Count ? o.Points[i + 1] : new DiagramPoint(o.TipX, o.TipY);
                                    for (var k = 0; k <= 50; k++)
                                    {
                                        double x = o.Points[i].X + (p1.X - o.Points[i].X) * k / 50, y = o.Points[i].Y + (p1.Y - o.Points[i].Y) * k / 50;
                                        if (x > l && x < l + s && y > t && y < t + s) return true;
                                    }
                                }
                                return false;
                            }
                            var crossed = layout.Arrows.FirstOrDefault(o => !ReferenceEquals(o.Parent, a.Parent) && Crosses(o));
                            Assert.IsNull(crossed, where + ": on the line of " + crossed);
                        }
                        missing += layout.Arrows.Count(a => a.Lower && a.Child.HasToggle && a.Toggle == null);
                    }
            Assert.IsTrue(seen > 0, "the samples have children on lower rows with inputs of their own");
            Assert.IsTrue(missing * 10 <= seen, "nearly every child on a lower row has the copy: " + seen + " with, " + missing + " without");
        }

        // Navigator's hotspots are each on an operator's icon, never between the nodes of their piece (on an arrow):
        // every statement of the samples and the stress plan, weighed alone and among all (HeatWeights), folded as it
        // starts, unfolded, to the join skeleton and to the critical paths
        [TestMethod]
        public void Hotspots_AreOnAnOperatorsIcon()
        {
            var measurer = new FixedMeasurer();
            var spots = 0;
            foreach (var sample in Samples.PlanFiles.Append(LargeFixture.FileName))
            {
                var plan = Samples.Plan(sample);
                var all = DiagramLayout.HeatWeights(plan.Statements);
                foreach (var st in plan.Statements.Where(s => s.Root != null))
                {
                    var alone = DiagramLayout.HeatWeights(new[] { st })[st];
                    var folds = new[]
                    {
                        st.Operators.Count > DiagramLayout.AutoFoldOperators ? DiagramLayout.JoinSkeleton(st) : new HashSet<int>(),
                        new HashSet<int>(), DiagramLayout.JoinSkeleton(st), DiagramLayout.CriticalSkeleton(st, all[st]),
                    };
                    foreach (var collapsed in folds)
                    {
                        var layout = DiagramLayout.Layout(st, measurer, collapsed);
                        foreach (var part in new[] { alone, all[st] })
                            foreach (var s in DiagramLayout.Hotspots(layout, part))
                            {
                                spots++;
                                Assert.IsTrue(layout.Nodes.Any(n => n.Operator != null && s.X >= n.IconLeft && s.X <= n.IconRight && s.Y >= n.IconTop && s.Y <= n.IconTop + DiagramLayout.IconSize),
                                    sample + " #" + st.StatementId + " (" + collapsed.Count + " folded): the spot at " + F(s.X) + ", " + F(s.Y) + " is on no operator's icon");
                            }
                    }
                }
            }
            Assert.IsTrue(spots > 100, "the samples have hotspots: " + spots);
        }

        // Folded subtree has a spot on its stub when its operators have 1 % together; what "Compact plan" folds is under that and has none
        [TestMethod]
        public void Hotspots_ShowWhatTheFoldedSubtreesHaveTogether()
        {
            int seen = 0, small = 0;
            foreach (var plan in Samples.PlanFiles.Select(Samples.Plan))
            {
                var parts = DiagramLayout.HeatWeights(plan.Statements);
                foreach (var st in plan.Statements.Where(s => s.Root != null))
                {
                    var part = parts[st];
                    var shares = DiagramLayout.HeatShares(st);
                    var measured = plan.IsActual && (st.OperatorElapsedTotal ?? st.OperatorCpuTotal ?? (double?)st.OperatorReadsTotal) != null;
                    var compact = DiagramLayout.Layout(st, new FixedMeasurer(), DiagramLayout.CriticalSkeleton(st, part));
                    var ofCompact = DiagramLayout.Hotspots(compact, part);
                    Assert.IsFalse(compact.Nodes.Any(n => n.IsStub && ofCompact.Any(s => s.X == n.CenterX && s.Y == n.IconCenterY)), "statement " + st.Index + ": Compact plan's folds");
                    var layout = DiagramLayout.Layout(st, new FixedMeasurer(), DiagramLayout.JoinSkeleton(st));
                    var spots = DiagramLayout.Hotspots(layout, part);
                    foreach (var n in layout.Nodes.Where(n => n.IsStub))
                    {
                        var together = Enumerable.Range(0, 4).Where(k => measured == k < 3)
                            .Max(k => n.Inside.Where(o => o.ActualExecutions != 0).Sum(o => shares[o.NodeId][k] * part[k]));
                        if (Math.Abs(together - 1) < 1e-9) continue;
                        Assert.AreEqual(together > 1, spots.Any(s => s.X == n.CenterX && s.Y == n.IconCenterY), "statement " + st.Index + ", folded " + n.Operator.NodeId + ": " + F(together) + " %");
                        if (together <= 1) continue;
                        seen++;
                        if (n.Inside.All(o => shares[o.NodeId].Select((v, k) => v * part[k]).Max() < 1)) small++;
                    }
                }
            }
            Assert.IsTrue(small > 0 && seen > small, "folded subtrees with a spot: " + seen + ", none of their operators with 1 % alone: " + small);
        }

        #endregion

        #region Formatted figures

        private static string F(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
        private static string F(double? v) => v.HasValue ? F(v.Value) : "-";

        private static string Flags(params (string Name, bool On)[] flags) =>
            string.Concat(flags.Where(f => f.On).Select(f => " " + f.Name));

        // Times everywhere but the diagram's lines: milliseconds alone below a second, then seconds with milliseconds,
        // then minutes, hours (two digits) and days once the time reaches them
        [TestMethod]
        public void Duration_SecondsThenMinutesHoursDays()
        {
            Assert.AreEqual("0", Figures.Duration(0));
            Assert.AreEqual("12", Figures.Duration(12));
            Assert.AreEqual("13", Figures.Duration(12.5), "halves go up");
            Assert.AreEqual("999", Figures.Duration(999));
            Assert.AreEqual("1.000", Figures.Duration(1000));
            Assert.AreEqual("-12", Figures.Duration(-12));
            Assert.AreEqual("15.621", Figures.Duration(15621));
            Assert.AreEqual("59.999", Figures.Duration(59999));
            Assert.AreEqual("01:00.000", Figures.Duration(60000));
            Assert.AreEqual("17:17.630", Figures.Duration(1037630));
            Assert.AreEqual("01:17:17.630", Figures.Duration(4637630));
            Assert.AreEqual("23:59:59.999", Figures.Duration(86399999));
            Assert.AreEqual("1 01:00:00.000", Figures.Duration(90000000));
            Assert.AreEqual("12 00:00:00.000", Figures.Duration(12 * 86400000.0));
            Assert.IsNull(Figures.Duration(null));
        }

        // Halves up everywhere: the grids' percent cells hold the figure the diagram and the tooltips write
        [TestMethod]
        public void Percent_HalvesUp_InTheGridsToo()
        {
            Assert.AreEqual("12.3%", Figures.Percent(12.25));
            Assert.AreEqual(12.3, Figures.RoundPercent(12.25), "Math.Round would give 12.2");
            Assert.AreEqual(0.1, Figures.RoundPercent(0.05));
            Assert.AreEqual(" (4.9%)", Figures.Share(4.94));
            Assert.AreEqual("", Figures.Share(null));
        }

        // Costs everywhere: thousands separators, four decimals for a fraction, none for a whole value
        [TestMethod]
        public void Cost_FourDecimalsAndThousands()
        {
            Assert.AreEqual("4.6251", Figures.Cost(4.62511));
            Assert.AreEqual("0.0019", Figures.Cost(0.0018802), "rounded");
            Assert.AreEqual("0.0001", Figures.Cost(0.00005), "halves up");
            Assert.AreEqual("0.5000", Figures.Cost(0.5), "four decimals");
            Assert.AreEqual("550,511", Figures.Cost(550511));
            Assert.AreEqual("550,511", Figures.Cost(550511.00002), "a fraction rounded away: whole");
            Assert.AreEqual("13,552.8400", Figures.Cost(13552.84));
            Assert.AreEqual("0", Figures.Cost(0.00001));
        }

        // On the diagram's node and in a grid's cell alike, by the worst: critical for a spill or a join without a
        // predicate, an info when only not critical ones are there, else a warning
        [TestMethod]
        public void WarningBadge_IsOfTheWorstWarning()
        {
            DiagramIcons.Overlay? Badge(params string[] types) => DiagramIcons.WarningBadge(types.Select(t => new PlanWarning { Type = t }));
            Assert.IsNull(Badge());
            Assert.AreEqual(DiagramIcons.Overlay.Info, Badge("CardinalityEstimate"));
            Assert.AreEqual(DiagramIcons.Overlay.Info, Badge("ColumnsWithNoStatistics", "CardinalityEstimate"));
            Assert.AreEqual(DiagramIcons.Overlay.Warning, Badge("PlanAffectingConvert"));
            Assert.AreEqual(DiagramIcons.Overlay.Warning, Badge("CardinalityEstimate", "ResidualIO", "ColumnsWithNoStatistics"));
            foreach (var critical in new[] { "SpillToTempDb", "SortSpillDetails", "HashSpillDetails", "ExchangeSpillDetails", "SpillOccurred", "NoJoinPredicate" })
                Assert.AreEqual(DiagramIcons.Overlay.CriticalWarning, Badge("CardinalityEstimate", "PlanAffectingConvert", critical), critical);

            // A node wears it, a stub that of everything folded in it
            foreach (var st in Samples.Plan(Samples.Example01).Statements.Where(s => s.Root != null))
                foreach (var n in DiagramLayout.Layout(st, new FixedMeasurer()).Nodes)
                    Assert.AreEqual(DiagramIcons.WarningBadge(n.IsStatement ? st.Warnings : n.Operator.Warnings), n.Badge, n.Id);
        }

        // True / false in any case the plan or the panels write is a check box; anything else stays text
        [TestMethod]
        public void Flag_TrueFalseInAnyCase()
        {
            Assert.AreEqual(true, Figures.Flag("true"));
            Assert.AreEqual(true, Figures.Flag("True"));
            Assert.AreEqual(false, Figures.Flag("FALSE"));
            Assert.IsNull(Figures.Flag("1"), "a number stays a number");
            Assert.IsNull(Figures.Flag("No: First Execution"));
            Assert.IsNull(Figures.Flag(null));
        }

        // Time lines, row counts and arrow widths of the diagram
        [TestMethod]
        public void Texts_AndArrowWidths()
        {
            Assert.AreEqual("0 ms", DiagramText.Ms(0));
            Assert.AreEqual("1 ms", DiagramText.Ms(0.5), "halves go up");
            Assert.AreEqual("999 ms", DiagramText.Ms(999));
            Assert.AreEqual("1 s", DiagramText.Ms(1000));
            Assert.AreEqual("14.2 s", DiagramText.Ms(14249));
            Assert.AreEqual("14.3 s", DiagramText.Ms(14250));
            Assert.AreEqual("2 min 0 s", DiagramText.Ms(119600), "rounded to the second first");
            Assert.AreEqual("", DiagramText.Ms(null));
            Assert.AreEqual("+4 ms = 14 ms", DiagramText.Cumulative(14, 4, true));
            Assert.AreEqual("14 ms", DiagramText.Cumulative(14, 4, false), "a leaf shows its total only");
            Assert.AreEqual("14 ms", DiagramText.Cumulative(14, 0, true));
            Assert.AreEqual("1,234,568", DiagramText.Rows(1234567.5));
            Assert.AreEqual("", DiagramText.Rows(double.NaN));
            Assert.AreEqual(1, DiagramLayout.StrokeWidth(1, 1000000), "one row is drawn like none");
            Assert.AreEqual(7, DiagramLayout.StrokeWidth(1000000, 1000000));
        }

        #endregion
    }
}
