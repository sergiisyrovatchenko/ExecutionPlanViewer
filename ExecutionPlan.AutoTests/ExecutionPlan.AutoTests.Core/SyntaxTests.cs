using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ExecutionPlan.Core.Text;

namespace ExecutionPlan.Tests
{
    // SqlSyntax and its palette: tokens add up to the input, the kinds are right, one colour per kind (the RTF: SyntaxRtfTests)
    [TestClass]
    public class SyntaxTests
    {
        [TestMethod]
        public void Tokenizers_CoverTheText_AndClassify()
        {
            var sql = "SELECT TOP (10) [name], @x, @@ROWCOUNT, COUNT(*) AS c, count, LEFT(a, 1) -- comment\r\nFROM dbo.t LEFT JOIN u ON 1 = 1 WHERE s = N'it''s' AND n = 1.5e3 /* block */";
            var tokens = Samples.SqlTokens(sql);
            Assert.AreEqual(sql, string.Concat(tokens.Select(t => t.Text)), "the tokens are the text");
            bool Has(TokenKind kind, string text) => tokens.Any(t => t.Kind == kind && t.Text.Trim() == text);
            Assert.IsTrue(tokens.Any(t => t.Kind == TokenKind.Keyword && t.Text.StartsWith("SELECT")));
            Assert.IsTrue(Has(TokenKind.Identifier, "[name]"));
            Assert.IsTrue(Has(TokenKind.Variable, "@x"));
            Assert.IsTrue(Has(TokenKind.Function, "@@ROWCOUNT"), "system functions");
            Assert.IsTrue(Has(TokenKind.Function, "COUNT"), "a built-in before (");
            Assert.IsTrue(tokens.Any(t => t.Kind == TokenKind.Default && t.Text.Contains("count")), "a column called count is plain text");
            Assert.IsTrue(Has(TokenKind.Function, "LEFT"), "LEFT( is the function");
            Assert.IsTrue(tokens.Any(t => t.Kind == TokenKind.Keyword && t.Text.Trim() == "LEFT"), "the LEFT of LEFT JOIN is a keyword (no parenthesis follows)");
            Assert.IsTrue(Has(TokenKind.Comment, "-- comment") && Has(TokenKind.Comment, "/* block */"));
            Assert.IsTrue(Has(TokenKind.String, "N'it''s'"), "doubled quotes stay inside the literal");
            Assert.IsTrue(Has(TokenKind.Number, "1.5e3"));
            Assert.IsTrue(tokens.Any(t => t.Kind == TokenKind.Default && t.Text.Trim() == "t"), "a table name is plain text");

            var line = "<RelOp NodeId=\"3\" PhysicalOp='Index Seek'>text</RelOp>";
            var xml = SqlSyntax.TokenizeXml(line);
            Assert.AreEqual(line, string.Concat(xml.Select(t => t.Text)));
            Assert.IsTrue(xml.Any(t => t.Kind == TokenKind.XmlTag && t.Text == "RelOp"));
            Assert.IsTrue(xml.Any(t => t.Kind == TokenKind.XmlAttributeName && t.Text == "NodeId"));
            Assert.IsTrue(xml.Any(t => t.Kind == TokenKind.XmlAttributeValue && t.Text == "\"3\"") && xml.Any(t => t.Kind == TokenKind.XmlAttributeValue && t.Text == "'Index Seek'"));
            Assert.IsTrue(xml.Any(t => t.Kind == TokenKind.Default && t.Text == "text"), "element text is plain");
            Assert.IsTrue(xml.Any(t => t.Kind == TokenKind.XmlDelimiter && t.Text == "</"));
            Assert.AreEqual(0, SqlSyntax.TokenizeXml("").Count);
            Assert.IsTrue(SqlSyntax.TokenizeXml("<!-- a = \"b\" -->").All(t => t.Kind == TokenKind.Comment), "nothing inside a comment is an attribute");
            var pi = "<RelOp NodeId=\"3\" PhysicalOp=\"Index Seek\" EstimateRows=\"1416.87\"><!-- x --><?pi?></RelOp>";
            Assert.AreEqual(pi, string.Concat(SqlSyntax.TokenizeXml(pi).Select(t => t.Text)));

            // One vocabulary: what the formatter upper-cases as a function or a type, the highlighter colours
            var shared = Samples.SqlTokens("select translate(a, 'x', 'y'), compress(b), datetrunc(day, c), cast(d as sysname), count(*) from t where e = 1");
            foreach (var fn in new[] { "translate", "compress", "datetrunc", "count" })
                Assert.IsTrue(shared.Any(t => t.Kind == TokenKind.Function && t.Text.Trim() == fn), fn + " is a function to the highlighter as it is to the formatter");
            Assert.IsTrue(shared.Any(t => t.Kind == TokenKind.Keyword && t.Text.Trim() == "sysname"), "type names are keywords to the highlighter");
            var formatted = SqlFormatter.Format("select translate(a, 'x', 'y'), compress(b), datetrunc(day, c) from t");
            Assert.IsTrue(formatted.Contains("TRANSLATE(") && formatted.Contains("COMPRESS(") && formatted.Contains("DATETRUNC("), formatted);
            Assert.IsTrue(Samples.SqlTokens("select exists (select 1)").Any(t => t.Kind == TokenKind.Keyword && t.Text.Trim() == "exists"), "EXISTS ( stays a keyword, not a function");
            // "(" of a call may sit on the next line: still a function, as to the formatter
            Assert.IsTrue(Samples.SqlTokens("select COUNT\r\n(*) from t").Any(t => t.Kind == TokenKind.Function && t.Text == "COUNT"), "COUNT before a line break and (");
            Assert.IsTrue(Samples.SqlTokens("select count\n\t(*) from t").Any(t => t.Kind == TokenKind.Function && t.Text == "count"));
            Assert.IsTrue(SqlFormatter.Format("select count\r\n(*) from t").Contains("COUNT(*)"), "the formatter upper-cases it too");
        }

        [TestMethod]
        public void Lexer_NestedComments_EscapedBrackets_UnicodeWords()
        {
            bool Has(System.Collections.Generic.List<SyntaxToken> list, TokenKind kind, string text) => list.Any(t => t.Kind == kind && t.Text.Trim() == text);

            // Nested block comment is one comment; an unclosed one runs to the end (no tail coloured as code)
            var nested = "select 1 /* outer /* inner */ tail */ from t";
            var tokens = Samples.SqlTokens(nested);
            Assert.AreEqual(nested, string.Concat(tokens.Select(t => t.Text)));
            Assert.IsTrue(Has(tokens, TokenKind.Comment, "/* outer /* inner */ tail */"), string.Join(" | ", tokens));
            Assert.IsTrue(Has(tokens, TokenKind.Keyword, "from"), "the code after the comment is code again");
            var cut = Samples.SqlTokens("select a /* cut\r\nfrom t where x = 1");
            Assert.IsTrue(Has(cut, TokenKind.Comment, "/* cut\r\nfrom t where x = 1"), string.Join(" | ", cut));
            Assert.IsFalse(cut.Any(t => t.Kind == TokenKind.Keyword && t.Text.Trim() == "from"));

            // ]] is an escaped bracket inside a name
            var escaped = Samples.SqlTokens("select [a]]b], [c] from t");
            Assert.IsTrue(Has(escaped, TokenKind.Identifier, "[a]]b]"), string.Join(" | ", escaped));
            Assert.IsTrue(Has(escaped, TokenKind.Identifier, "[c]"));

            // Word in another script is a word of its own, not part of the whitespace around it
            var runs = new System.Collections.Generic.List<string>();
            SqlSyntax.ScanSql("SELECT x FROM dbo.Таблица AS t", (s, l, k) => runs.Add(k + ":" + "SELECT x FROM dbo.Таблица AS t".Substring(s, l)));
            Assert.IsTrue(runs.Contains("Default:Таблица"), string.Join(" | ", runs));
            Assert.IsTrue(runs.Contains("Operator:.") && runs.Contains("Keyword:AS"));
        }

        [TestMethod]
        public void Palette_OneColourPerKind()
        {
            Assert.AreEqual(System.Enum.GetValues(typeof(TokenKind)).Length, SyntaxPalette.SsmsLight.Count, "one colour per kind");
            Assert.AreEqual(0x0000FF, SyntaxPalette.SsmsLight[TokenKind.Keyword]);
            Assert.AreEqual(163, SyntaxPalette.Red(SyntaxPalette.SsmsLight[TokenKind.String]));
            Assert.ThrowsException<System.ArgumentException>(() => new SyntaxPalette(new[] { 1, 2 }));
        }
    }
}
