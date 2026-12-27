using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ExecutionPlan.Core;
using ExecutionPlan.Core.Analysis;

namespace ExecutionPlan.Tests
{
    // QueryTextAnchor: where an operator shows in its statement's text
    [TestClass]
    public class AnalysisTests
    {
        #region Tables and columns

        private static string Piece(string text, TextAnchor a) => System.Text.RegularExpressions.Regex.Replace(text.Substring(a.Start, a.Length), @"\s+", " ");

        [TestMethod]
        public void Anchors_TableReferencesAndConditions()
        {
            var st = Samples.Plan(Samples.Example01).Statements[0];
            var text = st.StatementText;

            // Seek with an alias: the table reference with that alias, here twice (the subquery and the EXISTS)
            var market = st.Operators.Single(o => o.NodeId == 27);
            var a27 = QueryTextAnchor.Find(market, text);
            var refs27 = a27.Where(a => a.Kind == AnchorKind.TableReference).ToList();
            Assert.AreEqual(2, refs27.Count, string.Join(" | ", a27.Select(a => Piece(text, a))));
            Assert.IsTrue(refs27.All(a => a.Exact && Piece(text, a) == "dbo.tblQAEvents AS market"), string.Join(" | ", refs27.Select(a => Piece(text, a))));

            // Seek with a predicate: also the condition on its column, found as alias.column
            var et = st.Operators.Single(o => o.NodeId == 33);
            var a33 = QueryTextAnchor.Find(et, text);
            Assert.IsTrue(a33.Any(a => a.Kind == AnchorKind.TableReference && a.Exact && Piece(text, a) == "dbo.tblEventTypes AS et"), string.Join(" | ", a33.Select(a => Piece(text, a))));
            Assert.IsTrue(a33.Any(a => a.Kind == AnchorKind.Condition && a.Exact && Piece(text, a) == "et.IsPredictionsMarketType = 1"), string.Join(" | ", a33.Select(a => Piece(text, a))));
            Assert.IsFalse(a33.Any(a => a.Kind == AnchorKind.Condition && Piece(text, a).Contains("TopLevelEventID")), "conditions on other columns are not the seek's");

            // Scan of the outer table: FROM dbo.tblTopLevelEvents AS tle
            var tle = st.Operators.Single(o => o.NodeId == 3);
            var a3 = QueryTextAnchor.Find(tle, text);
            Assert.IsTrue(a3.Any(a => a.Kind == AnchorKind.TableReference && a.Exact && Piece(text, a).StartsWith("dbo.tblTopLevelEvents AS tle")), string.Join(" | ", a3.Select(a => Piece(text, a))));

            // Nested loops join: the conditions that use its outer reference, tle.ID
            var join = st.Operators.Single(o => o.NodeId == 1);
            var a1 = QueryTextAnchor.Find(join, text);
            Assert.IsTrue(a1.Count > 0 && a1.All(a => a.Kind == AnchorKind.Condition && Piece(text, a).Contains("tle.ID")), string.Join(" | ", a1.Select(a => Piece(text, a))));
        }

        [TestMethod]
        public void Anchors_ColumnsALookupFetches()
        {
            var st = Samples.Plan(Samples.Example01).Statements[0];
            var text = st.StatementText;
            // Key lookup: its table reference and every place the text names the columns it fetches (market.QATypeID,
            // market.IsOpen), qualified by the alias; the conditions on them are not the lookup's
            var lookup = st.Operators.Single(o => o.NodeId == 13);
            Assert.IsTrue(lookup.Lookup, "node 13 is the key lookup");
            var a13 = QueryTextAnchor.Find(lookup, text);
            var cols13 = a13.Where(a => a.Kind == AnchorKind.Column).Select(a => Piece(text, a)).ToList();
            CollectionAssert.AreEquivalent(new[] { "market.QATypeID", "market.IsOpen", "market.QATypeID", "market.IsOpen" }, cols13, string.Join(" | ", cols13));
            Assert.IsTrue(a13.Where(a => a.Kind == AnchorKind.Column).All(a => a.Exact));
            Assert.IsTrue(a13.Any(a => a.Kind == AnchorKind.TableReference && Piece(text, a) == "dbo.tblQAEvents AS market"), string.Join(" | ", a13.Select(a => Piece(text, a))));
            Assert.IsFalse(a13.Any(a => a.Kind == AnchorKind.Condition), "the lookup has no predicate of its own");

            // Without an alias: the table-qualified spelling is exact, a bare column plausible; SELECT * stands for the
            // columns when none is spelled out (the lookup fetches OrderDate, SubTotal, TaxAmt and Freight)
            var orders = Unaliased(p => p.AllOperators.Single(o => o.Lookup));
            var all = "SELECT * FROM Sales.SalesOrderHeader WHERE SalesPersonID = 274";
            var star = QueryTextAnchor.Find(orders, all).Where(a => a.Kind == AnchorKind.Column).ToList();
            Assert.AreEqual(1, star.Count, string.Join(" | ", star.Select(a => Piece(all, a))));
            Assert.IsTrue(Piece(all, star[0]) == "*" && !star[0].Exact);
            var spelled = "SELECT SalesOrderHeader.OrderDate, SubTotal, s.Freight, COUNT(*) FROM Sales.SalesOrderHeader WHERE TaxAmt > 1 AND Freight IS NOT NULL";
            var colsSpelled = QueryTextAnchor.Find(orders, spelled).Where(a => a.Kind == AnchorKind.Column).Select(a => Piece(spelled, a) + (a.Exact ? "" : "?")).ToList();
            CollectionAssert.AreEquivalent(new[] { "SalesOrderHeader.OrderDate", "SubTotal?", "TaxAmt?", "Freight?" }, colsSpelled, string.Join(" | ", colsSpelled)); // s.Freight is another table's; COUNT(*) is not the star of SELECT *
        }

        // A column that only starts like the optimizer's own (Expr1002) is marked as any other
        [TestMethod]
        public void Anchors_ColumnsThatStartLikeTheOptimizers()
        {
            foreach (var name in new[] { "ExprDate", "ExpressionId", "ChkAmount", "BmkCode", "IsBaseRowFlag" })
            {
                var lookup = PlanParser.Parse(Samples.Text(Samples.Actual).Patch("SubTotal", name)).AllOperators.Single(o => o.Lookup);
                CollectionAssert.AreEqual(new[] { "h." + name }, Pieces(lookup, "SELECT h." + name + " FROM Sales.SalesOrderHeader AS h", AnchorKind.Column), name);
            }
        }

        #endregion

        #region Index hints and other texts

        [TestMethod]
        public void Anchors_IndexHints()
        {
            var st = Samples.Plan(Samples.Example01).Statements[0];
            var text = st.StatementText;
            var lookup = st.Operators.Single(o => o.NodeId == 13);
            // Index hint naming the operator's index, in both subqueries on market
            var hinted = st.Operators.First(o => o.Object?.Index != null && o.Object.Index.Contains("IX_tblQAEvents_TopLevelEventID"));
            var hints = QueryTextAnchor.Find(hinted, text).Where(a => a.Kind == AnchorKind.IndexHint).ToList();
            Assert.AreEqual(2, hints.Count, string.Join(" | ", hints.Select(a => Piece(text, a))));
            Assert.IsTrue(hints.All(a => a.Exact && Piece(text, a) == hinted.Object.Index.Trim('[', ']')), string.Join(" | ", hints.Select(a => Piece(text, a) + (a.Exact ? "" : "?"))));
            Assert.IsFalse(QueryTextAnchor.Find(lookup, text).Any(a => a.Kind == AnchorKind.IndexHint), "the lookup's PK is not hinted");
            var seek = Unaliased(p => p.AllOperators.Single(o => o.Object?.Index == "[IX_SalesOrderHeader_SalesPersonID]"));
            var hintForms = "SELECT * FROM Sales.SalesOrderHeader WITH (INDEX = IX_SalesOrderHeader_SalesPersonID, NOLOCK) JOIN Sales.SalesOrderDetail AS d WITH (FORCESEEK (IX_SalesOrderHeader_SalesPersonID (SalesOrderID))) ON 1 = 1 WHERE SalesPersonID = 274 OPTION (TABLE HINT (SalesOrderHeader, INDEX(0, IX_SalesOrderHeader_SalesPersonID)))";
            var forms = QueryTextAnchor.Find(seek, hintForms).Where(a => a.Kind == AnchorKind.IndexHint).Select(a => Piece(hintForms, a) + (a.Exact ? "" : "?")).ToList();
            CollectionAssert.AreEqual(new[] { "IX_SalesOrderHeader_SalesPersonID", "IX_SalesOrderHeader_SalesPersonID?", "IX_SalesOrderHeader_SalesPersonID" }, forms, string.Join(" | ", forms)); // The FORCESEEK on d is another table's: plausible only
        }

        [TestMethod]
        public void Anchors_NothingTextual_AndFormattedText()
        {
            var st = Samples.Plan(Samples.Example01).Statements[0];
            var text = st.StatementText;
            var market = st.Operators.Single(o => o.NodeId == 27);
            var et = st.Operators.Single(o => o.NodeId == 33);
            // Operators with nothing textual anchor nowhere
            Assert.AreEqual(0, QueryTextAnchor.Find(st.Operators.Single(o => o.NodeId == 6), text).Count, "Constant Scan");
            Assert.AreEqual(0, QueryTextAnchor.Find(st.Operators.Single(o => o.NodeId == 4), text).Count, "Concatenation");
            Assert.AreEqual(0, QueryTextAnchor.Find(market, "").Count);
            Assert.AreEqual(0, QueryTextAnchor.Find(null, text).Count);

            // Formatted text anchors the same pieces: the search is by tokens, not positions
            var formatted = ExecutionPlan.Core.Text.SqlFormatter.Format(text);
            var f33 = QueryTextAnchor.Find(et, formatted);
            Assert.IsTrue(f33.Any(a => a.Kind == AnchorKind.TableReference && Piece(formatted, a) == "dbo.tblEventTypes AS et") && f33.Any(a => a.Kind == AnchorKind.Condition && Piece(formatted, a) == "et.IsPredictionsMarketType = 1"), string.Join(" | ", f33.Select(a => Piece(formatted, a))));
        }

        #endregion

        #region Clauses

        [TestMethod]
        public void Anchors_OrderByGroupByAndTopClauses()
        {
            // ORDER BY, GROUP BY and TOP of the example plan (statement 8: TOP(1000) ... ORDER BY)
            var example = Samples.Plan(Samples.Example02);
            var withSort = example.Statements.SelectMany(s => s.Operators).Where(o => o.PhysicalOp == "Sort" && o.OrderBy.Count > 0 && o.Statement.StatementText != null && o.Statement.StatementText.IndexOf("ORDER BY", System.StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            Assert.IsTrue(withSort.Count > 0, "the example has a Sort under a statement with ORDER BY");
            var sortAnchors = withSort.Select(o => QueryTextAnchor.Find(o, o.Statement.StatementText).FirstOrDefault(a => a.Kind == AnchorKind.Clause)).Where(a => a != null).ToList();
            Assert.IsTrue(sortAnchors.Count > 0 && sortAnchors.All(a => a.Length > 8), "a sort anchors its ORDER BY clause");
            // Top operator anchors a TOP of the text, nothing when it has none (the MIN/MAX Top of statement 3)
            var tops = example.Statements.SelectMany(s => s.Operators).Where(o => o.PhysicalOp == "Top" && !string.IsNullOrEmpty(o.TopExpression) && o.Statement.StatementText != null).ToList();
            Assert.IsTrue(tops.Count > 0, "the example has Top operators");
            foreach (var t in tops)
            {
                var text8 = t.Statement.StatementText;
                var topAnchors = QueryTextAnchor.Find(t, text8).Where(a => a.Kind == AnchorKind.TopExpression).ToList();
                if (text8.IndexOf("TOP", System.StringComparison.OrdinalIgnoreCase) < 0) Assert.AreEqual(0, topAnchors.Count, "no TOP in the text");
                else Assert.IsTrue(topAnchors.Count > 0 && topAnchors.All(a => Piece(text8, a).StartsWith("TOP", System.StringComparison.OrdinalIgnoreCase)), string.Join(" | ", topAnchors.Select(a => Piece(text8, a))));
            }
            var grouped = example.Statements.SelectMany(s => s.Operators).Where(o => o.GroupBy.Count > 0 && o.Statement.StatementText != null && o.Statement.StatementText.IndexOf("GROUP BY", System.StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            Assert.IsTrue(grouped.Count > 0 && grouped.All(o => QueryTextAnchor.Find(o, o.Statement.StatementText).Any(a => a.Kind == AnchorKind.Clause && Piece(o.Statement.StatementText, a).StartsWith("GROUP BY", System.StringComparison.OrdinalIgnoreCase))),
                "an aggregate anchors its GROUP BY clause: " + string.Join(" | ", grouped.Select(o => o.NodeId + ":" + string.Join(",", QueryTextAnchor.Find(o, o.Statement.StatementText).Where(a => a.Kind == AnchorKind.Clause).Select(a => Piece(o.Statement.StatementText, a))))));
        }

        #endregion

        #region Unaliased columns and unusual names

        // Plan operator with its object renamed in the XML: the only way to one on a table the samples do not have
        private static PlanOperator WithTable(string xml, string table, string renamed, System.Func<PlanDocument, PlanOperator> pick) =>
            pick(PlanParser.Parse(xml.Patch("Table=\"[" + table + "]\"", "Table=\"[" + renamed + "]\"")));

        // Operator of SQL_2022_Actual without the alias of SalesOrderHeader (h): a plan of a text without one
        private static PlanOperator Unaliased(System.Func<PlanDocument, PlanOperator> pick) => pick(PlanParser.Parse(UnaliasedText));
        private static string UnaliasedText => Samples.Text(Samples.Actual).Patch(" Alias=\"[h]\"", "");

        private static System.Collections.Generic.List<string> Pieces(PlanOperator op, string text, AnchorKind kind) =>
            QueryTextAnchor.Find(op, text).Where(a => a.Kind == kind).Select(a => Piece(text, a) + (a.Exact ? "" : "?")).ToList();

        [TestMethod]
        public void Anchors_TopRange_UnicodeNames_ColumnsThatAreNotTables_OutputAliases()
        {
            // TOP (n): the anchor ends at its ")", not at the end of the statement
            var top = Samples.Plan(Samples.Example02).AllOperators.First(o => o.PhysicalOp == "Top" && o.TopExpression == "(1)");
            CollectionAssert.AreEqual(new[] { "TOP (1)" }, Pieces(top, "SELECT TOP (1) a FROM t ORDER BY a", AnchorKind.TopExpression));
            CollectionAssert.AreEqual(new[] { "TOP (1)" }, Pieces(top, "SELECT TOP (1) a FROM (SELECT TOP (5) b FROM u WHERE b > 0) AS x", AnchorKind.TopExpression), "the matching TOP only, closed at its own parenthesis");
            CollectionAssert.AreEqual(new[] { "TOP 1" }, Pieces(top, "SELECT TOP 1 a FROM t", AnchorKind.TopExpression));
            CollectionAssert.AreEqual(new[] { "TOP (5)?", "TOP (7) PERCENT?" }, Pieces(top, "SELECT TOP (5) a FROM (SELECT TOP (7) PERCENT b FROM u) AS x", AnchorKind.TopExpression), "no match: every TOP, plausible");

            // Table named in another script anchors like any other
            var cyrillic = WithTable(Samples.Text(Samples.Example01), "tblQAEvents", "Таблица", p => p.Statements[0].Operators.Single(o => o.NodeId == 27));
            Assert.AreEqual("Таблица", cyrillic.Object.Table.Trim('[', ']'));
            CollectionAssert.AreEqual(new[] { "dbo.Таблица AS market" }, Pieces(cyrillic, "SELECT market.ID FROM dbo.Таблица AS market WHERE market.IsOpen = 1", AnchorKind.TableReference));

            // Qualified name that ends in the table's name is a column in a SELECT list or a condition
            var status = WithTable(UnaliasedText, "SalesOrderHeader", "Status", p => p.AllOperators.Single(o => o.Lookup));
            var text = "SELECT o.Status, o.Id FROM Sales.Orders AS o JOIN Sales.Status AS s ON s.Id = o.Status WHERE o.Status = 1";
            CollectionAssert.AreEqual(new[] { "Sales.Status AS s" }, Pieces(status, text, AnchorKind.TableReference));
            CollectionAssert.AreEqual(new[] { "Sales.Status" }, Pieces(status, "INSERT INTO Sales.Status (a) SELECT o.Status FROM Sales.Orders AS o", AnchorKind.TableReference), "the statement head is a table position");
            CollectionAssert.AreEqual(new[] { "Status?" }, Pieces(status, "UPDATE Status SET a = o.Status FROM Sales.Orders AS o WHERE o.Status = 1", AnchorKind.TableReference));
            CollectionAssert.AreEqual(new[] { "#Status?" }, Pieces(WithTable(UnaliasedText, "SalesOrderHeader", "#Status", p => p.AllOperators.Single(o => o.Lookup)), "SELECT o.Id INTO #Status FROM Sales.Orders AS o", AnchorKind.TableReference), "SELECT ... INTO");

            // Clause word after the table is not its alias: MERGE Sales.T USING (not a reserved word), FROM Sales.T JOIN, UPDATE T SET
            var merged = WithTable(UnaliasedText, "SalesOrderHeader", "T", p => p.AllOperators.Single(o => o.Lookup));
            var merge = "MERGE Sales.T USING Sales.Src AS s ON s.Id = T.Id WHEN MATCHED THEN UPDATE SET T.a = s.a WHEN NOT MATCHED THEN INSERT (Id, a) VALUES (s.Id, s.a);";
            CollectionAssert.AreEqual(new[] { "Sales.T" }, Pieces(merged, merge, AnchorKind.TableReference), string.Join(" | ", Pieces(merged, merge, AnchorKind.TableReference)));
            CollectionAssert.AreEqual(new[] { "Sales.T" }, Pieces(merged, "SELECT 1 FROM Sales.T LEFT JOIN Sales.U AS u ON u.Id = T.Id", AnchorKind.TableReference));
            CollectionAssert.AreEqual(new[] { "Sales.T AS x" }, Pieces(merged, "MERGE Sales.T AS x USING Sales.Src AS s ON s.Id = x.Id WHEN MATCHED THEN UPDATE SET x.a = s.a;", AnchorKind.TableReference), "a real alias is still taken");

            // Output alias is not the column a lookup fetches
            var orders = Unaliased(p => p.AllOperators.Single(o => o.Lookup));
            CollectionAssert.AreEqual(new[] { "Freight?" }, Pieces(orders, "SELECT COUNT(*) AS Freight, Freight = COUNT(*) FROM Sales.SalesOrderHeader WHERE Freight IS NOT NULL", AnchorKind.Column));
            Assert.AreEqual(0, Pieces(orders, "SELECT COUNT(*) AS Freight FROM Sales.SalesOrderHeader", AnchorKind.Column).Count, "no column spelled out, and the * of COUNT(*) is not SELECT *");
            CollectionAssert.AreEqual(new[] { "SalesOrderHeader.Freight" }, Pieces(orders, "SELECT SalesOrderHeader.Freight AS Freight FROM Sales.SalesOrderHeader", AnchorKind.Column));

            // Prepared text serves every operator of the statement
            var prepared = new QueryText(text);
            Assert.AreEqual(1, prepared.Find(status).Count(a => a.Kind == AnchorKind.TableReference));
            Assert.AreEqual(0, prepared.Find(null).Count);
            Assert.AreEqual(0, new QueryText(null).Find(status).Count);
        }

        #endregion
    }
}
