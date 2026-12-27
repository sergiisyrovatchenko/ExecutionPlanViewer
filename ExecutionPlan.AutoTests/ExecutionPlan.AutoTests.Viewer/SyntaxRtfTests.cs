using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ExecutionPlan.Core.Text;
using ExecutionPlan.Viewer;

namespace ExecutionPlan.Tests
{
    // SyntaxRtf: the RTF of the code boxes is well-formed, escapes and has the palette; the highlight limit weighs its size
    [TestClass]
    public class SyntaxRtfTests
    {
        [TestMethod]
        public void HighlightLimit_WeighsTheRtfSize_NotTheCharacterCount()
        {
            // Estimate follows the real RTF (a character outside ASCII becomes a seven-character \uNNNN? escape)
            var sample = System.IO.File.ReadAllText(Samples.PathOf("Query_02.sql"));
            var actual = SyntaxRtf.ToRtf(sample, SyntaxLanguage.Sql).Length;
            var estimated = SyntaxRtf.EstimatedRtfLength(sample);
            Assert.IsTrue(System.Math.Abs(estimated - actual) < actual / 10, "ASCII sample: estimated " + estimated + ", actual " + actual);
            var cyrillicSample = "SELECT [Колонка], N'текст комментария' FROM dbo.Таблица AS т WHERE т.[Имя] = N'значение' -- примечание\r\n";
            actual = SyntaxRtf.ToRtf(cyrillicSample, SyntaxLanguage.Sql).Length;
            estimated = SyntaxRtf.EstimatedRtfLength(cyrillicSample);
            Assert.IsTrue(System.Math.Abs(estimated - actual) < actual / 10, "Cyrillic sample: estimated " + estimated + ", actual " + actual);
            Assert.IsTrue(SyntaxRtf.EstimatedRtfLength("") > 0 && SyntaxRtf.EstimatedRtfLength(null) == SyntaxRtf.EstimatedRtfLength(""), "an empty text is the header alone");

            // Same number of characters: ASCII just under the limit is coloured, Cyrillic (three times the RTF) is not
            var length = SyntaxRtf.MaxHighlightLength - 1;
            Assert.IsTrue(SyntaxRtf.FitsHighlightLimit(new string('a', length)), "ASCII at the limit");
            Assert.IsFalse(SyntaxRtf.FitsHighlightLimit(new string('т', length)), "Cyrillic at the same length");
            Assert.IsFalse(SyntaxRtf.FitsHighlightLimit(new string('a', SyntaxRtf.MaxHighlightLength + 1)), "ASCII over the limit");
            Assert.IsTrue(SyntaxRtf.FitsHighlightLimit("") && SyntaxRtf.FitsHighlightLimit(null));
        }

        [TestMethod]
        public void Rtf_IsWellFormed_EscapesAndCarriesThePalette()
        {
            var rtf = SyntaxRtf.ToRtf("SELECT '{a}' \\ \t N'текст' -- c\r\nFROM t", SyntaxLanguage.Sql);
            Assert.IsTrue(rtf.StartsWith(@"{\rtf1") && rtf.EndsWith("}"));
            Assert.AreEqual(rtf.Count(c => c == '{'), rtf.Count(c => c == '}'), "braces balanced");
            Assert.IsTrue(rtf.Contains(@"\{a\}") && rtf.Contains(@"\\") && rtf.Contains(@"\tab ") && rtf.Contains(@"\par"), rtf);
            Assert.IsTrue(rtf.Contains("\\u1090?"), "non-ANSI characters as \\uN? (U+0442 = 1090)");
            Assert.IsTrue(rtf.Contains(@"\red0\green0\blue255;"), "the keyword blue of the SSMS palette");
            Assert.IsTrue(rtf.Contains(@"\cf2 SELECT"), "keyword = colour 2 (kind 1 + 1)");
            Assert.IsTrue(rtf.Contains(@"\fonttbl{\f0\fmodern\fcharset0 Consolas;}") && rtf.Contains(@"\fs20"), "default font Consolas 9.75pt -> \\fs20");
            var plain = SyntaxRtf.ToRtf("a <> b", SyntaxLanguage.None, "Courier New", 11);
            Assert.IsTrue(plain.Contains("Courier New") && plain.Contains(@"\fs22") && !plain.Contains(@"\cf2"), plain);
            Assert.AreEqual(1, Regex.Matches(SyntaxRtf.ToRtf("", SyntaxLanguage.Sql), @"\\cf1 ").Count, "an empty text is a valid document");

            // Line break is one however it is written
            var lines = SyntaxRtf.ToRtf("SELECT 1\nFROM t", SyntaxLanguage.Sql);
            Assert.AreEqual(lines, SyntaxRtf.ToRtf("SELECT 1\rFROM t", SyntaxLanguage.Sql));
            Assert.AreEqual(lines, SyntaxRtf.ToRtf("SELECT 1\r\nFROM t", SyntaxLanguage.Sql));
            Assert.AreEqual(SyntaxHighlighter.ToTooltipMarkup("SELECT 1\nFROM t"), SyntaxHighlighter.ToTooltipMarkup("SELECT 1\rFROM t"));

            // Font name cannot break the font table
            var font = SyntaxRtf.ToRtf("x", SyntaxLanguage.None, "Fo{n}t;\\x");
            Assert.IsTrue(font.Contains(@"\fcharset0 Fo\{n\}t\\x;}"), font);
            Assert.AreEqual(font.Count(c => c == '{'), font.Count(c => c == '}'), "braces balanced");
        }
    }
}
