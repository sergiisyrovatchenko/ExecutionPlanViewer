using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ExecutionPlan.Core;
using ExecutionPlan.Core.Diagram;
using ExecutionPlan.Render;

namespace ExecutionPlan.Tests
{
    // Browser page (WebDiagram) in headless Edge: its script lays every statement out (in each arrow mode; folded as it
    // starts, unfolded, to the join skeleton, to the critical paths, compact), writes the layouts down (#dump), runs
    // every tooltip and menu command once and clicks every row of its grid. The layouts must be the application's
    // (DiagramLayout with DirectWrite widths) to the millionth of a pixel
    [TestClass]
    public class WebDiagramTests
    {
        [DataTestMethod]
        [DataRow(Samples.Example04)]
        [DataRow(Samples.Example01)]
        [DataRow(Samples.Example02)]
        [DataRow(Samples.Actual)]
        [DataRow(Samples.Estimated)]
        [DataRow(Samples.Example05)]
        public void PageLayout_IsTheApplications(string sample)
        {
            var plan = Samples.Plan(sample);
            var html = new WebDiagram { Title = sample }.Html(plan.Statements);
            var dump = (Dictionary<string, object>)new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(RunPage(sample, html));
            Assert.AreEqual(plan.Statements.Sum(s => 1 + s.Operators.Count + s.Operators.Count(o => o.Children.Count > 0)), Convert.ToInt32(dump["tips"]),
                "a tooltip for every node and stub");
            Assert.AreEqual(plan.Statements.Sum(s => DiagramData.StatementFigures(s).Count(f => DiagramData.FigureTip(s, f.Kind) != null)
                    + StatementGridColumns.All.Count(c => DiagramData.FigureTip(c.Column.Name, s.Operators, s.Waits) != null)), Convert.ToInt32(dump["figures"]),
                "a tooltip for every figure of a header and of the grid that is made of parts");
            Assert.AreEqual(0, Convert.ToInt32(dump["sized"]), "statements whose start layout is not of the size the page was given");
            Assert.AreEqual(plan.Statements.Count, Convert.ToInt32(dump["grid"]), "a grid row for every statement");
            Assert.AreEqual(WebDiagram.ContextMenu.Count, Convert.ToInt32(dump["menu"]), "the menu");
            Assert.AreEqual(plan.Statements.Count - 1, Convert.ToInt32(dump["current"]), "the row clicked last is current");
            var layouts = ((object[])dump["layouts"]).Cast<Dictionary<string, object>>().ToList();
            var heat = DiagramLayout.HeatWeights(plan.Statements);
            var folds = new Dictionary<string, Func<PlanStatement, ICollection<int>>>
            {
                ["start"] = st => st.Operators.Count > DiagramLayout.AutoFoldOperators ? DiagramLayout.JoinSkeleton(st) : new HashSet<int>(),
                ["expanded"] = st => new HashSet<int>(),
                ["joins"] = DiagramLayout.JoinSkeleton,
                ["critical"] = st => DiagramLayout.CriticalSkeleton(st, heat[st]),
                ["compact"] = st => new HashSet<int>(), // Its operators of CompactHidden hidden
            };
            var i = 0;
            using (var measurer = new DiagramTextMeasurer())
                foreach (var mode in plan.IsActual ? DiagramArrowMode.All : new[] { DiagramArrowMode.ActualRows })
                    foreach (var f in folds)
                        foreach (var st in plan.Statements)
                        {
                            var at = sample + " #" + st.Index + " " + mode + " " + f.Key;
                            Assert.IsTrue(i < layouts.Count, at + ": not in the page's dump");
                            Compare(DiagramLayout.Layout(st, measurer, f.Value(st), mode, hidden: f.Key == "compact" ? DiagramLayout.CompactHidden(st) : null), layouts[i++], at);
                        }
            Assert.AreEqual(layouts.Count, i, "layouts in the page's dump");
        }

        // Page without its statements grid: no grid rows, no current row, the same menu
        [TestMethod]
        public void PageWithoutGrid_IsTheDiagramAlone()
        {
            var plan = Samples.Plan(Samples.Example02);
            var html = new WebDiagram { Title = Samples.Example02, StatementsGrid = false }.Html(plan.Statements);
            var dump = (Dictionary<string, object>)new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(RunPage("Example_02-nogrid", html));
            Assert.AreEqual(0, Convert.ToInt32(dump["grid"]), "no grid rows");
            Assert.AreEqual(-1, Convert.ToInt32(dump["current"]), "no current row");
            Assert.AreEqual(WebDiagram.ContextMenu.Count, Convert.ToInt32(dump["menu"]), "the menu");
        }

        // Table that measures the page's texts on Linux, against DirectWrite: the fonts of WebDiagram.FontOf
        // The table has no kerning: "To" is a tenth of the size wider, a long text up to 3 %, all of them together under 1 %
        [TestMethod]
        public void FontWidths_AreDirectWrites()
        {
            List<string> texts;
            using (var measurer = new DiagramTextMeasurer())
                texts = new[] { Samples.Example04, Samples.Actual }.SelectMany(s => Samples.Plan(s).Statements)
                    .SelectMany(st => DiagramLayout.Layout(st, measurer).Nodes)
                    .SelectMany(n => new[] { n.Label, n.Label2, n.Alias, n.ReadsText, n.DurationText, n.CpuText }).Where(s => !string.IsNullOrEmpty(s)).Distinct().ToList();
            texts.Add("Индекс [dbo].[Заказы] – 12 µs → ≤ 5 €");
            Assert.IsTrue(texts.Count > 300, "texts to measure: " + texts.Count);
            const float Px = 100;
            foreach (var (face, weight) in new[] { (Theme.Font.Name, 400), (Theme.Font.Name, (int)Theme.Semibold.Value), (Theme.Font.Name, 700), (Theme.HeaderFont.Name, 400), (Theme.CodeFont.Name, 400) })
                using (var font = new DWriteFont(face, Px, weight))
                {
                    var at = face + " " + weight + ": ";
                    var table = FontWidths.Of(face, weight);
                    Assert.AreEqual(font.Ascent, table.Ascent * Px, 0.01, at + "ascent");
                    Assert.AreEqual(font.Descent, table.Descent * Px, 0.01, at + "descent");
                    Assert.AreEqual(font.LineGap, table.LineGap * Px, 0.01, at + "line gap");
                    Assert.AreEqual(font.CapHeight, table.CapHeight * Px, 0.01, at + "capitals");
                    foreach (var text in texts)
                    {
                        var width = DWriteText.Width(text, font);
                        Assert.AreEqual(width, table.Width(text) * Px, Math.Max(Px / 10, width * 0.03), at + text);
                    }
                    var all = texts.Sum(text => DWriteText.Width(text, font));
                    Assert.AreEqual(all, texts.Sum(table.Width) * Px, all * 0.01, at + "all texts");
                }
        }

        private static void Compare(StatementLayout expected, Dictionary<string, object> page, string at)
        {
            Assert.AreEqual(expected.Width, Convert.ToInt32(page["width"]), at + ": width");
            Assert.AreEqual(expected.Height, Convert.ToInt32(page["height"]), at + ": height");
            var nodes = (object[])page["nodes"];
            Assert.AreEqual(expected.Nodes.Count, nodes.Length, at + ": nodes");
            for (var k = 0; k < nodes.Length; k++)
            {
                var n = expected.Nodes[k];
                var p = (object[])nodes[k];
                var where = at + ": node " + (n.Id ?? "statement");
                Assert.AreEqual(n.Id, (string)p[0], where);
                Assert.AreEqual(n.Column, Convert.ToInt32(p[1]), where + " column");
                Assert.AreEqual(n.Row, Convert.ToInt32(p[2]), where + " row");
                Near(n.Left, p[3], where + " left");
                Near(n.Top, p[4], where + " top");
            }
            var arrows = (object[])page["arrows"];
            Assert.AreEqual(expected.Arrows.Count, arrows.Length, at + ": arrows");
            for (var k = 0; k < arrows.Length; k++)
            {
                var a = expected.Arrows[k];
                var p = (object[])arrows[k];
                var where = at + ": arrow " + a.Child.Id;
                Assert.AreEqual(a.Child.Id, (string)p[0], where);
                Assert.AreEqual(a.StrokeWidth, Convert.ToInt32(p[1]), where + " width");
                Assert.AreEqual(a.HeadCovered, (bool)p[2], where + " head");
                var points = (object[])p[3];
                Assert.AreEqual(a.Points.Count, points.Length, where + " points");
                for (var j = 0; j < points.Length; j++)
                {
                    Near(a.Points[j].X, ((object[])points[j])[0], where + " point " + j);
                    Near(a.Points[j].Y, ((object[])points[j])[1], where + " point " + j);
                }
                Near(a.TipX, p[4], where + " tip");
                Near(a.TipY, p[5], where + " tip");
                var toggle = (object[])p[6];
                Assert.AreEqual(a.Toggle.HasValue, toggle != null, where + " toggle");
                if (toggle != null) { Near(a.Toggle.Value.X, toggle[0], where + " toggle"); Near(a.Toggle.Value.Y, toggle[1], where + " toggle"); }
                var hidden = (object[])p[7];
                Assert.AreEqual(a.HiddenAt.HasValue, hidden != null, where + " hidden");
                if (hidden != null) { Near(a.HiddenAt.Value.X, hidden[0], where + " hidden"); Near(a.HiddenAt.Value.Y, hidden[1], where + " hidden"); }
            }
        }

        private static void Near(double expected, object actual, string what) =>
            Assert.AreEqual(Math.Round(expected, 6), Convert.ToDouble(actual, CultureInfo.InvariantCulture), 1.5e-6, what);

        // Page from a temporary file in headless Edge with #dump: what its script wrote into <pre id="dump">
        internal static string RunPage(string name, string html)
        {
            var edge = new[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) }
                .Select(d => Path.Combine(d, @"Microsoft\Edge\Application\msedge.exe")).FirstOrDefault(File.Exists);
            if (edge == null) Assert.Inconclusive("Microsoft Edge is not installed");
            var dir = Path.Combine(Path.GetTempPath(), "ExecutionPlan.WebDiagramTests");
            Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, Path.GetFileNameWithoutExtension(name) + ".html");
            File.WriteAllText(file, html, new UTF8Encoding(false));
            try
            {
                var start = new ProcessStartInfo(edge,
                    "--headless=new --disable-gpu --no-first-run --allow-file-access-from-files"
                    + " \"--user-data-dir=" + Path.Combine(dir, "edge-profile-" + Path.GetFileNameWithoutExtension(name)) + "\""
                    + " --window-size=1600,1000 --virtual-time-budget=5000 --dump-dom \"" + new Uri(file).AbsoluteUri + "#dump\"")
                { UseShellExecute = false, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8, CreateNoWindow = true };
                string dom;
                using (var process = Process.Start(start))
                {
                    var reading = process.StandardOutput.ReadToEndAsync();
                    if (!process.WaitForExit(120000)) { try { process.Kill(); } catch (InvalidOperationException) { } Assert.Fail(name + ": headless Edge did not finish in 2 minutes"); }
                    dom = reading.GetAwaiter().GetResult();
                }
                const string open = "<pre id=\"dump\">";
                var from = dom.LastIndexOf(open, StringComparison.Ordinal);
                var to = from < 0 ? -1 : dom.IndexOf("</pre>", from, StringComparison.Ordinal);
                if (to < 0) Assert.Fail(name + ": the page wrote no dump (a script error?), DOM of " + dom.Length + " characters");
                return WebUtility.HtmlDecode(dom.Substring(from + open.Length, to - from - open.Length));
            }
            finally { try { File.Delete(file); } catch (IOException) { } }
        }
    }
}
