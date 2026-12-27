using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ExecutionPlan.Core;

namespace ExecutionPlan.Tests
{
    // Theme.cs against the code that uses it and the diagram that draws with it
    [TestClass]
    public class ThemeTests
    {
        [TestMethod]
        public void Theme_IsWhatTheApplicationDrawsWith()
        {
            // Theme.cs is the one place of colours, fonts and sizes: every value is used by the application's code as Theme.<Field>
            var root = System.IO.Path.GetDirectoryName(Samples.Dir);
            var code = string.Join("\n", new[] { "ExecutionPlan.Core", "ExecutionPlan.Render", "ExecutionPlan.Viewer" }
                .SelectMany(dir => System.IO.Directory.GetFiles(System.IO.Path.Combine(root, dir), "*.cs", System.IO.SearchOption.AllDirectories))
                .Where(f => !f.Contains(@"\obj\") && !f.EndsWith(@"\Theme.cs", System.StringComparison.OrdinalIgnoreCase))
                .Select(System.IO.File.ReadAllText));
            var fields = typeof(Theme).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            Assert.IsTrue(fields.Length > 60, "the theme has its values: " + fields.Length);
            var used = new HashSet<string>(Regex.Matches(code, @"\bTheme\.(\w+)").Cast<Match>().Select(m => m.Groups[1].Value));
            var unused = fields.Where(f => !used.Contains(f.Name)).Select(f => f.Name).ToList();
            Assert.AreEqual(0, unused.Count, "Theme.cs has values the application does not use: " + string.Join(", ", unused));
            Assert.AreEqual(12f, Theme.UiSize.Px);
            Assert.AreEqual(9f, Theme.UiSize.Points);
            Assert.AreEqual(7.5f, Theme.SmallSize.Points, "a size in pixels in points");

            // Diagram draws with the same values
            Assert.AreEqual(Theme.Arrow.Argb, ExecutionPlan.Render.DiagramColors.Arrow.ToArgb());
            Assert.AreEqual(Theme.TipBack.Argb, ExecutionPlan.Render.DiagramColors.TipBack.ToArgb());
            Assert.AreEqual(Theme.Font.Name, ExecutionPlan.Render.DiagramFonts.Node.Face);
            Assert.AreEqual(Theme.SmallSize.Px, ExecutionPlan.Render.DiagramFonts.Small.Px);
            Assert.AreEqual(Theme.HeaderFont.Name, ExecutionPlan.Render.DiagramFonts.Header.Face);
        }
    }
}
