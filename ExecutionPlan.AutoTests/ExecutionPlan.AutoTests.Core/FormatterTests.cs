using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ExecutionPlan.Core.Text;

namespace ExecutionPlan.Tests
{
    // SqlFormatter: the house style of Query_01.sql and Query_02.sql, constructs that used to break, every truncated text a plan can carry
    [TestClass]
    public class FormatterTests
    {
        #region Helpers

        private static string Squash(string s) => new string(s.Where(c => !char.IsWhiteSpace(c)).ToArray()).ToUpperInvariant();

        // Formatted text holds every expected piece and the same text
        private static void Has(string sql, params string[] expected)
        {
            var f = SqlFormatter.Format(sql);
            foreach (var e in expected) Assert.IsTrue(f.Contains(e), "expected [" + e + "] in:\r\n" + f);
            Assert.AreEqual(Squash(sql), Squash(f), "text preserved: " + sql);
        }

        // Formatted text is the expected one, the same text, and formatting it again changes nothing
        private static void Same(string sql, string expected)
        {
            var f = SqlFormatter.Format(sql);
            Assert.AreEqual(expected, f, "formatting: " + sql);
            Assert.AreEqual(f, SqlFormatter.Format(f), "idempotent: " + sql);
            Assert.AreEqual(Squash(sql), Squash(f), "text preserved: " + sql);
        }

        #endregion

        #region Predicates and statements

        [TestMethod]
        public void Predicate_OneConditionPerLine_ByPrecedence()
        {
            // sys.syscolpars filter of a system view: top-level ANDs at the margin, OR alternatives of a group one
            // level in, their AND terms one level under each
            var predicate = "[mssqlsystemresource].[sys].[syscolpars].[number]=(0) AND ([mssqlsystemresource].[sys].[syscolpars].[status]&(4096))=(4096) AND (serverproperty('EngineEdition')<>(8) AND serverproperty('EngineEdition')<>(5) OR serverproperty('EngineEdition')=(5) AND ([mssqlsystemresource].[sys].[syscolpars].[status]&(134217728))<>(0) OR serverproperty('EngineEdition')=(8) AND ([mssqlsystemresource].[sys].[syscolpars].[status]&(-2147483648))<>(0))";
            var lines = PredicateFormatter.Lines(predicate);
            CollectionAssert.AreEqual(new[]
            {
                "[mssqlsystemresource].[sys].[syscolpars].[number]=(0)",
                "AND ([mssqlsystemresource].[sys].[syscolpars].[status]&(4096))=(4096)",
                "AND (",
                "    serverproperty('EngineEdition')<>(8)",
                "        AND serverproperty('EngineEdition')<>(5)",
                "    OR serverproperty('EngineEdition')=(5)",
                "        AND ([mssqlsystemresource].[sys].[syscolpars].[status]&(134217728))<>(0)",
                "    OR serverproperty('EngineEdition')=(8)",
                "        AND ([mssqlsystemresource].[sys].[syscolpars].[status]&(-2147483648))<>(0)",
                ")"
            }, lines.ToList(), string.Join("\r\n", lines));
            Assert.AreEqual(Squash(string.Join("", lines)), Squash(predicate), "only whitespace changed");

            // Plain AND chain stays flat; AND / OR inside a string, a name or CASE is no split; NOT ( ... ) opens a group
            CollectionAssert.AreEqual(new[] { "[t].[a]=(1)", "AND [t].[b]=(2)", "AND [t].[c] IS NOT NULL" }, PredicateFormatter.Lines("[t].[a]=(1) AND [t].[b]=(2) AND [t].[c] IS NOT NULL").ToList());
            CollectionAssert.AreEqual(new[] { "[t].[name]='a and b or c'", "AND [t].[Brand OR Model]=(1)" }, PredicateFormatter.Lines("[t].[name]='a and b or c' AND [t].[Brand OR Model]=(1)").ToList());
            CollectionAssert.AreEqual(new[] { "[t].[x] BETWEEN (1) AND (5)", "AND NOT (", "    [t].[a]=(1)", "    OR [t].[b]=(2)", ")" }, PredicateFormatter.Lines("[t].[x] BETWEEN (1) AND (5) AND NOT ([t].[a]=(1) OR [t].[b]=(2))").ToList());
            CollectionAssert.AreEqual(new[] { "[t].[a]=(1)", "OR [t].[b]=(2)" }, PredicateFormatter.Lines("([t].[a]=(1) OR [t].[b]=(2))").ToList(), "outer parentheses around the whole predicate say nothing");
            CollectionAssert.AreEqual(new[] { "CASE WHEN [t].[a]=(1) AND [t].[b]=(2) THEN (1) ELSE (0) END=(1)" }, PredicateFormatter.Lines("CASE WHEN [t].[a]=(1) AND [t].[b]=(2) THEN (1) ELSE (0) END=(1)").ToList(), "AND inside CASE is not a split");
            Assert.AreEqual(0, PredicateFormatter.Lines("  ").Count);
            Assert.AreEqual(0, PredicateFormatter.Lines(null).Count);

            // One object in the condition: the path in front of every column goes, an alias stays
            Assert.AreEqual("[tle].[LastModifiedDate]>=[@FromDate]", PredicateFormatter.ShortenObjectPaths("[DB].[dbo].[tblTopLevelEvents].[LastModifiedDate] as [tle].[LastModifiedDate]>=[@FromDate]"));
            Assert.AreEqual("[a1].[id]=[b1].[id] AND [Expr1010]=[b1].[time]", PredicateFormatter.ShortenObjectPaths("[res_test].[dbo].[tab1].[id] as [a1].[id]=[res_test].[dbo].[tab1].[id] as [b1].[id] AND [Expr1010]=[res_test].[dbo].[tab1].[time] as [b1].[time]"), "a self-join: one table, two aliases");
            Assert.AreEqual("[ID] = [market].[ID]", PredicateFormatter.ShortenObjectPaths("[DB].[dbo].[tblQAEvents].[ID] = [DB].[dbo].[tblQAEvents].[ID] as [market].[ID]"), "one object, no alias: the column alone");
            Assert.AreEqual("[id]<(32767) AND [name]<>N'tempdb'", PredicateFormatter.ShortenObjectPaths("[master].[sys].[sysdbreg].[id]<(32767) AND [master].[sys].[sysdbreg].[name]<>N'tempdb'"));
            // Two tables of one database and schema: the tables stay, the database and schema go, the alias part is kept as written
            Assert.AreEqual("[tblEventTypes].[ID] = [tblQAEvents].[QATypeID] as [market].[QATypeID]",
                PredicateFormatter.ShortenObjectPaths("[DB].[dbo].[tblEventTypes].[ID] = [DB].[dbo].[tblQAEvents].[QATypeID] as [market].[QATypeID]"));
            // Two databases or schemas: the text stays as written, the paths tell the objects apart
            var twoDatabases = "[DB].[dbo].[tblEventTypes].[ID] = [DB_2].[dbo].[tblEventTypes].[ID] as [market].[ID]";
            Assert.AreEqual(twoDatabases, PredicateFormatter.ShortenObjectPaths(twoDatabases));
            var twoSchemas = "[db].[dbo].[t].[ID] = [db].[sales].[t].[ID]";
            Assert.AreEqual(twoSchemas, PredicateFormatter.ShortenObjectPaths(twoSchemas));
            Assert.AreEqual("[Expr1130]=(1)", PredicateFormatter.ShortenObjectPaths("[Expr1130]=(1)"), "nothing qualified: unchanged");
            Assert.IsNull(PredicateFormatter.ShortenObjectPaths(null));
            // Tooltip has the short form
            var filter = Samples.Plan(Samples.Example01).AllOperators.First(o => o.Predicate != null && o.Predicate.Contains("as [tle].[LastModifiedDate]"));
            CollectionAssert.AreEqual(new[] { "[tle].[LastModifiedDate]>=[@FromDate]" }, Samples.TipLines(ExecutionPlan.Core.Diagram.DiagramData.Tooltip(filter), "Predicate").ToList(), "node " + filter.NodeId);

            // Tooltip has the lines: a real predicate with AND / OR arrives split
            var op = Samples.Plan(Samples.Example02).AllOperators.First(o => !string.IsNullOrEmpty(o.Predicate) && Regex.IsMatch(o.Predicate, @"\s(AND|OR)\s"));
            var second = PredicateFormatter.Lines(PredicateFormatter.ShortenObjectPaths(op.Predicate))[1]; // The tooltip's text: one object, paths cut
            Assert.IsTrue(second.StartsWith("AND ") || second.StartsWith("OR ") || second.StartsWith("    "), second);
            Assert.IsTrue(Samples.TipLines(ExecutionPlan.Core.Diagram.DiagramData.Tooltip(op), "Predicate").Contains(second), second);

            // Seek predicates alike: a key set of two columns is two lines, the second opening with AND
            var seek = Samples.Plan(Samples.Example02).AllOperators.First(o => o.SeekPredicateLines.Count == 1 && o.SeekPredicateLines[0].Contains(" AND "));
            var shortenedSeek = PredicateFormatter.ShortenObjectPaths(seek.SeekPredicateLines[0]); // The tooltip's text: shared paths cut
            var firstTerm = shortenedSeek.Substring(0, shortenedSeek.IndexOf(" AND ", StringComparison.Ordinal));
            var seekLines = Samples.TipLines(ExecutionPlan.Core.Diagram.DiagramData.Tooltip(seek), "Seek Predicates");
            Assert.IsTrue(seekLines[0] == firstTerm && seekLines[1].StartsWith("AND "), "node " + seek.NodeId + ": " + firstTerm + " -> " + string.Join(" | ", seekLines));
            // Several key sets (a seek on an IN list) are alternatives: each further set opens with OR, its AND terms
            // one step under it
            var twoSets = ExecutionPlan.Core.PlanParser.Parse(Regex.Replace(Samples.Text(Samples.Actual), @"(<SeekKeys>[\s\S]*?</SeekKeys>)", "$1$1")).AllOperators.First(o => o.SeekPredicateLines.Count == 2);
            var setLines = PredicateFormatter.Lines(PredicateFormatter.ShortenObjectPaths(twoSets.SeekPredicateLines[1])); // The tooltip's text: one object, paths cut
            var expectedTail = new[] { "OR " + setLines[0] }.Concat(setLines.Skip(1).Select(l => "    " + l)).ToList();
            var twoLines = Samples.TipLines(ExecutionPlan.Core.Diagram.DiagramData.Tooltip(twoSets), "Seek Predicates").ToList();
            CollectionAssert.AreEqual(expectedTail, twoLines.Skip(twoLines.Count - expectedTail.Count).ToList(), "the last key set: " + string.Join(" | ", twoLines));
        }

        // Reference scripts are the house style: formatted, each comes out as it is
        [DataTestMethod]
        [DataRow("Query_01.sql")]
        [DataRow("Query_02.sql")]
        public void HouseStyle_OfTheReferenceScripts(string sample)
        {
            var text = Samples.Text(sample).Replace("\r\n", "\n").TrimEnd();
            var f = SqlFormatter.Format(text);
            Assert.AreEqual(text, f.Replace("\r\n", "\n"), "the script in its own style");
            Assert.AreEqual(f, SqlFormatter.Format(f), "formatting formatted text changes nothing");
            Assert.AreEqual(Squash(text), Squash(SqlFormatter.Format(Regex.Replace(text, "[ ]{2,}", " "))), "only whitespace and case changed");
        }

        [TestMethod]
        public void Conditions_FollowThePredicateLayout()
        {
            // Rules of the tooltip's predicates: AND / OR open their lines, the AND terms of an OR alternative one step
            // under its first term, a group with AND / OR (NOT too) opened; inside a group OR has a line of its own,
            // the alternatives one step in
            Same("select 1 from t where a = 1 and b = 2 or c = 3 and d = 4",
                "SELECT 1\r\nFROM t\r\nWHERE a = 1\r\n        AND b = 2\r\n    OR c = 3\r\n        AND d = 4");
            Same("select 1 from t where not (a = 1 or b = 2) and c = 3 and x between 1 and 5",
                "SELECT 1\r\nFROM t\r\nWHERE NOT (\r\n            a = 1\r\n        OR\r\n            b = 2\r\n    )\r\n    AND c = 3\r\n    AND x BETWEEN 1 AND 5");
            // Group without AND / OR inside stays inline
            Same("select 1 from t where (a = 1) and isnull(b, 0) in (1, 2)", "SELECT 1\r\nFROM t\r\nWHERE (a = 1)\r\n    AND ISNULL(b, 0) IN (1, 2)");
            // ON and HAVING alike, further conditions of an ON right-aligned under it; a single condition stays on the JOIN line
            Same("select 1 from a join b on b.id = a.id and (b.x = 1 or b.y = 2) join c on c.id = a.id group by a.id having count(*) > 1 or sum(a.v) > 10",
                "SELECT 1\r\nFROM a\r\nJOIN b ON b.id = a.id\r\n      AND (\r\n              b.x = 1\r\n          OR\r\n              b.y = 2\r\n      )\r\nJOIN c ON c.id = a.id\r\nGROUP BY a.id\r\nHAVING COUNT(*) > 1\r\n    OR SUM(a.v) > 10");
            // Aliases of the FROM / JOIN block stay aligned by the first line of a JOIN whose ON continues, its AND with the ON
            Same("select 1 from dbo.Orders as o join dbo.Lines as l on l.OrderId = o.Id and l.Deleted = 0 join dbo.Products as p on p.Id = l.ProductId",
                "SELECT 1\r\nFROM dbo.Orders   AS o\r\nJOIN dbo.Lines    AS l ON l.OrderId = o.Id\r\n                      AND l.Deleted = 0\r\nJOIN dbo.Products AS p ON p.Id = l.ProductId");
            var mixed = "select 1 from a join b on b.id = a.id and (b.x = 1 or b.y = 2) where not (a.x = 1 or a.y = 2) and a.z = 3";
            Same(mixed, SqlFormatter.Format(mixed));
        }

        [TestMethod]
        public void Constructs_ThatUsedToBreak()
        {
            Has("set @total += @x set @y -= 1 select 1e-5 x, 2.5E+3 y, 0x1F z, .5 w where a <> b and c != d and e >= 1e5", "@total += @x", "@y -= 1", "1e-5 x", "2.5E+3 y", "0x1F z", ".5 w", "a <> b", "c != d", "e >= 1e5");
            Has("select * from t where name = n'abc' or x = N'd''e'", "= n'abc'", "= N'd''e'");
            Has("if @x = 1 -- check\r\nbegin\r\n  select 1\r\nend", "IF @x = 1 -- check\r\nBEGIN\r\n    SELECT 1\r\nEND");
            Has("begin tran\r\nupdate t set a = 1\r\ncommit", "BEGIN TRAN\r\n\r\nUPDATE t\r\nSET a = 1\r\n\r\nCOMMIT");
            Has("if 1 = 1 begin try select 1 end try begin catch throw end catch", "IF 1 = 1 BEGIN TRY\r\n    SELECT 1\r\nEND TRY\r\nBEGIN CATCH\r\n    THROW\r\nEND CATCH");
            Has("if @x = 1 select 1 else select 2", "IF @x = 1\r\n    SELECT 1\r\nELSE\r\n    SELECT 2");
            Has("select a from t order by a offset 10 rows fetch next 5 rows only", "ORDER BY a OFFSET 10 ROWS FETCH NEXT 5 ROWS ONLY");
            Has("select top 10 with ties a, b from t order by a", "SELECT TOP 10 WITH TIES a\r\n                      , b");
            Has("select string_agg(x, ',') within group (order by x) from t", "STRING_AGG(x, ',') WITHIN GROUP (ORDER BY x)");
            Has("exec dbo.p @x output, @y = 1", "EXEC dbo.p @x OUTPUT, @y = 1");
            Has("merge t using s on s.id = t.id when matched then update set t.a = s.a when not matched then insert (id, a) values (s.id, s.a);", "USING s ON s.id = t.id\r\nWHEN MATCHED THEN\r\n    UPDATE SET t.a = s.a\r\nWHEN NOT MATCHED THEN\r\n    INSERT (id, a)\r\n    VALUES (s.id, s.a);");
            Has("fetch next from cur into @db", "FETCH NEXT FROM cur INTO @db");
            Has("with cte (a, b) as (select 1, 2) select c.status, c.Row, [x] as Key, c.date, level from cte c join dbo.MyFunc(1) f on f.a = c.a where c.status = 'x' and dbo.GetValue(c.a) > 0",
                "WITH cte (a, b) AS (", "c.status", "c.Row", "[x] AS Key", "c.date", ", level", "dbo.MyFunc(1)", "dbo.GetValue(c.a)"); // Only syntax changes case
            Has("declare @d date, @s nvarchar(50) select cast(x as int), max(y), convert(datetime, z) from t", "DECLARE @d DATE", "@s NVARCHAR(50)", "CAST(x AS INT)", "MAX(y)", "CONVERT(DATETIME, z)");
            Has("select sum(x) over (order by d rows between unbounded preceding and current row) from t", "ROWS BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW");
            Has("select case when a = 1 then 1 end as flag, case when bb = 2 then 1 end as other, c as third from t", "CASE WHEN a = 1 THEN 1 END  AS flag\r\n     , CASE WHEN bb = 2 THEN 1 END AS other"); // Aliases aligned, "=" inside CASE not padded
            Has("update t set a = case when x = 1 then 'one' else 'other' end, bbb = 2 where id = 1", "SET a   = CASE WHEN x = 1 THEN 'one' ELSE 'other' END\r\n  , bbb = 2");
            Has("select a -- the a column\n, b /* both */ from t", "-- the a column", "/* both */");
            var longCase = SqlFormatter.Format("select case when t.status = 1 and t.type in (1,2,3) then 'active customer with orders' when t.status = 2 then 'blocked by the risk department' else 'unknown status, check the source' end as StatusText, t.id from t");
            Assert.IsTrue(longCase.Contains("CASE\r\n") && longCase.Contains("\r\n           WHEN t.status = 1") && longCase.Contains("\r\n       END AS StatusText"), "a CASE longer than 80 characters is expanded:\r\n" + longCase);
            Assert.IsTrue(SqlFormatter.Format("select sum(case when a = 1 then 1 else 0 end) x from t").Contains("SUM(CASE WHEN a = 1 THEN 1 ELSE 0 END) x"), "a short one stays inline");
        }

        [TestMethod]
        public void LineComments_EndTheirLine_GroupClauses_SourceNeighbours_ClauseWordsInsideStatements()
        {
            // Clause may open with a group: "(SELECT ...) UNION ALL (SELECT ...)" used to drop the first one
            Same("(select 1 from a) union all (select 2 from b)", "(SELECT 1 FROM a)\r\nUNION ALL (SELECT 2 FROM b)");

            // Line comment ends its line wherever it is: a ")", the "," of a FROM list or the "(" of a CTE body after
            // it starts a new line instead of vanishing into it; one that ends the text leaves no dangling break
            Same("select f(a -- c\r\n) from t", "SELECT f(a -- c\r\n       )\r\nFROM t");
            Same("select 1 from a -- note\r\n, b where 1 = 1", "SELECT 1\r\nFROM a -- note\r\n, b\r\nWHERE 1 = 1");
            Same("with x as -- c\r\n(select 1 as v) select v from x", "WITH x AS -- c\r\n(\r\n    SELECT 1 AS v\r\n)\r\nSELECT v\r\nFROM x");
            Same("select 1 from (select 1 as v) as s -- src\r\njoin b on b.v = s.v", "SELECT 1\r\nFROM (SELECT 1 AS v) AS s -- src\r\nJOIN b ON b.v = s.v");
            Same("select 1 from t where a = 1 -- first\r\n and b = 2", "SELECT 1\r\nFROM t\r\nWHERE a = 1 -- first\r\n    AND b = 2");
            Same("select a -- the rest", "SELECT a -- the rest");
            Assert.IsFalse(SqlFormatter.Format("select case when a = 1 then 1 -- one\r\n when b = 2 then 'blocked by the risk department' else 'unknown status, check the source and the sink' end as x from t").Contains("\r\n\r\n"), "no blank line after a commented WHEN of an expanded CASE");

            // FROM / JOIN rendered with the neighbours: the unary sign, a built-in table function, the type argument of CONVERT in an ON
            Same("select 1 from a join b on b.x = -1", "SELECT 1\r\nFROM a\r\nJOIN b ON b.x = -1");
            Same("select s.value from string_split('a,b', ',') as s", "SELECT s.value\r\nFROM STRING_SPLIT('a,b', ',') AS s");
            Same("select 1 from a join b on b.d = convert(datetime, a.s)", "SELECT 1\r\nFROM a\r\nJOIN b ON b.d = CONVERT(DATETIME, a.s)");
            Same("select 1 from a join b on b.x = -1 and b.y = +2 join c on c.d = convert(datetime, a.s)", "SELECT 1\r\nFROM a\r\nJOIN b ON b.x = -1\r\n      AND b.y = +2\r\nJOIN c ON c.d = CONVERT(DATETIME, a.s)");
            // Alias spelled as a type name is still an alias in FROM / JOIN; a CAST inside the ON keeps its type
            Same("select 1 from t as date join [dbo].[u] time on time.x = cast(date.x as int)", "SELECT 1\r\nFROM t AS date\r\nJOIN [dbo].[u] time ON time.x = CAST(date.x AS INT)");

            // ALTER after OR, WITH before ROLLUP / CUBE / RECOMPILE / SCHEMABINDING stay inside their statement
            Same("create or alter procedure dbo.p as select 1", "CREATE OR ALTER PROCEDURE dbo.p AS\r\n\r\nSELECT 1");
            Same("select a, count(*) from t group by a with rollup", "SELECT a\r\n     , COUNT(*)\r\nFROM t\r\nGROUP BY a WITH ROLLUP");
            Same("select a from t group by a with cube", "SELECT a\r\nFROM t\r\nGROUP BY a WITH CUBE");
            Same("create procedure dbo.p with recompile as select 1", "CREATE PROCEDURE dbo.p WITH RECOMPILE AS\r\n\r\nSELECT 1");
            var view = SqlFormatter.Format("create view dbo.v with schemabinding as select 1 as a");
            Assert.IsTrue(view.StartsWith("CREATE VIEW dbo.v WITH ", StringComparison.Ordinal) && !view.Contains("\r\nWITH"), "WITH SCHEMABINDING opens no CTE: " + view);
        }

        #endregion

        #region Lexer and limits

        [TestMethod]
        public void Lexer_NestedComments_EscapedBrackets_TypeAndCheckCase()
        {
            // T-SQL nests block comments: the inner */ does not end the outer one
            Has("select 1 /* outer /* inner */ tail */ from t", "/* outer /* inner */ tail */", "\r\nFROM t");
            // ]] is an escaped bracket inside a name, not its end
            Assert.AreEqual("SELECT [a]]b]\r\nFROM t", SqlFormatter.Format("select [a]]b] from t"));
            Has("select t.[a]]b], [x]]y] as z from t where t.[a]]b] = 1", "t.[a]]b]", "[x]]y] AS z", "WHERE t.[a]]b] = 1");
            // MAX in a type's parentheses, CHECK before its condition or after WITH / CONSTRAINT
            Has("declare @s nvarchar(max), @b varbinary(max)", "DECLARE @s NVARCHAR(MAX)", "@b VARBINARY(MAX)");
            Has("alter table t with check add constraint ck check (a > 0)", "ALTER TABLE t WITH CHECK ADD CONSTRAINT ck CHECK (a > 0)"); // WITH CHECK is not a CTE
            Has("create index ix on t (a) include (b)", "CREATE INDEX ix ON t (a) INCLUDE (b)");
            Has("select max(x), min(y) from t", "MAX(x)", "MIN(y)");
            // Type after a bare column name in CREATE TABLE and DECLARE @t TABLE
            Has("create table #t (a int, b nvarchar(max) null, c datetime check (c > 0))", "a INT", "b NVARCHAR(MAX) NULL", "c DATETIME      CHECK (c > 0)");
            Has("declare @t table (id int, name nvarchar(10))", "DECLARE @t TABLE\r\n(\r\n      id   INT\r\n    , name NVARCHAR(10)\r\n)");
            Assert.IsTrue(SqlFormatter.Format("select a int from t").Contains("a int"), "outside a column definition a bare word before INT is not a column name");
        }

        [TestMethod]
        public void TruncatedText_FormatsWithoutLoss_AndOpenConstructsStayOpen()
        {
            // Shapes a cut leaves behind
            Assert.AreEqual("", SqlFormatter.Format(""));
            Assert.AreEqual("   ", SqlFormatter.Format("   "));
            Assert.AreEqual("SELECT a\r\nFROM t\r\nWHERE x = 'abc", SqlFormatter.Format("select a from t where x = 'abc"), "unclosed literal");
            Assert.AreEqual("SELECT a -- the rest", SqlFormatter.Format("select a -- the rest"));
            Assert.AreEqual("SELECT a /* cut", SqlFormatter.Format("select a /* cut"), "unclosed block comment");
            Assert.AreEqual("SELECT [long name", SqlFormatter.Format("select [long name"), "unclosed bracket");
            var block = SqlFormatter.Format("create table #t (a int, b");
            Assert.IsTrue(block.EndsWith(", b") && !block.Contains(")"), "no ) invented for an open column block: " + block);
            Assert.IsTrue(SqlFormatter.Format("insert into #t (a, b,").TrimEnd().EndsWith(","), "a trailing comma survives");
            Assert.IsFalse(SqlFormatter.Format("with x as (select 1 from t where a =").Contains(")"), "open CTE body");
            Assert.AreEqual("WITH", SqlFormatter.Format("with"));
            Assert.IsFalse(SqlFormatter.Format("select * from (select a, b, c, d, e, f, g, h, i, j, k, l, m, n, o, p, q, r, s, t, u, v, w, x, y, z from source_table where a = 1 and b = 2").Contains(")"), "open subquery source");
            Assert.IsTrue(SqlFormatter.Format("select 1) from t").Contains("1)"), "an unmatched ) is kept");

            // About 300 prefixes of each reference script and of each statement text in the sample plans
            var texts = new HashSet<string>(StringComparer.Ordinal) { Samples.Text("Query_01.sql"), Samples.Text("Query_02.sql") };
            texts.UnionWith(Samples.PlanFiles.SelectMany(n => Samples.Plan(n).Statements).Select(s => s.StatementText).Where(s => s != null));
            Assert.IsTrue(texts.Count >= 10, "distinct statement texts found: " + texts.Count);
            var cuts = 0;
            foreach (var text in texts)
            {
                var step = Math.Max(1, text.Length / 300);
                for (var len = 1; len <= text.Length; len += step)
                {
                    var cut = text.Substring(0, len);
                    cuts++;
                    string f;
                    try { f = SqlFormatter.Format(cut); }
                    catch (Exception ex) { throw new AssertFailedException("throws " + ex.GetType().Name + " at length " + len + ": ..." + cut.Substring(Math.Max(0, len - 80)), ex); }
                    Assert.AreEqual(Squash(cut), Squash(f), "text changed at length " + len + ": ..." + cut.Substring(Math.Max(0, len - 80)));
                    Assert.IsTrue(f.Length <= cut.Length * 4 + 200, "output blew up at length " + len + ": " + f.Length + " chars from " + cut.Length);
                }
            }
            Assert.IsTrue(cuts > 1000, "cuts tried: " + cuts);
        }

        // Nesting only a generated query has stays as it is: the layout recurses per level, 3000 levels ended the process
        [TestMethod]
        public void Format_DeepNesting_DoesNotOverflowTheStack()
        {
            var parens = "SELECT * FROM t WHERE " + string.Concat(Enumerable.Repeat("(a = 1 OR ", 5000)) + "1 = 1" + new string(')', 5000);
            Assert.AreEqual(parens, SqlFormatter.Format(parens));
            var cases = "SELECT " + string.Concat(Enumerable.Repeat("CASE WHEN a = 1 THEN ", 5000)) + "1" + string.Concat(Enumerable.Repeat(" END", 5000));
            Assert.AreEqual(cases, SqlFormatter.Format(cases));
            var predicate = string.Concat(Enumerable.Repeat("[t].[a]=(1) OR ([t].[b]=(2) AND ", 5000)) + "[t].[c]=(3)" + new string(')', 5000);
            var lines = PredicateFormatter.Lines(predicate);
            Assert.AreEqual(Squash(predicate), Squash(string.Join("", lines)), "only whitespace changed");
            Assert.IsTrue(lines.Count < 1000, "the levels past the limit are one line: " + lines.Count);
        }

        #endregion
    }
}
