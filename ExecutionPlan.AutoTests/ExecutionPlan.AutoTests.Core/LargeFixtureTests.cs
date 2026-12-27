using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ExecutionPlan.Core;

namespace ExecutionPlan.Tests
{
    // Generator of the stress plan: deterministic, and the parser takes whole what it writes
    [TestClass]
    public class LargeFixtureTests
    {
        [TestMethod]
        public void Generator_IsDeterministic_AndWritesAConsistentActualPlan()
        {
            var dir = Path.Combine(Path.GetTempPath(), "ExecutionPlan.Tests");
            Directory.CreateDirectory(dir);
            string a = Path.Combine(dir, "fixture-a.sqlplan"), b = Path.Combine(dir, "fixture-b.sqlplan");
            try
            {
                var written = LargeFixture.Write(a, 600, 4);
                Assert.AreEqual(written, LargeFixture.Write(b, 600, 4));
                var text = File.ReadAllText(a);
                Assert.AreEqual(text, File.ReadAllText(b), "the same arguments give the same file");
                Assert.IsFalse(text.Contains("NaN"), "every figure is a number");

                var plan = PlanParser.Parse(text);
                Assert.AreEqual(4, plan.Statements.Count);
                Assert.AreEqual(written, plan.AllOperators.Count(), "the generator counts the operators it wrote");
                Assert.IsTrue(written > 500 && written < 700, "about the 600 operators asked for: " + written);
                Assert.IsTrue(plan.IsActual, "an actual plan: runtime counters on every operator");
                foreach (var st in plan.Statements)
                {
                    Assert.IsTrue(st.SubtreeCost > 0, "statement " + st.StatementId + " has a cost");
                    foreach (var op in st.Operators)
                        Assert.IsTrue(op.SubtreeCost >= op.Children.Sum(c => c.SubtreeCost) - 1e-4, "statement " + st.StatementId + ", node " + op.NodeId + ": a subtree costs at least its inputs (" + op.SubtreeCost + " vs " + op.Children.Sum(c => c.SubtreeCost) + ")");
                }
                // Shapes the fixture exists for
                Assert.IsTrue(plan.AllOperators.Any(o => o.Parallel) && plan.AllOperators.Any(o => o.Lookup), "parallel branches and key lookups");
                Assert.IsTrue(plan.AllWarnings().Any(), "warnings");
            }
            finally { File.Delete(a); File.Delete(b); }
        }

        [TestMethod]
        public void Figures_AreRoundedOnTheExactValue_AndLoseTheirTrailingZeros()
        {
            Assert.AreEqual("0", LargeFixture.Fmt(0));
            Assert.AreEqual("1", LargeFixture.Fmt(1, 2));
            Assert.AreEqual("0.5", LargeFixture.Fmt(0.5));
            Assert.AreEqual("1200", LargeFixture.Fmt(1200, 2), "the zeros of the integer part stay");
            Assert.AreEqual("0.13", LargeFixture.Fmt(0.125, 2), "an exact half goes up");
            Assert.AreEqual("1", LargeFixture.Fmt(1.005, 2), "1.005 is 1.00499999999999989... in binary and rounds down");
            Assert.AreEqual("0.028501", LargeFixture.Fmt(0.0285 + 1 * 0.00000074));
            Assert.AreEqual("12345678901234.5", LargeFixture.Fmt(12345678901234.5), "more than 15 significant digits are written as they are");
        }
    }
}
