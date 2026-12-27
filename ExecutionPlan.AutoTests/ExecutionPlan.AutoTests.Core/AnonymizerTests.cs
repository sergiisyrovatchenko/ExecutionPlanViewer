using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ExecutionPlan.Core;

namespace ExecutionPlan.Tests
{
    // PlanAnonymizer: identifiers renamed consistently, literals masked, figures and shape untouched
    [TestClass]
    public class AnonymizerTests
    {
        #region Names in the plan

        [TestMethod]
        public void Anonymize_RenamesEveryIdentifierConsistently_AndKeepsTheShape()
        {
            var xml = Samples.Text(Samples.Actual);
            var original = PlanParser.Parse(xml);
            var anonymized = PlanAnonymizer.Anonymize(xml);
            var plan = PlanParser.Parse(anonymized);

            Assert.AreEqual(original.AllOperators.Count(), plan.AllOperators.Count(), "same operators");
            Assert.AreEqual(original.Statements[0].SubtreeCost, plan.Statements[0].SubtreeCost, "figures untouched");
            Assert.AreEqual(original.AllOperators.Sum(o => o.ActualRows ?? 0), plan.AllOperators.Sum(o => o.ActualRows ?? 0), "counters untouched");
            foreach (var word in new[] { "AdventureWorks2022", "SalesOrderHeader", "SalesPersonID", "adventure-works" })
                Assert.IsFalse(anonymized.Contains(word), word + " must be gone (database, table, column, literal)");
            Assert.IsTrue(anonymized.Contains("[Db1]") && anonymized.Contains("[Table1]") && anonymized.Contains("[Col1]"), "neutral names");
            Assert.IsTrue(anonymized.Contains("[dbo]"), "dbo is kept");
            var table = plan.AllOperators.First(o => o.Object?.Table != null).Object.Table;
            Assert.IsTrue(table.StartsWith("[Table"), table);
            Assert.IsTrue(plan.Statements[0].StatementText.Contains(table.Trim('[', ']')), "the same replacement in the statement text: " + plan.Statements[0].StatementText);
            var xmlText = plan.Statements.Single(s => s.StatementText.Contains("XMLNAMESPACES")).StatementText;
            Assert.IsTrue(xmlText.Contains("'?'"), "literals become '?': " + xmlText);
            Assert.IsTrue(plan.AllOperators.Zip(original.AllOperators, (a, b) => a.Object?.IndexKind == b.Object?.IndexKind).All(same => same), "index kinds untouched");
            Assert.IsTrue(anonymized.Contains("FunctionName=\"isnull\""), "intrinsic function names are not identifiers");
        }

        [TestMethod]
        public void Anonymize_TheNamesAfterAs()
        {
            // Column names of the select list, which no other attribute names; a type after CAST's AS and a keyword stay
            var anonymized = PlanAnonymizer.Anonymize(Samples.Text(Samples.Actual));
            foreach (var word in new[] { "Mountain", "AnnualSales", "TerritoryTotal", "Revenue", "LastAnswer", "BrandsXml" })
                Assert.IsFalse(Regex.IsMatch(anonymized, @"\b" + word + @"\b"), word + " leaked");
            var text = string.Join("\n", PlanParser.Parse(anonymized).Statements.Select(s => s.StatementText));
            StringAssert.Contains(text, "AS NVARCHAR(4000)");
            Assert.IsTrue(Regex.IsMatch(text, @"\bAS Col\d+\b"), "a column's new name: " + text);
            Assert.IsTrue(Regex.IsMatch(text, @"\bAS a\d+\(Col\d+\)") && !text.Contains("AS e(n)"), "a derived table's alias and its column");
        }

        [TestMethod]
        public void Anonymize_Example_02_TempTablesFunctionsAndStatistics()
        {
            // Temp tables keep their prefix (even before a "("), a built-in function named as a column stays, statistics are renamed
            var big = PlanAnonymizer.Anonymize(Samples.Text(Samples.Example02));
            Assert.IsFalse(big.Contains("#tblStats"), "temp table renamed");
            Assert.IsTrue(big.Contains("#Temp"), "with its # prefix");
            Assert.IsTrue(big.Contains("DB_NAME()"), "DB_NAME() is a function, not the db_name column");
            Assert.IsFalse(big.Contains("plan_persist_runtime_stats"), "sys objects renamed too");
            Assert.IsFalse(big.Contains("[clst]"), "statistics names are identifiers too");
            Assert.IsTrue(big.Contains("Stat1"));
            var parsed = PlanParser.Parse(big);
            Assert.AreEqual(Samples.Plan(Samples.Example02).AllOperators.Count(), parsed.AllOperators.Count(), "the anonymized example still parses to the same tree");
            Assert.AreEqual(Samples.Plan(Samples.Example02).Totals.Cost, parsed.Totals.Cost, 1e-9);
        }

        #endregion

        #region Names in the SQL text

        [TestMethod]
        public void Anonymize_NamesThatOccurOnlyInTheSqlText()
        {
            var xml = Samples.FirstStatement(Samples.Actual);
            // Names only in the SQL text: EXEC targets, schema-qualified functions, bracketed names; parameters get @p
            // (@p1 to @p3 are the statement's own @From, @To and @MinTotal)
            var patched = xml.Patch("StatementText=\"", "StatementText=\"EXEC dbo.usp_Report @CustomerId; SELECT dbo.fn_Balance(1), [dbo].[fn_Other](2); ");
            var text = PlanParser.Parse(PlanAnonymizer.Anonymize(patched)).Statements[0].StatementText;
            foreach (var word in new[] { "usp_Report", "fn_Balance", "fn_Other", "CustomerId" }) Assert.IsFalse(text.Contains(word), word + " leaked: " + text);
            Assert.IsTrue(text.Contains("EXEC dbo.Proc1 @p4") && text.Contains("dbo.Fn1(1)") && text.Contains("[dbo].[Fn2](2)"), text);
        }

        // Function in a schema of its own, without brackets and nowhere else in the plan; a method of an xml or a CLR value looks the same and gives nothing away
        [TestMethod]
        public void Anonymize_FunctionsOfAnySchema_ButNotMethods()
        {
            var xml = Samples.FirstStatement(Samples.Actual).Patch("StatementText=\"", "StatementText=\"SELECT Sales.fn_Secret(1), Ledger.Billing.fn_Hidden (2), "
                + "Archive.dbo.fn_Old(3), Sales.StockOf(4), Sales.STOCK(5), x.value('.', 'int'), T.c.nodes('/a'), g.STDistance(k), n.GetAncestor(1); ");
            var text = PlanParser.Parse(PlanAnonymizer.Anonymize(xml)).Statements[0].StatementText;
            foreach (var word in new[] { "Sales", "fn_Secret", "Ledger", "Billing", "fn_Hidden", "Archive", "fn_Old", "StockOf", "STOCK" }) Assert.IsFalse(text.Contains(word), word + " leaked: " + text);
            StringAssert.Contains(text, "Schema1.Fn1(1), Db");
            StringAssert.Contains(text, ".dbo.Fn3(3), Schema1.Fn4(4), Schema1.Fn5(5), ");
            foreach (var method in new[] { @"\w+\.value\('\?', '\?'\)", @"\w+\.\w+\.nodes\('\?'\)", @"\w+\.STDistance\(\w+\)", @"\w+\.GetAncestor\(1\)" }) StringAssert.Matches(text, new Regex(method));
        }

        // Table function called without its schema, in the plan (an Object) or only in the text, and a table before the
        // "(" of its columns or hints; T-SQL functions keep their names
        [TestMethod]
        public void Anonymize_NamesBeforeAParenthesis_WithoutASchema()
        {
            var xml = Samples.FirstStatement(Samples.Actual).Patch("StatementText=\"", "StatementText=\"SELECT DB_NAME() FROM fn_Secret(1) f CROSS APPLY fn_Hidden (2) "
                + "JOIN STRING_SPLIT(@s, ',') ON 1 IN (1) CROSS APPLY GENERATE_SERIES(1, 5); SELECT * FROM fn_Secret(3); INSERT INTO SalesOrderHeader (Id) VALUES (1); ");
            var anonymized = PlanParser.Parse(PlanAnonymizer.Anonymize(xml));
            var text = anonymized.Statements[0].StatementText;
            var orders = anonymized.AllOperators.Single(o => o.Lookup).Object.Table.Trim('[', ']');
            foreach (var word in new[] { "fn_Secret", "fn_Hidden", "SalesOrderHeader" }) Assert.IsFalse(text.Contains(word), word + " leaked: " + text);
            StringAssert.Matches(text, new Regex(@"^SELECT DB_NAME\(\) FROM Fn1\(1\) Col\d+ CROSS APPLY Fn2 \(2\) JOIN STRING_SPLIT\(@p4, '\?'\) ON 1 IN \(1\) "
                + @"CROSS APPLY GENERATE_SERIES\(1, 5\); SELECT \* FROM Fn1\(3\); INSERT INTO " + orders + @" \("));

            // Table function has an Object of its own in the plan: one name in both
            var called = Samples.FirstStatement(Samples.Actual).PatchRegex(@"Table=""\[SalesOrderHeader\]""", @"Table=""[fn_Orders]""").PatchRegex(@"Sales\.SalesOrderHeader", "Sales.fn_Orders(7)");
            anonymized = PlanParser.Parse(PlanAnonymizer.Anonymize(called));
            StringAssert.Contains(anonymized.Statements[0].StatementText, anonymized.AllOperators.Single(o => o.Lookup).Object.Table.Trim('[', ']') + "(7)");
        }

        // What only the text has: views, CTEs, aliases without AS, objects of DDL, literals in double quotes
        [DataTestMethod]
        [DataRow("SELECT Zx FROM dbo.vZview", "^SELECT Col\\d+ FROM dbo\\.Table\\d+;")]
        [DataRow("WITH Zcte AS (SELECT 1 Zx) SELECT Zx FROM Zcte", "^WITH (Table\\d+) AS \\(SELECT 1 (Col\\d+)\\) SELECT \\2 FROM \\1;")]
        [DataRow("SELECT Zt.*, Zt.Zx Zy FROM Zdb..Ztable Zt, Zother Zo", "^SELECT (a\\d+)\\.\\*, \\1\\.Col\\d+ Col\\d+ FROM Db\\d+\\.\\.Table\\d+ \\1, Table\\d+ a\\d+;")]
        [DataRow("SELECT Zn.Zc.value('.', 'int') FROM dbo.Zt CROSS APPLY Zdoc.nodes('/a') AS Zn(Zc)", "^SELECT (a\\d+)\\.(Col\\d+)\\.value\\('\\?', '\\?'\\) FROM dbo\\.Table\\d+ CROSS APPLY \\w+\\.nodes\\('\\?'\\) AS \\1\\(\\2\\);")]
        [DataRow("TRUNCATE TABLE dbo.Zlog", "^TRUNCATE TABLE dbo\\.Table\\d+;")]
        [DataRow("CREATE INDEX IX_Zx ON dbo.SalesOrderHeader (Zx)", "^CREATE INDEX Index\\d+ ON dbo\\.Table\\d+ \\(Col\\d+\\);")]
        [DataRow("SELECT 1 WHERE N'a' = \"Zed Smith's -- \" AND 1 = 1", "^SELECT 1 WHERE N'\\?' = \"[^\"' ]+\" AND 1 = 1;")]
        [DataRow("SELECT DATEADD(zd, 1, zd.Zx) FROM sys.objects zd WITH (NOLOCK) OPTION (HASH JOIN)", "^SELECT DATEADD\\(zd, 1, (a\\d+)\\.Col\\d+\\) FROM sys\\.objects \\1 WITH \\(NOLOCK\\) OPTION \\(HASH JOIN\\);")]
        public void Anonymize_NamesThePlanNeverHas(string sql, string expected)
        {
            var xml = Samples.FirstStatement(Samples.Actual).Patch("StatementText=\"", "StatementText=\"" + System.Security.SecurityElement.Escape(sql) + "; ");
            var text = PlanParser.Parse(PlanAnonymizer.Anonymize(xml)).Statements[0].StatementText;
            StringAssert.Matches(text, new Regex(expected));
            if (!sql.Contains("DATEADD")) Assert.IsFalse(Regex.IsMatch(text, @"\bv?(IX_)?Z", RegexOptions.IgnoreCase), text);
        }

        [TestMethod]
        public void Anonymize_ATextCutInsideABracketedName()
        {
            var xml = Samples.FirstStatement(Samples.Actual).PatchRegex("StatementText=\"[^\"]*\"", "StatementText=\"SELECT 1 AS [Zsecret colu\"");
            Assert.AreEqual("SELECT 1 AS [?", PlanParser.Parse(PlanAnonymizer.Anonymize(xml)).Statements[0].StatementText);
        }

        // A column that only starts like the optimizer's own (Expr1002) is the user's
        [TestMethod]
        public void Anonymize_NamesThatStartLikeTheOptimizers()
        {
            foreach (var name in new[] { "KeyAccount", "ActualSalary", "PartitionInfo", "ExprDate", "Key" })
            {
                var anonymized = PlanAnonymizer.Anonymize(Samples.FirstStatement(Samples.Actual).Patch("SubTotal", name));
                Assert.IsFalse(Regex.IsMatch(anonymized, "Column=\"" + name + "\"|\\b" + name + "\\b *[)=,]"), name + " leaked");
            }
            StringAssert.Matches(PlanAnonymizer.Anonymize(Samples.Text(Samples.Example02)), new Regex("Column=\"Expr\\d{4}\""));
        }

        #endregion

        #region Attributes and spellings

        [TestMethod]
        public void Anonymize_TheOtherAttributesWithNames()
        {
            var xml = Samples.FirstStatement(Samples.Actual).Patch("<StmtSimple ", "<StmtSimple PlanGuideDB=\"Zdb\" PlanGuideName=\"Zguide\" TemplatePlanGuideDB=\"Zdb\" TemplatePlanGuideName=\"Ztemplate\" "
                + "ParameterizedText=\"(@1 int)SELECT Zx FROM dbo.Zview WHERE Zx=@1\" QueryStoreStatementHintText=\"OPTION(TABLE HINT(Zview))\" ")
                .Patch("<QueryPlan ", "<CLRFunction Assembly=\"Zasm\" Class=\"Zns.Zclass\" Method=\"Zmethod\" /><CLRFunction Assembly=\"Microsoft.SqlServer.Types\" Method=\"STDistance\" />"
                + "<RemoteQuery RemoteSource=\"Zserver\" RemoteObject=\"&quot;Zdb&quot;.&quot;dbo&quot;.&quot;Zt&quot;\" RemoteQuery=\"SELECT &quot;Zx&quot; FROM &quot;Zdb&quot;.&quot;dbo&quot;.&quot;Zt&quot;\" />"
                + "<IndexScan SBSFileUrl=\"https://zstore/z\" /><QueryPlan ");
            var anonymized = PlanAnonymizer.Anonymize(xml);
            Assert.IsFalse(Regex.IsMatch(anonymized, @"\bZ\w+|zstore"), Regex.Match(anonymized, @".{0,40}(\bZ\w+|zstore).{0,40}").Value);
            StringAssert.Matches(anonymized, new Regex(@"ParameterizedText=""\(@1 int\)SELECT Col\d+ FROM dbo\.Table\d+ WHERE Col\d+=@1"""));
            StringAssert.Contains(anonymized, "Method=\"STDistance\"");
        }

        [TestMethod]
        public void Anonymize_OddSpellingsInTheSqlText()
        {
            var xml = Samples.FirstStatement(Samples.Actual);
            // Doubled ] inside brackets, a global temp table, a system function
            var odd = xml.Patch("StatementText=\"", "StatementText=\"SELECT [we]]ird], ##GlobalTemp.x, @@ROWCOUNT FROM ##GlobalTemp WHERE @@ROWCOUNT > 0; ");
            var oddText = PlanParser.Parse(PlanAnonymizer.Anonymize(odd)).Statements[0].StatementText;
            Assert.IsFalse(oddText.Contains("we]]ird"), "the bracketed name with a doubled ] is renamed: " + oddText);
            Assert.IsTrue(Regex.IsMatch(oddText, @"SELECT \[Col\d+\],"), oddText);
            Assert.IsFalse(oddText.Contains("GlobalTemp"), oddText);
            Assert.IsTrue(oddText.Contains("##Temp1.Col") && oddText.Contains("FROM ##Temp1"), "a global temp table keeps its ## prefix: " + oddText);
            Assert.AreEqual(2, Regex.Matches(oddText, "@@ROWCOUNT").Count, "@@ROWCOUNT is a system function, not a parameter: " + oddText);
        }

        #endregion

        #region Whole documents

        // Deep plan stays on one line: indented, Example_Deep's 15 MB was 28 times as long (one 1,603 deep, 37 MB, ran out of memory); an ordinary plan is still indented
        [TestMethod]
        public void Anonymize_DeepPlan_StaysOnOneLine()
        {
            var xml = Samples.Text(Samples.ExampleDeep);
            var anonymized = PlanAnonymizer.Anonymize(xml);
            Assert.IsTrue(anonymized.Length <= xml.Length, anonymized.Length + " chars of " + xml.Length);
            Assert.IsFalse(anonymized.Contains("DepthProbe"), "renamed");
            Assert.AreEqual(1003, PlanParser.Parse(anonymized).Statements[0].OperatorDepth);
            Assert.IsTrue(PlanAnonymizer.Anonymize(Samples.Text(Samples.Example01)).Contains("\n  <"), "indented");
        }

        [TestMethod]
        public void Anonymize_BadInput_IsAFormatException()
        {
            // Same contract as the parser's: empty or malformed text is a FormatException, never a crash
            Assert.ThrowsException<System.FormatException>(() => PlanAnonymizer.Anonymize("<ShowPlanXML><unclosed>"));
            Assert.ThrowsException<System.FormatException>(() => PlanAnonymizer.Anonymize((string)null));
            Assert.ThrowsException<System.FormatException>(() => PlanAnonymizer.Anonymize("   "));
            PlanAnonymizer.Anonymize((System.Xml.Linq.XDocument)null); // Nothing to do in the in-place overload: no exception
        }

        #endregion

        #region Qualified names and comments

        // Qualified name is several names: each part gets the stem of its kind, in the attribute and the statement text alike
        [TestMethod]
        public void Anonymize_SplitsQualifiedProcedureAndFunctionNames()
        {
            var xml = Samples.FirstStatement(Samples.Actual)
                .Patch("<QueryPlan ", "<StoredProc ProcName=\"dbo.usp_Report\" /><UserDefinedFunction FunctionName=\"[AdventureWorks2022].[dbo].[fn_Stock]\" /><QueryPlan ")
                .Patch("StatementText=\"", "StatementText=\"EXEC Sales.usp_Other; ");
            var anonymized = PlanAnonymizer.Anonymize(xml);
            foreach (var word in new[] { "usp_Report", "fn_Stock", "usp_Other", "Sales.", "AdventureWorks2022" })
                Assert.IsFalse(anonymized.Contains(word), word + " leaked");
            Assert.IsTrue(anonymized.Contains("ProcName=\"dbo.Proc1\""), "the schema is kept, the procedure gets the Proc stem");
            Assert.IsTrue(anonymized.Contains("FunctionName=\"[Db1].[dbo].[Fn1]\""), "the database part is the same Db1 as everywhere else, the function gets the Fn stem");
            Assert.IsTrue(anonymized.Contains("Database=\"[Db1]\""), "the Object elements agree on the database name");
            Assert.IsTrue(anonymized.Contains("FunctionName=\"isnull\""), "intrinsic function names are still not identifiers");
            // EXEC target in the text: only the last part is a procedure, the one before it a schema
            var text = PlanParser.Parse(anonymized).Statements[0].StatementText;
            Assert.IsTrue(text.StartsWith("EXEC Schema1.Proc2;"), text);
            Assert.IsTrue(anonymized.StartsWith("<ShowPlanXML "), "no declaration where the plan had none");
            Assert.IsTrue(PlanAnonymizer.Anonymize(Samples.Text(Samples.Example01)).StartsWith("<?xml version=\"1.0\" encoding=\"utf-8\"?>"), "the declaration is written as it was read");
        }

        // Comments are free text: all they say goes, and an apostrophe inside one opens no string literal
        [TestMethod]
        public void Anonymize_EmptiesComments()
        {
            var xml = Samples.FirstStatement(Samples.Actual)
                .Patch("StatementText=\"", "StatementText=\"-- owner John Smith, it's urgent&#xD;&#xA;/* acme /* nested */ merger 4111111111111111 */ SELECT 'secret'; ");
            var anonymized = PlanAnonymizer.Anonymize(xml);
            foreach (var word in new[] { "John", "urgent", "acme", "nested", "merger", "4111111111111111", "secret" })
                Assert.IsFalse(anonymized.Contains(word), word + " leaked");
            var text = PlanParser.Parse(anonymized).Statements[0].StatementText;
            Assert.IsTrue(text.StartsWith("-- ?\r\n/* ? */ "), text);
            Assert.IsTrue(text.Contains("'?'"), "the literals after the comments are still masked: " + text);
        }

        #endregion
    }
}
