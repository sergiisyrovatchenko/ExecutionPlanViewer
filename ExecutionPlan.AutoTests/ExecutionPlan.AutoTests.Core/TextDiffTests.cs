using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ExecutionPlan.Core.Compare;

namespace ExecutionPlan.Tests
{
    // TextDiff: two statement texts side by side, the rows of lines and the tokens that differ, each option that leaves a kind of difference out
    [TestClass]
    public class TextDiffTests
    {
        private static string Kinds(TextDiff d) => string.Join(",", d.Rows.Select(r => r.Kind.ToString()[0]));

        // Runs of rows that differ
        private static int Differences(TextDiff d) =>
            d.Rows.Where((r, i) => r.Kind != DiffRowKind.Same && (i == 0 || d.Rows[i - 1].Kind == DiffRowKind.Same)).Count();

        // Characters of a side marked changed, as text
        private static string Changed(string text, bool[] changed) =>
            new string(text.Select((c, i) => changed[i] ? c : '.').ToArray());

        [TestMethod]
        public void TextDiff_TheSameText_IsOneRowPerLine()
        {
            var d = TextDiff.Of("SELECT a\r\nFROM t", "SELECT a\r\nFROM t");
            Assert.AreEqual("S,S", Kinds(d));
            Assert.AreEqual(0, Differences(d));
            Assert.IsFalse(d.ChangedA.Any(c => c) || d.ChangedB.Any(c => c));
        }

        [TestMethod]
        public void TextDiff_LinesAddedRemovedAndChanged_AreRowsAcrossFromNothing()
        {
            var d = TextDiff.Of("SELECT a\nFROM t\nWHERE YEAR(d) = 2013\nORDER BY a", "SELECT a\nFROM t\nWHERE d >= @from\nAND d < @to\nORDER BY a");
            Assert.AreEqual("S,S,C,A,S", Kinds(d));
            Assert.AreEqual(1, Differences(d));
            Assert.AreEqual(2, d.Rows[2].LineA);
            Assert.AreEqual(-1, d.Rows[3].LineA, "added: nothing across");
            // Tokens that differ, not the whole line
            StringAssert.Contains(Changed(d.A, d.ChangedA), "YEAR(");
            Assert.IsTrue(Changed(d.A, d.ChangedA).Contains("WHERE") == false, "WHERE is on both sides");
            var removed = TextDiff.Of("x\ndebug\ny", "x\ny");
            Assert.AreEqual("S,R,S", Kinds(removed));
        }

        [TestMethod]
        public void TextDiff_Ignore_LeavesThatDifferenceOut()
        {
            Assert.AreEqual("C", Kinds(TextDiff.Of("SELECT  a", "SELECT a")));
            Assert.AreEqual("S", Kinds(TextDiff.Of("SELECT  a", "SELECT a", DiffIgnore.WhiteSpace)));
            Assert.AreEqual("S,S,S", Kinds(TextDiff.Of("x\n\ny", "x\ny\n", DiffIgnore.WhiteSpace)).Substring(0, 5), "a blank line is white space");
            Assert.AreEqual("S", Kinds(TextDiff.Of("WHERE a=1 AND f(b,c)", "  WHERE a = 1 AND f( b, c )  ", DiffIgnore.WhiteSpace)));
            var alias = TextDiff.Of("SELECT Id Name FROM t", "SELECT IdName FROM t", DiffIgnore.WhiteSpace);
            Assert.AreEqual("C", Kinds(alias), "a column with an alias is not another column");
            Assert.AreEqual(".......Id.Name.......", Changed(alias.A, alias.ChangedA));

            Assert.AreEqual("C", Kinds(TextDiff.Of("select a from t", "SELECT a FROM t")));
            Assert.AreEqual("S", Kinds(TextDiff.Of("select a from t", "SELECT a FROM t", DiffIgnore.Case)));

            var reflowed = TextDiff.Of("SELECT a, b FROM t", "SELECT a,\nb\nFROM t");
            Assert.AreNotEqual(0, Differences(reflowed));
            var ignored = TextDiff.Of("SELECT a, b FROM t", "SELECT a,\nb\nFROM t", DiffIgnore.LineBreaks);
            Assert.AreEqual(0, Differences(ignored), "the same code on other lines");
            Assert.AreEqual(3, ignored.Rows.Count, "each side keeps its lines");
            var changed = TextDiff.Of("SELECT a, b FROM t", "SELECT a,\nc\nFROM t", DiffIgnore.LineBreaks);
            Assert.AreEqual("SELECT a, b FROM t".IndexOf('b'), Changed(changed.A, changed.ChangedA).IndexOf('b'));
        }

        [TestMethod]
        public void TextDiff_TheTunedReport_ShowsTheRewrite()
        {
            var a = Samples.Plan(Samples.Compare02).Statements[0].StatementText;
            var b = Samples.Plan(Samples.Compare01).Statements[0].StatementText;
            var d = TextDiff.Of(a, b);
            Assert.AreEqual(1, Differences(d), string.Join(" | ", d.Rows));
            StringAssert.Contains(Changed(d.A, d.ChangedA), "YEAR");
            StringAssert.Contains(Changed(d.B, d.ChangedB), "@from");
        }
    }
}
