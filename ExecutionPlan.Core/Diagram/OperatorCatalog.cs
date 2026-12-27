using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace ExecutionPlan.Core.Diagram
{
    // Icon, label and one-line description of operators and statements. An icon key names its picture (DiagramIcons)
    public static class OperatorCatalog
    {
        #region Icons

        public static string IconKey(PlanOperator op)
        {
            if (op.PhysicalOp == "Parallelism" && !string.IsNullOrEmpty(op.LogicalOp))
                return Compact(op.LogicalOp); // GatherStreams, RepartitionStreams, DistributeStreams
            var storage = op.Object?.Storage ?? op.Storage;
            switch (op.ElementName)
            {
                case "IndexScan":
                    if (op.Lookup) return op.IsKeyLookup ? "KeyLookup" : "RIDLookup";
                    if (storage == "ColumnStore") return "ColumnStoreIndexScan";
                    break;
                case "ScalarInsert":
                    if (storage == "ColumnStore") return "ColumnStoreIndexInsert";
                    break;
                case "Update":
                    if (storage == "ColumnStore") return "ColumnStoreIndex" + Compact(op.LogicalOp ?? "Update");
                    break;
                case "TableValuedFunction":
                    return "TableValuedFunction";
            }
            return string.IsNullOrEmpty(op.PhysicalOp) ? "Catchall" : Compact(op.PhysicalOp);
        }

        // Operator names without spaces ("ClusteredIndexSeek"): a few dozen names in any plan, so Replace runs once per
        // name, not per operator. Concurrent: the layout runs on a worker while the UI asks for icons
        private static readonly ConcurrentDictionary<string, string> Compacted = new ConcurrentDictionary<string, string>(StringComparer.Ordinal);

        private static string Compact(string name) => Compacted.GetOrAdd(name, n => n.Replace(" ", ""));

        public static string IconKey(PlanStatement st)
        {
            if (!string.IsNullOrEmpty(st.CursorOperation))
                return CursorOperationIcons.Contains(st.CursorOperation) ? st.CursorOperation : "CursorCatchall";
            if (!string.IsNullOrEmpty(st.CursorType)) return st.CursorType; // Dynamic, FastForward, Keyset, SnapShot
            switch (st.StatementKind)
            {
                case "StmtCursor": return "StmtCursor";
                case "StmtCond": return "StmtCond";
                case null: return "Catchall";
                default: return "Statement";
            }
        }

        private static readonly HashSet<string> CursorOperationIcons = new HashSet<string>(StringComparer.Ordinal)
        {
            "FetchQuery", "PopulateQuery", "RefreshQuery"
        };

        #endregion

        #region Labels

        // Label under the icon: the index kind in front of the operator ("NonClustered Index Scan"), its own "Clustered " dropped so it is not said twice. A lookup's name already says it (Key: clustered index, RID: heap)
        public static string Label(PlanOperator op)
        {
            var storage = op.Object?.Storage ?? op.Storage;
            switch (op.ElementName)
            {
                case "ScalarInsert":
                    if (storage == "ColumnStore") return "Columnstore Index Insert";
                    break;
                case "Update":
                    if (storage == "ColumnStore") return "Columnstore Index " + op.LogicalOp;
                    break;
                case "IndexScan":
                    if (op.Lookup) return op.IsKeyLookup ? "Key Lookup" : "RID Lookup";
                    if (op.PhysicalOp == "Vector Index Seek") return op.PhysicalOp; // The name says the index's kind (DiskANN, the only one)
                    var name = storage == "ColumnStore" ? "Columnstore Index Scan" : op.PhysicalOp ?? "";
                    if (string.IsNullOrEmpty(op.Object?.IndexKind)) return name;
                    if (name.StartsWith("Clustered ", StringComparison.Ordinal)) name = name.Substring("Clustered ".Length);
                    return op.Object.IndexKind + " " + name;
            }
            // Sort / Top: the logical operation tells them apart (Sort, Distinct Sort, TopN Sort, Top); columns on the second line
            if ((op.PhysicalOp == "Sort" || op.PhysicalOp == "Top") && !string.IsNullOrEmpty(op.LogicalOp)) return op.LogicalOp;
            return op.PhysicalOp ?? op.LogicalOp ?? "";
        }

        public static string Label(PlanStatement st)
        {
            switch (st.CursorOperation)
            {
                case "FetchQuery": return "Fetch Query";
                case "PopulateQuery": return "Population Query";
                case "RefreshQuery": return "Refresh Query";
                case null: break;
                default: return SplitCamelCase(st.CursorOperation);
            }
            switch (st.CursorType)
            {
                case "FastForward": return "Fast Forward";
                case "SnapShot": return "Snapshot";
                case null: break;
                default: return st.CursorType;
            }
            if (st.IsStoredProcedure) return "Stored Procedure";
            return st.StatementType ?? st.StatementKind ?? "Statement";
        }

        // Second line: "[table].[index]" (with the alias only when it has inputs), a Sort's first key ("q.query_id, …"
        // when more), a Top's row count, else "(Logical Op)" when it differs. All but the last are cut to MaxSecondLine
        public static string Label2(PlanOperator op)
        {
            if (op.PhysicalOp == "Sort" && op.OrderBy.Count > 0)
                return Fit(SortColumn(op.OrderBy[0]), op.OrderBy.Count > 1);
            if (op.PhysicalOp == "Top" && !string.IsNullOrEmpty(op.TopExpression))
                return Fit(Unparen(op.TopExpression), false); // "(1)" -> "1": the row count alone under "Top"
            var o = op.Object;
            if (o != null && (!string.IsNullOrEmpty(o.Table) || !string.IsNullOrEmpty(o.Index)))
            {
                // Table, index or "table.index", then the alias: conditional concatenations, no list (once per operator)
                var name = string.IsNullOrEmpty(o.Table) ? o.Index
                         : string.IsNullOrEmpty(o.Index) ? o.Table
                         : o.Table + "." + o.Index;
                // Without inputs the alias is beside the icon, so the line does not repeat it; with inputs arrowheads
                // are there and the alias stays on the line
                if (!string.IsNullOrEmpty(o.Alias) && op.Children.Count > 0) name += " AS " + o.Alias;
                return Fit(name, false);
            }
            if (!string.IsNullOrEmpty(op.LogicalOp) && op.LogicalOp != op.PhysicalOp) return "(" + op.LogicalOp + ")";
            return null;
        }

        // Width of a node's second line in characters: 37 of text plus the "…" when it is cut
        private const int MaxSecondLine = 38;

        // [db].[schema].[table].[column] as [alias] Ascending  |  [Expr1124] Descending  |  [table].[column] Ascending
        // A bracketed part may contain "]]", the escaped "]" of a name like [a]b]: (?:[^\]]|\]\])* takes either an
        // ordinary character or the pair; SortColumn un-escapes the pair afterwards. table: the part before the column
        private static readonly Regex OrderByColumn = new Regex(@"^(?<path>(?:\[(?<table>(?:[^\]]|\]\])*)\]\.)*\[(?<col>(?:[^\]]|\]\])*)\])(?:\s+as\s+\[(?<alias>(?:[^\]]|\]\])*)\])?(?:\s+(?<dir>Ascending|Descending))?$",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        // "alias.column" (the bare column without an alias), " DESC" for a descending key
        private static string SortColumn(string orderBy)
        {
            var m = OrderByColumn.Match(orderBy.Trim());
            if (!m.Success) return orderBy;
            var column = Unescape(m.Groups["col"].Value);
            var name = m.Groups["alias"].Success ? Unescape(m.Groups["alias"].Value) + "." + column : column;
            return m.Groups["dir"].Value == "Descending" ? name + " DESC" : name;
        }

        // A column as the output list has it: "alias.column", the table's name without an alias, a computed one alone
        // ("Expr1011"); a sort key keeps its direction. Text of another shape comes back as it is
        internal static string ShortColumn(string column)
        {
            var m = OrderByColumn.Match(column);
            if (!m.Success) return column;
            var from = m.Groups["alias"].Success ? m.Groups["alias"].Value : m.Groups["table"].Value;
            return (from.Length > 0 ? from + "." : "") + m.Groups["col"].Value + (m.Groups["dir"].Success ? " " + m.Groups["dir"].Value : "");
        }

        // Text of a bracketed name: "]]" back to "]"; names without one (nearly all) come back as they are
        private static string Unescape(string bracketed) => bracketed.IndexOf("]]", StringComparison.Ordinal) < 0 ? bracketed : bracketed.Replace("]]", "]");

        // Expression without the one pair of parentheses the plan wraps it in: "(1)" -> "1", "(@n)" -> "@n"; else as is
        private static string Unparen(string expression)
        {
            var e = expression.Trim();
            if (e.Length < 2 || e[0] != '(' || e[e.Length - 1] != ')') return e;
            var depth = 0;
            for (var i = 0; i < e.Length - 1; i++) // The first "(" must be the one closed at the end: "(1)+(2)" stays
            {
                if (e[i] == '(') depth++;
                else if (e[i] == ')' && --depth == 0) return e;
            }
            return e.Substring(1, e.Length - 2).Trim();
        }

        // The text cut to the line with "…" when too long; ", …" appended when it stands for more (the other sort keys)
        private static string Fit(string text, bool more)
        {
            var tail = more ? ", …" : "";
            if (text.Length + tail.Length <= MaxSecondLine) return text + tail;
            return text.Substring(0, Math.Max(1, MaxSecondLine - tail.Length - 1)) + "…" + tail;
        }

        #endregion

        #region Descriptions

        public static string Description(PlanOperator op)
        {
            // Key Lookup (clustered index) or RID Lookup (heap): the model's rule (PlanOperator.IsKeyLookup)
            if (op.ElementName == "IndexScan" && op.Lookup)
                return op.IsKeyLookup ? "Uses a supplied clustering key to lookup on a table that has a clustered index."
                                      : Descriptions["RID Lookup"];
            if (op.PhysicalOp == "Parallelism") return op.LogicalOp == "Repartition Streams" ? "Repartition Streams." : "An operation involving parallelism.";
            switch (op.ElementName)
            {
                case "TableScan": return "Scan rows from a table.";
                case "NestedLoops": return "For each row in the top (outer) input, scan the bottom (inner) input, and output matching rows.";
                case "Top": return "Select the first few rows based on a sort order.";
            }
            return op.PhysicalOp != null && Descriptions.TryGetValue(op.PhysicalOp, out var d) ? d : null;
        }

        public static string Description(PlanStatement st)
        {
            switch (st.CursorOperation)
            {
                case "FetchQuery": return "The query used to retrieve rows when a fetch is issued against a cursor.";
                case "PopulateQuery": return "The query used to populate a cursor's work table when the cursor is opened.";
                case "RefreshQuery": return "The query used to fetch current data for the rows in the fetch buffer.";
            }
            switch (st.CursorType)
            {
                case "FastForward": return "Fast Forward.";
                case "Dynamic": return "Cursor that can see all changes made by others.";
                case "Keyset": return "Cursor that can see updates made by others, but not inserts.";
                case "SnapShot": return "A cursor that does not see changes made by others.";
            }
            return null;
        }

        // One-line description by operator name
        private static readonly Dictionary<string, string> Descriptions = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Table Insert"] = "Insert input rows into the table specified in Argument field.",
            ["Compute Scalar"] = "Compute new values from existing values in a row.",
            ["Sort"] = "Sort the input.",
            ["Clustered Index Scan"] = "Scanning a clustered index, entirely or only a range.",
            ["Stream Aggregate"] = "Compute summary values for groups of rows in a suitably sorted stream.",
            ["Hash Match"] = "Use each row from the top input to build a hash table, and each row from the bottom input to probe into the hash table, outputting all matching rows.",
            ["Bitmap"] = "Bitmap.",
            ["Clustered Index Seek"] = "Scanning a particular range of rows from a clustered index.",
            ["Index Seek"] = "Scan a particular range of rows from a nonclustered index.",
            ["Index Scan"] = "Scan a nonclustered index, entirely or only a range.",
            ["Vector Index Seek"] = "Find the rows whose vectors are nearest to a given vector through a vector index (approximate nearest neighbor search).",
            ["Adaptive Join"] = "Chooses dynamically between hash join and nested loops.",
            ["Index Spool"] = "Reformats the data from the input into a temporary index, which is then used for seeking with the supplied seek predicate.",
            ["Table Spool"] = "Stores the input rows in a hidden temporary table for later re-use.",
            ["Row Count Spool"] = "Counts the input rows and returns as many empty rows, to check that rows exist, not what is in them.",
            ["Window Spool"] = "Expands each row into the set of rows of its window, for the window function above it.",
            ["Merge Join"] = "Match rows from two suitably sorted input tables exploiting their sort order.",
            ["Filter"] = "Restricting the set of rows based on a predicate.",
            ["Concatenation"] = "Concatenate the input tables.",
            ["Constant Scan"] = "Scan an internal table of constants.",
            ["Segment"] = "Divides the input into segments based on the value of one or more columns.",
            ["Sequence Project"] = "Adds columns to perform computations over an ordered set.",
            ["Window Aggregate"] = "Computes window aggregates over a set of rows.",
            ["Table Update"] = "Update input rows in the table specified in Argument field.",
            ["Table Delete"] = "Delete input rows from the table specified in Argument field.",
            ["Clustered Index Insert"] = "Insert input rows into the clustered index specified in Argument field.",
            ["Clustered Index Update"] = "Update input rows in the clustered index specified in Argument field.",
            ["Clustered Index Delete"] = "Delete input rows from the clustered index specified in Argument field.",
            ["Index Insert"] = "Insert input rows into the nonclustered index specified in Argument field.",
            ["Index Update"] = "Update input rows in the nonclustered index specified in Argument field.",
            ["Index Delete"] = "Delete input rows from the nonclustered index specified in Argument field.",
            ["Table Merge"] = "Insert, update or delete rows of a heap by the action computed for each input row.",
            ["Clustered Index Merge"] = "Insert, update or delete rows of a clustered index by the action computed for each input row.",
            ["Online Index Insert"] = "Builds an index online: the table stays available meanwhile.",
            ["Columnstore Index Scan"] = "Scan a columnstore index, entirely or only the rows of a predicate.",
            ["Columnstore Index Insert"] = "Insert input rows into a columnstore index.",
            ["Columnstore Index Update"] = "Update input rows in a columnstore index.",
            ["Columnstore Index Delete"] = "Delete input rows from a columnstore index.",
            ["Columnstore Index Merge"] = "Insert, update or delete rows of a columnstore index by the action computed for each input row.",
            ["Batch Hash Table Build"] = "Builds a hash table in batch mode for a join over a columnstore index.",
            ["RID Lookup"] = "Uses a supplied row identifier to lookup on a heap.",
            ["Table-valued function"] = "Evaluates a table-valued function and returns its rows.",
            ["Assert"] = "Verifies a condition; raises an error when it fails.",
            ["Split"] = "Splits each update row into a delete and an insert row.",
            ["Collapse"] = "Combines adjacent delete and insert rows for the same key into an update.",
            ["Merge Interval"] = "Merges overlapping intervals into minimal disjoint intervals.",
            ["UDX"] = "Extended operator implementing an XML or full-text operation.",
            ["Remote Query"] = "Submits a query to a remote source.",
            ["Remote Scan"] = "Scans a remote object.",
            ["Remote Index Scan"] = "Scans an index of a remote object.",
            ["Remote Index Seek"] = "Finds a particular range of rows through an index of a remote object.",
            ["Remote Insert"] = "Insert input rows into a remote object.",
            ["Remote Update"] = "Update input rows in a remote object.",
            ["Remote Delete"] = "Delete input rows from a remote object.",
            ["Inserted Scan"] = "Scans the inserted table of a trigger.",
            ["Deleted Scan"] = "Scans the deleted table of a trigger.",
            ["Parameter Table Scan"] = "Scans the rows a module returned to INSERT ... EXEC.",
            ["Log Row Scan"] = "Scans the transaction log.",
            ["Foreign Key References Check"] = "Checks in one operator that no referencing table is left with rows of a missing key.",
            ["Switch"] = "Chooses one of several inputs based on an expression.",
            ["Sequence"] = "Executes each input in order and returns the rows of the last one."
        };

        private static string SplitCamelCase(string s)
        {
            var sb = new StringBuilder(s.Length + 4);
            for (var i = 0; i < s.Length; i++)
            {
                if (i > 0 && char.IsUpper(s[i]) && !char.IsUpper(s[i - 1])) sb.Append(' ');
                sb.Append(s[i]);
            }
            return sb.ToString();
        }

        #endregion
    }
}
