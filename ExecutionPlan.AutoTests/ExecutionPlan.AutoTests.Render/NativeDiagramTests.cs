using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ExecutionPlan.Core;
using ExecutionPlan.Core.Diagram;
using ExecutionPlan.Render;

namespace ExecutionPlan.Tests
{
    // Native diagram (DiagramView) with DirectWrite text widths, drawn without a window. Each picture goes to
    // TestResults\native\ for a look; the checks are what a picture must have: ink, the selection frame
    [TestClass]
    public class NativeDiagramTests
    {
        #region Drawing and zoom

        private static string OutDir
        {
            get
            {
                var dir = Path.Combine(Path.GetDirectoryName(Samples.Dir), "TestResults", "native");
                Directory.CreateDirectory(dir);
                return dir;
            }
        }

        [DataTestMethod]
        [DataRow(Samples.Actual)]
        [DataRow(Samples.Estimated)]
        [DataRow(Samples.Example01)]
        [DataRow(Samples.Example02)]
        public void EverySample_IsDrawn(string sample)
        {
            var plan = PlanParser.Parse(Samples.Text(sample));
            Samples.OnStaThread(() =>
            {
                DiagramContent content;
                using (var m = new DiagramTextMeasurer()) content = DiagramContent.Build(plan.Statements, m);
                Assert.AreEqual(plan.Statements.Count, content.Blocks.Count, "one block per statement");
                Assert.IsTrue(content.Blocks.Zip(content.Blocks.Skip(1), (a, b) => a.Bottom < b.Top).All(x => x), "the blocks are stacked without overlapping");

                using (var view = new DiagramView())
                {
                    var w = (int)Math.Min(4000, Math.Ceiling(content.Width)) + 20;
                    var h = (int)Math.Min(6000, Math.Ceiling(content.Height)) + 20;
                    view.Size = new Size(w, h);
                    view.Content = content;
                    var first = content.Blocks[0].Layout.Nodes.FirstOrDefault(n => !n.IsStatement);
                    if (first != null) view.Highlight(content.Blocks[0].Statement.Index, first.Operator.NodeId, scroll: false);
                    using (var bmp = new Bitmap(w, h))
                    {
                        view.DrawToBitmap(bmp, new Rectangle(0, 0, w, h));
                        bmp.Save(Path.Combine(OutDir, Path.GetFileNameWithoutExtension(sample) + ".png"), ImageFormat.Png);

                        // Ink: something dark on the canvas of the first statement
                        var b0 = content.Blocks[0];
                        var dark = 0;
                        for (var y = (int)b0.CanvasTop; y < Math.Min(h, b0.Bottom); y += 2)
                            for (var x = 0; x < Math.Min(w, b0.Layout.Width); x += 2)
                                if (bmp.GetPixel(x, y).GetBrightness() < 0.5f) dark++;
                        Assert.IsTrue(dark > 50, sample + ": the diagram has ink (" + dark + " dark samples)");

                        // Selection frame (blue) around the selected node's icon: its top edge, 3 px above the icon
                        if (first != null)
                        {
                            var frameY = (int)(b0.CanvasTop + first.IconTop - 3);
                            var blue = Enumerable.Range((int)(DiagramContent.Padding + first.IconLeft), (int)DiagramLayout.IconSize)
                                .Count(x => { var c = bmp.GetPixel(x, frameY); return c.B > c.R + 40 && c.B > c.G + 20; });
                            Assert.IsTrue(blue > DiagramLayout.IconSize / 3, sample + ": the selection frame is drawn above the icon of node " + first.Operator.NodeId + " (" + blue + " blue pixels)");
                        }
                    }
                }
            });
        }

        // Library's own pictures (SvgIcon): every icon it has, the header figures' and the menus' among them, leaves ink at
        // the sizes of 100 % and of a zoomed or high-DPI diagram (an SVG that needs more than SvgIcon draws fails here)
        [TestMethod]
        public void LibraryIcons_AreDrawn()
        {
            const string prefix = "ExecutionPlan.Render.Icons.";
            var names = typeof(SvgIcon).Assembly.GetManifestResourceNames().Where(n => n.StartsWith(prefix)).Select(n => n.Substring(prefix.Length).Replace(".svg", "")).ToList();
            CollectionAssert.IsSubsetOf(Enum.GetNames(typeof(StatementFigureKind)).Concat(WebDiagram.ContextMenu.Select(i => i.Icon)).Distinct().ToList(), names);
            foreach (var name in names)
                foreach (var px in new[] { 16, 24, 40 })
                {
                    var picture = (Bitmap)SvgIcon.Picture(name, px);
                    Assert.AreEqual(px, picture.Width, name);
                    var ink = 0;
                    for (var y = 0; y < px; y++)
                        for (var x = 0; x < px; x++)
                            if (picture.GetPixel(x, y).A > 128) ink++;
                    Assert.IsTrue(ink > px * px / 20, name + " at " + px + " px: " + ink + " pixels drawn");
                }
        }

        // Ctrl + wheel zooms in steps of 10 %, as the slider does; between two steps it goes to the next one
        [TestMethod]
        public void CtrlWheel_ZoomsInStepsOfTenPercent()
        {
            Assert.AreEqual(1.1, DiagramView.ZoomStep(1.0, true), 1e-9);
            Assert.AreEqual(0.9, DiagramView.ZoomStep(1.0, false), 1e-9);
            Assert.AreEqual(1.6, DiagramView.ZoomStep(1.5, true), 1e-9);
            Assert.AreEqual(0.8, DiagramView.ZoomStep(0.73, true), 1e-9, "from between two steps up to the next");
            Assert.AreEqual(0.7, DiagramView.ZoomStep(0.73, false), 1e-9, "and down to the one below");
            Assert.AreEqual(0.4, DiagramView.ZoomStep(0.1 * 3, true), 1e-9, "a float a hair off a step (0.30000000000000004) counts as on it");
            using (var view = new DiagramView())
            {
                view.ZoomFactor = 0.1;
                view.ZoomFactor = DiagramView.ZoomStep(view.ZoomFactor, false);
                Assert.AreEqual(0.1, view.ZoomFactor, 1e-9, "not below 10 %");
                view.ZoomFactor = 5.0;
                view.ZoomFactor = DiagramView.ZoomStep(view.ZoomFactor, true);
                Assert.AreEqual(5.0, view.ZoomFactor, 1e-9, "not above 500 %");
            }
        }

        #endregion

        #region Folding and compact plan

        // Click on an operator's glyph folds it into a stub, a click on the stub's glyph unfolds it; Collapse all /
        // Expand all; selecting an operator that is folded away unfolds the path to it
        [TestMethod]
        public void Glyphs_FoldAndUnfold_AndTheSelectionUnfoldsThePath()
        {
            var plan = PlanParser.Parse(Samples.Text(Samples.Actual));
            Samples.OnStaThread(() =>
            {
                DiagramContent content;
                using (var m = new DiagramTextMeasurer()) content = DiagramContent.Build(plan.Statements, m);
                using (var view = new DiagramView { Size = new Size(1600, 900) })
                {
                    view.Content = content;
                    var b = content.Blocks[0];
                    var all = b.Layout.Nodes.Count;
                    var join = b.Layout.Nodes.First(n => n.HasToggle && !n.IsStub && n.Operator.Children.Count >= 2);
                    var joinId = join.Operator.NodeId;
                    var hidden = join.Operator.Children[0];
                    while (hidden.Children.Count > 0) hidden = hidden.Children[0];

                    // Click on the glyph's middle: 17 px right of the icon, 14 px above it
                    Click(view, b, join.IconRight + 10 + 7, join.IconTop - 21 + 7);
                    var stub = b.Layout.StubOf(joinId);
                    Assert.IsNotNull(stub, "the glyph folded node " + joinId);
                    Assert.IsTrue(b.Layout.Nodes.Count < all && b.Layout.NodeOf(joinId) == null, "its subtree is off the diagram");
                    Assert.AreEqual(1 + Descendants(join.Operator), stub.FoldedCount, "the stub counts the operator and its whole subtree");
                    Assert.IsTrue(stub.Label.EndsWith(" operators") && stub.Tooltip.Header.EndsWith(" operators collapsed"), stub.Label);
                    var reads = stub.Tooltip.Props.Where(p => p.Key == "Logical reads up to here").Select(p => p.Value).SingleOrDefault();
                    Assert.AreEqual(Figures.Count(join.Operator.ActualReadsCumulative), reads, "the branch's reads with its duration and CPU");
                    Assert.AreEqual(stub, b.Layout.Arrows.Single(a => ReferenceEquals(a.Child, stub)).Child, "the stub has the operator's arrow");
                    Save(view, content, "folded");

                    // Selecting an operator inside the stub unfolds the path to it
                    view.Highlight(b.Statement.Index, hidden.NodeId, scroll: true);
                    Assert.IsNotNull(b.Layout.NodeOf(hidden.NodeId), "the selected operator is on screen again");
                    Assert.AreEqual(all, b.Layout.Nodes.Count, "unfolded completely");

                    // Skeleton and back
                    view.CollapseAllJoins();
                    Assert.IsTrue(b.Layout.Nodes.Any(n => n.IsStub), "Collapse all leaves stubs");
                    Assert.AreEqual(DiagramLayout.JoinSkeleton(b.Statement).Count, b.Collapsed.Count);
                    var stubbed = b.Layout.Nodes.First(n => n.IsStub);
                    Click(view, b, stubbed.IconRight + 10 + 7, stubbed.IconTop - 21 + 7);
                    Assert.IsNull(b.Layout.StubOf(stubbed.Operator.NodeId), "the stub's glyph unfolds it");
                    view.ExpandAll();
                    Assert.AreEqual(all, b.Layout.Nodes.Count, "Expand all unfolds everything");
                    Assert.IsTrue(content.Height >= b.Bottom, "the content grew back with the block");
                }
            });
        }

        // Compact plan: operators of DiagramLayout.CompactHidden left on the critical paths are off the diagram, a "+" for
        // each on the arrow past it; a click on one or selecting it (the grid) shows that operator, Expand all shows them all
        [TestMethod]
        public void CompactPlan_HidesOperators_AndTheSelectionShowsThem() => Compacted(b => b.Hidden.Count >= 2, (view, b) =>
        {
            var parts = DiagramLayout.HeatWeights(view.Content.Blocks.Select(x => x.Statement).ToList());
            var folds = DiagramLayout.CriticalSkeleton(b.Statement, parts[b.Statement]);
            Assert.IsTrue(folds.All(id => b.Layout.NodeOf(id) == null), "the subtrees under 1 % folded");
            Assert.IsTrue(DiagramLayout.CompactHidden(b.Statement).All(id => b.Layout.NodeOf(id) == null), "hidden");
            var hidden = b.Hidden.Count;

            // Click on a "+" shows its operator alone
            var arrow = b.Layout.Arrows.First(a => a.Hidden != null);
            var first = arrow.Hidden[0].Operator.NodeId;
            var at = arrow.HiddenGlyph(0);
            Click(view, b, at.X + DiagramLayout.ToggleSize / 2, at.Y + DiagramLayout.ToggleSize / 2);
            Assert.IsNotNull(b.Layout.NodeOf(first), "the + shows its operator");
            Assert.AreEqual(hidden - 1, b.Hidden.Count, "the others stay hidden");

            // Selecting a hidden one (the grid) brings it back in place of its "+"
            var other = b.Hidden.First();
            view.Highlight(b.Statement.Index, other, scroll: true);
            Assert.IsNotNull(b.Layout.NodeOf(other), "the selected operator is on screen again");
            Assert.IsFalse(b.Hidden.Contains(other));

            // Operator folded by its glyph hides none under it any more: unfolded, it shows them all
            view.CompactPlan();
            Assert.AreEqual(hidden, b.Hidden.Count, "compact again");
            var top = b.Layout.Nodes.First(n => n.HasToggle && !n.IsStub && Under(n.Operator).Any(o => b.Hidden.Contains(o.NodeId)));
            var folding = (b.Layout.Arrows.First(a => a.Child == top).Hidden?[0] ?? top).Operator;
            Click(view, b, top.IconRight + 10 + 7, top.IconTop - 21 + 7);
            var stub = b.Layout.StubOf(folding.NodeId);
            Assert.IsNotNull(stub, "folded");
            Assert.IsFalse(Under(folding).Any(o => b.Hidden.Contains(o.NodeId)), "none under it hidden any more");
            Click(view, b, stub.IconRight + 10 + 7, stub.IconTop - 21 + 7);
            Assert.IsNull(b.Layout.StubOf(folding.NodeId), "unfolded");

            view.ExpandAll();
            Assert.AreEqual(1 + b.Statement.Operators.Count, b.Layout.Nodes.Count, "Expand all shows them all");
        });

        // Operator folds and unfolds with the hidden ones on its arrow (no "+" before a stub)
        [TestMethod]
        public void CompactPlan_AnOperatorFoldsWithTheHiddenOnItsArrow() => Compacted(x => x.Layout.Arrows.Any(a => a.Hidden != null && a.Child.HasToggle), (view, b) =>
        {
            Assert.IsTrue(b.Layout.Arrows.All(a => a.Hidden == null || !a.Child.IsStub), "no + before a stub");
            var past = b.Layout.Arrows.First(a => a.Hidden != null && a.Child.HasToggle);
            int above = past.Hidden[0].Operator.NodeId, folding = past.Child.Operator.NodeId;
            Click(view, b, past.Child.IconRight + 10 + 7, past.Child.IconTop - 21 + 7);
            var stub = b.Layout.StubOf(above);
            Assert.IsNotNull(stub, "folded from the top hidden one");
            Assert.IsTrue(b.Layout.Arrows.All(a => a.Hidden == null || !a.Child.IsStub), "no + before a stub");
            Click(view, b, stub.IconRight + 10 + 7, stub.IconTop - 21 + 7);
            Assert.IsTrue(b.Layout.NodeOf(above) != null && b.Layout.NodeOf(folding) != null && b.Layout.StubOf(folding) == null, "both shown");
        });

        // Runs work on the first statement of the samples that is as wanted after Compact plan
        private static void Compacted(Func<DiagramContent.Block, bool> wanted, Action<DiagramView, DiagramContent.Block> work) => Samples.OnStaThread(() =>
        {
            foreach (var plan in Samples.PlanFiles.Select(Samples.Plan))
                using (var view = new DiagramView { Size = new Size(1600, 900) })
                {
                    using (var m = new DiagramTextMeasurer()) view.Content = DiagramContent.Build(plan.Statements, m);
                    view.CompactPlan();
                    var b = view.Content.Blocks.FirstOrDefault(wanted);
                    if (b == null) continue;
                    work(view, b);
                    return;
                }
            Assert.Fail("no such statement in the samples");
        });

        private static IEnumerable<PlanOperator> Under(PlanOperator op) => op.Children.SelectMany(c => new[] { c }.Concat(Under(c)));

        // Glyph's copy beside the arrow of a child on a lower row is the same switch: a click folds the child (its stub
        // keeps the copy), a click on that unfolds it
        [TestMethod]
        public void ArrowGlyph_FoldsAndUnfoldsTheChild()
        {
            var plan = PlanParser.Parse(Samples.Text(Samples.Example02));
            Samples.OnStaThread(() =>
            {
                DiagramContent content;
                using (var m = new DiagramTextMeasurer()) content = DiagramContent.Build(plan.Statements, m);
                using (var view = new DiagramView { Size = new Size(1600, 900) })
                {
                    view.Content = content;
                    var b = content.Blocks.First(x => x.Layout.Arrows.Any(a => a.Toggle != null && !a.Child.IsStub));
                    var arrow = b.Layout.Arrows.First(a => a.Toggle != null && !a.Child.IsStub);
                    var id = arrow.Child.Operator.NodeId;
                    Click(view, b, arrow.Toggle.Value.X + 7, arrow.Toggle.Value.Y + 7);
                    var stub = b.Layout.StubOf(id);
                    Assert.IsNotNull(stub, "the copy folded node " + id);
                    var copy = b.Layout.Arrows.Single(a => ReferenceEquals(a.Child, stub));
                    Assert.IsNotNull(copy.Toggle, "the stub's arrow has the copy too");
                    Save(view, content, "arrow-glyph");
                    Click(view, b, copy.Toggle.Value.X + 7, copy.Toggle.Value.Y + 7);
                    Assert.IsNull(b.Layout.StubOf(id), "a click on it unfolds the stub");
                }
            });
        }

        #endregion

        #region Tooltips

        // Tooltip of every node of a statement lays out wide enough, beside the node and on the screen
        [TestMethod]
        public void Tooltips_LayOutBesideTheNode()
        {
            var plan = PlanParser.Parse(Samples.Text(Samples.Example01));
            Samples.OnStaThread(() =>
            {
                DiagramContent content;
                using (var m = new DiagramTextMeasurer()) content = DiagramContent.Build(plan.Statements, m);
                var b = content.Blocks[0];
                using (var owner = new Form { StartPosition = FormStartPosition.Manual, Location = new Point(0, 0), Size = new Size(400, 300), ShowInTaskbar = false })
                using (var tip = new DiagramTooltipWindow())
                {
                    owner.Show();
                    var screen = Screen.PrimaryScreen.WorkingArea;
                    var node = new Rectangle(screen.Left + 40, screen.Top + 40, 120, 90);
                    foreach (var n in b.Layout.Nodes)
                    {
                        tip.ShowFor(n, node, new Point(node.Right - 10, node.Top + 20), owner);
                        Assert.IsTrue(tip.Visible, "shown for " + n);
                        Assert.IsTrue(tip.Width >= 200 && tip.Height > 40, n + ": " + tip.Size);
                        Assert.IsFalse(tip.Bounds.IntersectsWith(node), n + ": the tooltip keeps the node clear (" + tip.Bounds + " vs " + node + ")");
                        Assert.IsTrue(screen.Contains(tip.Bounds), n + ": on the screen (" + tip.Bounds + ")");
                    }
                    // Outside the diagram (Heavy Operators) an operator has the same tooltip: icon, name and warnings too
                    var warned = b.Layout.Nodes.First(n => n.Operator != null && n.Warnings?.Count > 0);
                    byte[] Drawn()
                    {
                        using (var bmp = new Bitmap(tip.Width, tip.Height))
                        using (var stream = new MemoryStream())
                        {
                            tip.DrawToBitmap(bmp, new Rectangle(0, 0, tip.Width, tip.Height));
                            bmp.Save(stream, ImageFormat.Bmp);
                            return stream.ToArray();
                        }
                    }
                    tip.ShowFor(warned, node, new Point(node.Right - 10, node.Top + 20), owner);
                    var ofNode = Drawn();
                    tip.ShowFor(warned.Operator, node, new Point(node.Right - 10, node.Top + 20), owner);
                    CollectionAssert.AreEqual(ofNode, Drawn(), "the operator's tooltip is its node's");
                    // Warnings and the description wrap within the width of the rest
                    Assert.IsTrue(warned.Warnings.Max(w => w.Length) > 100, "a warning longer than the tables are wide");
                    var width = tip.Width;
                    var texts = warned.Warnings;
                    warned.Warnings = null;
                    tip.ShowFor(warned, node, new Point(node.Right - 10, node.Top + 20), owner);
                    Assert.AreEqual(tip.Width, width, "as wide without its warnings");
                    warned.Warnings = texts;
                    var seek = b.Layout.Nodes.First(n => n.Operator != null && n.Operator.SeekPredicateLines.Count > 0);
                    tip.ShowFor(seek, node, new Point(node.Right - 10, node.Top + 20), owner);
                    using (var bmp = new Bitmap(tip.Width, tip.Height))
                    {
                        tip.DrawToBitmap(bmp, new Rectangle(0, 0, tip.Width, tip.Height));
                        bmp.Save(Path.Combine(OutDir, "tooltip-Example_01.png"), ImageFormat.Png);
                    }
                    tip.Hide();
                    owner.Close();
                }
            });
        }

        // A text alone, a statement's or a long value of a grid: no title, a long line within the width, the lines past the 75th cut
        // Its owner is a control outside of a form, as in SSMS
        [TestMethod]
        public void TextTooltip_IsCut()
        {
            Samples.OnStaThread(() =>
            {
                var screen = Screen.PrimaryScreen.WorkingArea;
                using (var owner = new Control())
                using (var tip = new DiagramTooltipWindow())
                {
                    var cell = new Rectangle(screen.Left + 40, screen.Top + 40, 120, 20);
                    Size Show(string text, bool sql)
                    {
                        tip.ShowText(text, sql, cell, new Point(cell.Right - 10, cell.Top + 5), owner);
                        Assert.IsTrue(tip.Visible && screen.Contains(tip.Bounds) && !tip.Bounds.IntersectsWith(cell), "beside the cell, on the screen: " + tip.Bounds);
                        return tip.Size;
                    }
                    string Lines(int count) => string.Join("\r\n", Enumerable.Repeat("SELECT 1", count));

                    var one = Show("SELECT 1", true);
                    var two = Show(Lines(2), true);
                    Assert.IsTrue(two.Height > one.Height && two.Height < one.Height * 2, "a line more and no title: " + one + ", " + two);
                    Assert.AreEqual(Show(Lines(76), true), Show(Lines(500), true), "cut after 75 lines, an ellipsis below");
                    Assert.IsTrue(Show(new string('x', 5000) + "\r\nGO", true).Width < 900 * owner.DeviceDpi / 96, "a long line does not widen it past its limit");
                    Assert.IsTrue(Show(string.Join(" ", Enumerable.Repeat("CXPACKET", 200)), false).Height > one.Height, "a long value wraps");
                    tip.Hide();
                }
            });
        }

        // Tooltip taller than the screen (a statement with a long text) has a scroll bar on its right: a click on the track
        // pages without closing it, the thumb dragged scrolls to the end, the wheel scrolls back. One that fits has no bar
        [TestMethod]
        public void TallTooltip_HasAScrollBar()
        {
            Samples.OnStaThread(() =>
            {
                var screen = Screen.PrimaryScreen.WorkingArea;
                using (var owner = new Form { StartPosition = FormStartPosition.Manual, Location = new Point(0, 0), Size = new Size(400, 300), ShowInTaskbar = false })
                using (var tip = new DiagramTooltipWindow())
                {
                    owner.Show();
                    var node = new Rectangle(screen.Left + 40, screen.Top + 40, 120, 90);
                    var mouse = new Point(node.Right - 10, node.Top + 20);
                    var closed = 0;
                    tip.ClickedInside += () => closed++;
                    var scroll = typeof(DiagramTooltipWindow).GetField("_scroll", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                    var contentHeight = typeof(DiagramTooltipWindow).GetField("_contentHeight", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                    void Mouse(string method, int x, int y, int delta = 0) => typeof(DiagramTooltipWindow)
                        .GetMethod(method, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                        .Invoke(tip, new object[] { new MouseEventArgs(MouseButtons.Left, 1, x, y, delta) });
                    int Pixel(int x, int y)
                    {
                        using (var bmp = new Bitmap(tip.Width, tip.Height))
                        {
                            tip.DrawToBitmap(bmp, new Rectangle(0, 0, tip.Width, tip.Height));
                            return bmp.GetPixel(x, y).ToArgb() & 0xFFFFFF;
                        }
                    }

                    // One nearly as tall that fits (the statement of Example_Deep) needs no bar
                    DiagramNode tall = null, small = null;
                    foreach (var sample in Samples.PlanFiles)
                    {
                        var plan = Samples.Plan(sample);
                        DiagramContent content;
                        using (var m = new DiagramTextMeasurer()) content = DiagramContent.Build(plan.Statements, m);
                        foreach (var n in content.Blocks.SelectMany(b => b.Layout.Nodes))
                        {
                            tip.ShowFor(n, node, mouse, owner);
                            if ((int)contentHeight.GetValue(tip) > tip.ClientSize.Height) tall = tall ?? n;
                            else if (tip.Height < screen.Height - 40) small = small ?? n;
                            if (tall != null && small != null) break;
                        }
                        if (tall != null && small != null) break;
                    }
                    Assert.IsNotNull(small, "a tooltip that fits");
                    tip.ShowFor(small, node, mouse, owner);
                    Assert.AreEqual(0xFFFFFF & DiagramColors.TipBack.ToArgb(), Pixel(tip.Width - 6, tip.Height / 2), "a tooltip that fits has no scroll bar");
                    if (tall == null) Assert.Inconclusive("no sample has a tooltip taller than this screen (" + screen.Height + " px)");

                    tip.ShowFor(tall, node, mouse, owner);
                    Assert.IsTrue(screen.Contains(tip.Bounds), "the tall tooltip stays on the screen: " + tip.Bounds);
                    var barX = tip.Width - 4;
                    Assert.AreNotEqual(0xFFFFFF & DiagramColors.TipBack.ToArgb(), Pixel(barX, tip.Height / 2), "the scroll bar is drawn on the right");

                    // Click on the track below the thumb pages down and does not close the tooltip
                    Mouse("OnMouseDown", barX, tip.Height - 10);
                    Mouse("OnMouseUp", barX, tip.Height - 10);
                    var paged = (int)scroll.GetValue(tip);
                    Assert.IsTrue(paged > 0, "the track click scrolled");
                    Assert.AreEqual(0, closed, "a click on the scroll bar keeps the tooltip");

                    // Thumb dragged to the bottom: the end of the content
                    var thumb = (Rectangle)typeof(DiagramTooltipWindow).GetProperty("Thumb", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(tip);
                    Mouse("OnMouseDown", barX, thumb.Top + thumb.Height / 2);
                    Mouse("OnMouseMove", barX, tip.Height * 3);
                    Mouse("OnMouseUp", barX, tip.Height * 3);
                    var end = (int)scroll.GetValue(tip);
                    Assert.IsTrue(end >= paged, "the drag scrolled further (" + paged + " -> " + end + ")");

                    // Wheel scrolls back up; a click on the content still closes the tooltip
                    Mouse("OnMouseWheel", 40, 40, 120 * (end / 10 + 1)); // A notch scrolls 45 px at 96 dpi
                    Assert.AreEqual(0, (int)scroll.GetValue(tip), "the wheel scrolled back to the top");
                    Mouse("OnMouseDown", 40, 40);
                    Assert.AreEqual(1, closed, "a click on the content closes the tooltip");
                    tip.Hide();
                    owner.Close();
                }
            });
        }

        // Form comes back on top (its right-click menu closed, the user switched back): the tooltip still shows above it, for
        // this node and the next. It used to stay behind from then on, Visible but covered: no node showed a tooltip any more
        [TestMethod]
        public void Tooltip_StaysAboveTheForm_WhenTheFormComesBackOnTop()
        {
            var plan = PlanParser.Parse(Samples.Text(Samples.Example01));
            Samples.OnStaThread(() =>
            {
                DiagramContent content;
                using (var m = new DiagramTextMeasurer()) content = DiagramContent.Build(plan.Statements, m);
                var nodes = content.Blocks[0].Layout.Nodes;
                var screen = Screen.PrimaryScreen.WorkingArea;
                // Form covers the place the tooltip goes to
                using (var owner = new Form { StartPosition = FormStartPosition.Manual, Bounds = screen, ShowInTaskbar = false })
                using (var tip = new DiagramTooltipWindow())
                {
                    owner.Show();
                    var node = new Rectangle(screen.Left + 40, screen.Top + 40, 120, 90);
                    var mouse = new Point(node.Right - 10, node.Top + 20);
                    tip.ShowFor(nodes[0], node, mouse, owner);
                    Assert.IsTrue(Above(tip.Handle, owner.Handle), "the first tooltip is above the form");

                    BringToTop(owner.Handle); // What activating the form does to the z-order
                    Assert.IsTrue(Above(tip.Handle, owner.Handle), "the form on top again: the tooltip that is up stays above it");
                    tip.ShowFor(nodes[1], node, mouse, owner);
                    Assert.IsTrue(tip.Visible && Above(tip.Handle, owner.Handle), "the next node's tooltip shows above the form too");

                    // Owned by a control outside of a form, as in SSMS: nothing keeps it above, the next one is raised
                    using (var control = new Control())
                    using (var free = new DiagramTooltipWindow())
                    {
                        free.ShowFor(nodes[0], node, mouse, control);
                        BringToTop(owner.Handle);
                        free.ShowFor(nodes[1], node, mouse, control);
                        Assert.IsTrue(free.Visible && Above(free.Handle, owner.Handle), "without a form of its own it is raised too");
                    }
                    tip.Hide();
                    owner.Close();
                }
            });
        }

        #endregion

        #region Scrolling and painting

        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        private static extern IntPtr VirtualAlloc(IntPtr address, IntPtr size, int type, int protect);

        // A render target whose every method does nothing and returns 0, EndDraw (slot 49 of its vtable) result
        private static IntPtr TargetThatEndsWith(int result)
        {
            var memory = VirtualAlloc(IntPtr.Zero, (IntPtr)4096, 0x3000 /* MEM_COMMIT | MEM_RESERVE */, 0x40 /* PAGE_EXECUTE_READWRITE */);
            void Method(int at, int value) => System.Runtime.InteropServices.Marshal.Copy(
                new byte[] { 0xB8 }.Concat(BitConverter.GetBytes(value)).Concat(new byte[] { 0xC3 }).ToArray(), 0, memory + at, 6); // mov eax, value; ret
            Method(2048, 0);
            Method(2064, result);
            for (var slot = 0; slot < 64; slot++) System.Runtime.InteropServices.Marshal.WriteIntPtr(memory, 8 + slot * 8, memory + (slot == 49 ? 2064 : 2048));
            System.Runtime.InteropServices.Marshal.WriteIntPtr(memory, 0, memory + 8);
            return memory;
        }

        // Windows asks for a new Direct2D target (a remote desktop session connected): the texts are drawn on it as ever.
        // Any other error is told, and the next frame is drawn on a new target
        [TestMethod]
        public void Texts_AreDrawnAgain_WhenTheTargetIsLost()
        {
            using (var font = new DWriteFont("Segoe UI", 14, 400))
            using (var batch = new DWriteText.Batch())
            {
                var target = typeof(DWriteText.Batch).GetField("_rt", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                byte[] Draw()
                {
                    using (var bmp = new Bitmap(200, 40, PixelFormat.Format32bppPArgb))
                    using (var stream = new MemoryStream())
                    {
                        using (var g = Graphics.FromImage(bmp))
                        {
                            g.Clear(Color.White);
                            batch.Add("Clustered Index Scan", font, Color.Black, 5, 20);
                            batch.Flush(g, new Rectangle(0, 0, 200, 40), new Rectangle(0, 0, 200, 40));
                        }
                        bmp.Save(stream, ImageFormat.Bmp);
                        return stream.ToArray();
                    }
                }
                var drawn = Draw();
                using (var white = new Bitmap(200, 40, PixelFormat.Format32bppPArgb))
                using (var stream = new MemoryStream())
                {
                    using (var g = Graphics.FromImage(white)) g.Clear(Color.White);
                    white.Save(stream, ImageFormat.Bmp);
                    CollectionAssert.AreNotEqual(stream.ToArray(), drawn, "a text is drawn");
                }

                var lost = TargetThatEndsWith(unchecked((int)0x8899000C)); // D2DERR_RECREATE_TARGET
                target.SetValue(batch, lost);
                CollectionAssert.AreEqual(drawn, Draw(), "the same picture, on a new target");
                Assert.AreNotEqual(lost, (IntPtr)target.GetValue(batch), "the lost one is let go");

                target.SetValue(batch, TargetThatEndsWith(unchecked((int)0x80004005))); // E_FAIL
                Assert.ThrowsException<System.Runtime.InteropServices.COMException>(() => Draw());
                CollectionAssert.AreEqual(drawn, Draw(), "the next frame is drawn");
            }
        }

        // Scrolling moves the pixels on screen and paints only the strip that comes into view, so a frame must be the same
        // at every whole-pixel offset, pixel for pixel where two overlap; at zooms with fractional device positions too
        [TestMethod]
        public void Scrolling_MovesPixelsThatAreWhatARepaintDraws()
        {
            var plan = PlanParser.Parse(Samples.Text(Samples.Example02));
            Samples.OnStaThread(() =>
            {
                DiagramContent content;
                using (var m = new DiagramTextMeasurer()) content = DiagramContent.Build(plan.Statements, m);
                const int W = 900, H = 600;
                foreach (var zoom in new[] { 1.0, 1.25, 1.5, 0.67 })
                    using (var view = new DiagramView { Size = new Size(W, H) })
                    {
                        view.ZoomFactor = zoom;
                        view.Content = content;
                        foreach (var start in new[] { new Point(0, 0), new Point(410, 777) })
                            foreach (var step in new[] { new Size(0, 40), new Size(0, 123), new Size(57, 0), new Size(31, 19) })
                            {
                                var a = PixelsAt(view, start, W, H);
                                var b = PixelsAt(view, start + step, W, H);
                                int differ = 0, compared = 0;
                                // Client area only: the scroll bars are in the picture too, and their thumbs do move
                                for (var y = step.Height; y < view.ClientSize.Height; y++)
                                    for (var x = step.Width; x < view.ClientSize.Width; x++)
                                    {
                                        compared++;
                                        if (a[(y * W + x)] != b[((y - step.Height) * W + (x - step.Width))]) differ++;
                                    }
                                Assert.AreEqual(0, differ, "zoom " + zoom + ", from " + start + " by " + step + ": " + differ + " of " + compared + " pixels differ after the shift");
                            }
                    }
            });
        }

        // Scroll paints only the strip it uncovers: a frame painted in strips lower than a line of text, at every offset, is
        // the frame painted whole. Glyphs across a strip's edge (Direct2D drew a cut glyph otherwise than whole), the share's
        // span over a node's box and labels far above an arrow (rows out over rows read) were left as before the scroll
        [TestMethod]
        public void Strips_PaintWhatAWholeFrameDraws()
        {
            var plan = PlanParser.Parse(Samples.Text(Samples.Actual));
            Samples.OnStaThread(() =>
            {
                DiagramContent content;
                using (var m = new DiagramTextMeasurer()) content = DiagramContent.Build(plan.Statements, m);
                Assert.IsTrue(content.Blocks.SelectMany(b => b.Layout.Arrows).Any(a => a.ReadText != null), "the plan has an arrow with the rows read");
                const int W = 900, H = 400, Strip = 7;
                using (var view = new DiagramView { Size = new Size(W, H), Content = content })
                {
                    int[] Paint(int strip, int offset)
                    {
                        using (var bmp = new Bitmap(W, H))
                        {
                            using (var g = Graphics.FromImage(bmp))
                                for (var y = -offset; y < H; y += strip)
                                {
                                    var r = Rectangle.Intersect(new Rectangle(0, y, W, strip), new Rectangle(0, 0, W, H));
                                    var state = g.Save();
                                    g.SetClip(r);
                                    view.PaintArea(g, r);
                                    g.Restore(state);
                                }
                            var data = bmp.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                            try
                            {
                                var pixels = new int[W * H];
                                for (var y = 0; y < H; y++) System.Runtime.InteropServices.Marshal.Copy(data.Scan0 + y * data.Stride, pixels, y * W, W);
                                return pixels;
                            }
                            finally { bmp.UnlockBits(data); }
                        }
                    }
                    var whole = Paint(H, 0);
                    for (var offset = 0; offset < Strip; offset++)
                    {
                        var striped = Paint(Strip, offset);
                        var differ = whole.Where((p, i) => p != striped[i]).Count();
                        Assert.AreEqual(0, differ, differ + " pixels differ between the frame painted whole and in strips of " + Strip + " px from " + -offset);
                    }
                }
            });
        }

        #endregion

        #region Keys

        // Keys glide the diagram: an arrow a line, Page Down and Ctrl+arrow a page less a line, Ctrl+End the bottom
        // right corner; the arrows are the view's (no move of the focus); a scroll by other means (bars, wheel) ends
        // the glide where it put the view
        [TestMethod]
        public void Keys_GlideTheDiagram()
        {
            var plan = PlanParser.Parse(Samples.Text(Samples.Example02));
            Samples.OnStaThread(() =>
            {
                DiagramContent content;
                using (var m = new DiagramTextMeasurer()) content = DiagramContent.Build(plan.Statements, m);
                using (var owner = new Form { StartPosition = FormStartPosition.Manual, Location = new Point(0, 0), Size = new Size(700, 400), ShowInTaskbar = false })
                {
                    var view = new DiagramView { Dock = DockStyle.Fill, Content = content };
                    owner.Controls.Add(view);
                    owner.Show();
                    var press = typeof(DiagramView).GetMethod("OnKeyDown", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                    var timer = typeof(DiagramView).GetField("_glideTimer", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                    Point At() => new Point(-view.AutoScrollPosition.X, -view.AutoScrollPosition.Y);
                    void Press(Keys k) => press.Invoke(view, new object[] { new KeyEventArgs(k) });
                    void Settle()
                    {
                        var until = DateTime.Now.AddSeconds(3);
                        while (((Timer)timer.GetValue(view))?.Enabled == true && DateTime.Now < until) { Application.DoEvents(); System.Threading.Thread.Sleep(5); }
                        Assert.IsFalse(((Timer)timer.GetValue(view)).Enabled, "the glide came to rest");
                    }
                    var line = (int)Math.Round(DiagramView.KeyStep * view.DeviceDpi / 96.0);
                    var max = new Point(view.DisplayRectangle.Width - view.ClientSize.Width, view.DisplayRectangle.Height - view.ClientSize.Height);
                    Assert.IsTrue(max.X > 3 * line && max.Y > 3 * line, "the diagram scrolls both ways");

                    Assert.IsTrue((bool)typeof(Control).GetMethod("IsInputKey", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(view, new object[] { Keys.Down }), "the arrows are the view's");
                    Press(Keys.Down);
                    Assert.AreEqual(Point.Empty, At(), "nothing moves before the first frame");
                    Settle();
                    Assert.AreEqual(new Point(0, line), At(), "an arrow: a line");
                    Press(Keys.Right); Press(Keys.Right); Press(Keys.Up);
                    Settle();
                    Assert.AreEqual(new Point(2 * line, 0), At(), "presses add up");
                    Press(Keys.PageDown);
                    Settle();
                    Assert.AreEqual(new Point(2 * line, Math.Min(max.Y, view.ClientSize.Height - line)), At(), "Page Down: a page less a line");
                    Press(Keys.Control | Keys.Up);
                    Press(Keys.Control | Keys.Right);
                    Settle();
                    Assert.AreEqual(new Point(Math.Min(max.X, 2 * line + view.ClientSize.Width - line), 0), At(), "Ctrl+arrow: a page that way");
                    Press(Keys.Control | Keys.Left);
                    Settle();
                    Assert.AreEqual(new Point(2 * line, 0), At(), "Ctrl+Left: a page back");
                    Press(Keys.Control | Keys.End);
                    Settle();
                    Assert.AreEqual(max, At(), "Ctrl+End: the bottom right corner");
                    Press(Keys.Home);
                    Assert.IsTrue(((Timer)timer.GetValue(view)).Enabled, "on its way");
                    view.AutoScrollPosition = new Point(100, 50); // Bar dragged meanwhile
                    Settle();
                    Assert.AreEqual(new Point(100, 50), At(), "another scroll ends the glide where it put the view");
                }
            });
        }

        #endregion

        #region Helpers

        // View's pixels scrolled to a position (clamped by the control like a user scroll)
        private static int[] PixelsAt(DiagramView view, Point at, int w, int h)
        {
            view.AutoScrollPosition = at;
            Assert.AreEqual(at, new Point(-view.AutoScrollPosition.X, -view.AutoScrollPosition.Y), "the canvas is large enough to scroll to " + at);
            using (var bmp = new Bitmap(w, h))
            {
                view.DrawToBitmap(bmp, new Rectangle(0, 0, w, h));
                var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                try
                {
                    var pixels = new int[w * h];
                    for (var y = 0; y < h; y++) System.Runtime.InteropServices.Marshal.Copy(data.Scan0 + y * data.Stride, pixels, y * w, w);
                    return pixels;
                }
                finally { bmp.UnlockBits(data); }
            }
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr GetWindow(IntPtr hwnd, uint cmd);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

        private static void BringToTop(IntPtr hwnd) => SetWindowPos(hwnd, IntPtr.Zero /* HWND_TOP */, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 /* NOSIZE | NOMOVE | NOACTIVATE */);

        // a is above b in the z-order of the top-level windows
        private static bool Above(IntPtr a, IntPtr b)
        {
            for (var w = GetWindow(b, 3 /* GW_HWNDPREV */); w != IntPtr.Zero; w = GetWindow(w, 3))
                if (w == a) return true;
            return false;
        }

        private static int Descendants(PlanOperator op) => op.Children.Sum(c => 1 + Descendants(c));

        // Left click at a point of a block's canvas (diagram pixels), through the control's own mouse handling
        private static void Click(DiagramView view, DiagramContent.Block b, double x, double y)
        {
            var p = new Point((int)Math.Round(DiagramContent.Padding + x), (int)Math.Round(b.CanvasTop + y));
            typeof(Control).GetMethod("OnMouseDown", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                .Invoke(view, new object[] { new MouseEventArgs(MouseButtons.Left, 1, p.X, p.Y, 0) });
            typeof(Control).GetMethod("OnMouseUp", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                .Invoke(view, new object[] { new MouseEventArgs(MouseButtons.Left, 1, p.X, p.Y, 0) });
        }

        private static void Save(DiagramView view, DiagramContent content, string name)
        {
            var w = (int)Math.Min(4000, Math.Ceiling(content.Width)) + 20;
            var h = (int)Math.Min(4000, Math.Ceiling(content.Height)) + 20;
            view.Size = new Size(w, h);
            using (var bmp = new Bitmap(w, h))
            {
                view.DrawToBitmap(bmp, new Rectangle(0, 0, w, h));
                bmp.Save(Path.Combine(OutDir, name + ".png"), ImageFormat.Png);
            }
        }

        #endregion

        #region Layout

        // Plan of many operators is laid out a statement per thread (DiagramContent.Build): each block is what the
        // statement laid out alone gives (one statement: no threads)
        [TestMethod]
        public void ParallelLayout_GivesEachStatementItsOwnLayout()
        {
            var dir = Path.Combine(Path.GetTempPath(), "ExecutionPlan.NativeDiagramTests");
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, "Parallel.sqlplan");
            LargeFixture.Write(path, 3000, 8);
            var plan = PlanParser.Parse(File.ReadAllText(path));
            Assert.IsTrue(plan.Statements.Sum(s => s.Operators.Count) >= 2000, "enough operators to be laid out in parallel");
            string Shape(StatementLayout l) =>
                l.Width + "x" + l.Height + "\n" + string.Join("\n", l.Nodes.Select(n => n.Id + " " + n.Left + " " + n.Top))
                + "\n" + string.Join("\n", l.Arrows.Select(a => a.Child.Id + " " + a.StrokeWidth + " " + string.Join(" ", a.Points) + " " + a.Toggle));
            using (var m = new DiagramTextMeasurer())
            {
                var all = DiagramContent.Build(plan.Statements, m);
                Assert.AreEqual(plan.Statements.Count, all.Blocks.Count);
                for (var i = 0; i < plan.Statements.Count; i++)
                {
                    Assert.AreSame(plan.Statements[i], all.Blocks[i].Statement, "the blocks in the statements' order");
                    var alone = DiagramContent.Build(new[] { plan.Statements[i] }, m).Blocks[0];
                    Assert.AreEqual(Shape(alone.Layout), Shape(all.Blocks[i].Layout), "statement " + i);
                    Assert.AreEqual(alone.HeaderWidth, all.Blocks[i].HeaderWidth, "header of statement " + i);
                }
            }
            File.Delete(path);
        }

        // 10,000-operator plan as one content: built quickly and drawn by parts (only what is in view)
        [TestMethod]
        public void LargePlan_IsLaidOutAndDrawnQuickly()
        {
            var plan = PlanParser.Parse(Samples.Text(LargeFixture.FileName));
            Samples.OnStaThread(() =>
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                DiagramContent content;
                using (var m = new DiagramTextMeasurer()) content = DiagramContent.Build(plan.Statements, m);
                var buildMs = clock.ElapsedMilliseconds;
                using (var view = new DiagramView { Size = new Size(1600, 1000) })
                using (var bmp = new Bitmap(1600, 1000))
                {
                    view.Content = content;
                    clock.Restart();
                    view.DrawToBitmap(bmp, new Rectangle(0, 0, 1600, 1000));
                    var drawMs = clock.ElapsedMilliseconds;
                    Console.WriteLine("whole plan: " + content.Blocks.Sum(b => b.Layout.Nodes.Count) + " nodes, layout " + buildMs + " ms, one screen drawn in " + drawMs + " ms, canvas "
                        + Math.Round(content.Width) + " x " + Math.Round(content.Height) + " px");
                    Assert.IsTrue(buildMs < 10000 && drawMs < 2000, "layout " + buildMs + " ms, drawing " + drawMs + " ms");
                }
            });
        }

        #endregion
    }
}
