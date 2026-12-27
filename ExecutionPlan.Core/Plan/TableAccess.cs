using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace ExecutionPlan.Core
{
    // What a row of TableAccess.Of stands for
    public enum TableGrouping
    {
        Operator, // An operator on a table / index
        Index, // A table / index with the operators on it
        Table, // A table with its indexes and the operators on them
    }

    // A row of the "Reads" view, per operator, index or table (TableGrouping): rows, executions and an actual plan's reads (SET STATISTICS IO per object)
    // From operators with an Object element, spools and any other with reads (a many-to-many Merge Join's worktable).
    // Nullable figures are null in estimated plans
    public sealed class TableAccess
    {
        #region Properties

        // @Database, bracketed; may be null
        public string Database { get; private set; }
        // @Schema, bracketed; may be null
        public string Schema { get; private set; }
        // @Table, bracketed
        public string Table { get; private set; }
        // @Index, bracketed; null for heaps and insert targets. A table's row lists the indexes its operators work on ("[PK_T], [IX_T_A]")
        public string Index { get; private set; }
        // @IndexKind of the index (Clustered, NonClustered, Heap, ...); a table's row lists those of its indexes
        public string IndexKind { get; private set; }
        // "schema.table" with brackets as in the plan; "Worktable (tempdb)" for a spool and others reading a worktable
        public string Name => string.IsNullOrEmpty(Schema) ? Table : Schema + "." + Table;
        // Spools read and write a worktable in tempdb; their reads are in the statement's total although no Object
        // names them (SET STATISTICS IO: "Table 'Worktable'"). So does a many-to-many Merge Join (kind Worktable), and a cursor's worktable, named by its index only
        public bool IsWorktable { get; private set; }

        // The operators of the row, plan order: one for a row per operator
        public IReadOnlyList<PlanOperator> Operators { get; private set; }
        // The row's operator, the heaviest of several (most logical reads, else most cost): the one the row points at
        public PlanOperator Heaviest => Operators.OrderByDescending(o => o.ActualLogicalReads ?? -1).ThenByDescending(o => o.CostPercent).First();
        // What they do there with counts: "Key Lookup", "Index Seek ×2, Key Lookup"
        public string Operation { get; private set; }
        // Executions of its Key / RID Lookups, summed (actual, else estimated): how often a row was looked up, against its seeks' executions
        public double LookupExecutions { get; private set; }
        // Sum of the operators' cost shares of the statement
        public double CostPercent { get; private set; }
        // Sum of the actual rows returned
        public long? ActualRows { get; private set; }
        // Sum of the rows read before predicates (residual I/O shows here as ActualRowsRead >> ActualRows)
        public long? ActualRowsRead { get; private set; }
        // Sum of the rows the operators that modify it (PlanOperator.Modifies) wrote: inserted, updated or deleted
        public long? ActualRowsWritten { get; private set; }
        // Sum of the actual executions
        public long? ActualExecutions { get; private set; }
        // Sum of the operators' logical reads (pages)
        public long? ActualLogicalReads { get; private set; }
        // Sum of the operators' physical reads (pages that came from disk)
        public long? ActualPhysicalReads { get; private set; }
        // Sum of the operators' read-ahead reads (pages read ahead into the cache)
        public long? ActualReadAheads { get; private set; }
        // Sum of the operators' LOB logical reads
        public long? ActualLobLogicalReads { get; private set; }
        // An estimated plan's figures, summed: rows for all executions, rows to be read (null when nobody estimates them), rows written, executions
        public double EstimateRows { get; private set; }
        public double? EstimateRowsRead { get; private set; }
        public double? EstimateRowsWritten { get; private set; }
        public double EstimateExecutions { get; private set; }

        #endregion

        #region Building the rows

        // Rows by TableGrouping, the most logical reads first, then cost share, then plan order. With objects without a table
        // name (cursor worktables) and operators reading a worktable (ReadsWorktable); others without an Object are skipped
        public static IReadOnlyList<TableAccess> Of(IEnumerable<PlanOperator> operators, TableGrouping by = TableGrouping.Operator)
        {
            var groups = new Dictionary<string, List<PlanOperator>>();
            var order = new List<string>();
            var n = 0;
            foreach (var op in operators)
            {
                var o = op.Object;
                string key;
                if (o != null && !string.IsNullOrEmpty(o.Table))
                    key = (o.Database ?? "") + "\n" + (o.Schema ?? "") + "\n" + o.Table + (by == TableGrouping.Table ? "" : "\n" + (o.Index ?? ""));
                else if (o != null && !string.IsNullOrEmpty(o.Index))
                    key = (o.Database ?? "") + "\n\n\n" + o.Index; // [tempdb].[CWT_PrimaryKey]: a cursor worktable named by its index only
                else if (ReadsWorktable(op))
                    key = "worktable\n" + op.NodeId.ToString(CultureInfo.InvariantCulture); // One row per spool or worktable reader
                else
                    continue;
                if (by == TableGrouping.Operator) key = (n++).ToString(CultureInfo.InvariantCulture);
                if (!groups.TryGetValue(key, out var list)) { list = new List<PlanOperator>(); groups[key] = list; order.Add(key); }
                list.Add(op);
            }

            var result = new List<TableAccess>(order.Count);
            foreach (var key in order)
            {
                var ops = groups[key];
                var first = ops[0].Object;
                var spool = first == null || (string.IsNullOrEmpty(first.Table) && string.IsNullOrEmpty(first.Index));
                var indexOnly = !spool && string.IsNullOrEmpty(first.Table);
                var tvf = ops[0].ElementName == "TableValuedFunction";
                var a = new TableAccess
                {
                    IsWorktable = spool || (indexOnly && string.Equals(first.Database, "[tempdb]", StringComparison.OrdinalIgnoreCase)),
                    Database = spool ? "[tempdb]" : first.Database,
                    Schema = spool ? null : indexOnly ? first.Database : first.Schema, // A cursor worktable reads as [tempdb].[CWT_PrimaryKey]
                    Table = spool ? "Worktable (tempdb)" : indexOnly ? first.Index : first.Table,
                    Index = spool ? null : indexOnly ? null : Distinct(ops.Select(x => x.Object.Index)),
                    IndexKind = spool ? (IsSpool(ops[0]) ? "Spool" : "Worktable") : tvf ? "Table-valued function" : Distinct(ops.Select(x => x.Object.IndexKind)),
                    Operators = ops
                };
                // One pass for every sum: a plan with thousands of scans would otherwise walk each row ten times
                foreach (var x in ops)
                {
                    if (x.Lookup) a.LookupExecutions += x.LookupExecutions;
                    a.CostPercent += x.CostPercent;
                    a.ActualRows = Figures.Add(a.ActualRows, x.ActualRows);
                    a.ActualRowsRead = Figures.Add(a.ActualRowsRead, x.ActualRowsRead);
                    if (x.Modifies) a.ActualRowsWritten = Figures.Add(a.ActualRowsWritten, x.ActualRows);
                    a.ActualExecutions = Figures.Add(a.ActualExecutions, x.ActualExecutions);
                    a.ActualLogicalReads = Figures.Add(a.ActualLogicalReads, x.ActualLogicalReads);
                    a.ActualPhysicalReads = Figures.Add(a.ActualPhysicalReads, x.ActualPhysicalReads);
                    a.ActualReadAheads = Figures.Add(a.ActualReadAheads, x.ActualReadAheads);
                    a.ActualLobLogicalReads = Figures.Add(a.ActualLobLogicalReads, x.ActualLobLogicalReads);
                    a.EstimateRows += x.EstimateRowsTotal;
                    a.EstimateRowsRead = Figures.Add(a.EstimateRowsRead, x.EstimateRowsReadTotal);
                    if (x.Modifies) a.EstimateRowsWritten = Figures.Add(a.EstimateRowsWritten, x.EstimateRowsTotal);
                    a.EstimateExecutions += x.EstimateExecutions;
                }
                a.Operation = string.Join(", ", ops
                    .GroupBy(x => x.LookupKind ?? (spool ? x.DisplayName : x.PhysicalOp) ?? x.LogicalOp ?? "?")
                    .OrderByDescending(g => g.Count())
                    .Select(g => g.Count() == 1 ? g.Key : g.Key + " ×" + g.Count()));
                result.Add(a);
            }
            return result
                .OrderByDescending(a => a.ActualLogicalReads ?? -1)
                .ThenByDescending(a => a.CostPercent)
                .ToList();
        }

        // The names, each once in the order they come, comma-separated; null for none
        private static string Distinct(IEnumerable<string> names)
        {
            var list = names.Where(x => !string.IsNullOrEmpty(x)).Distinct().ToList();
            return list.Count == 0 ? null : string.Join(", ", list);
        }

        // Table Spool, Index Spool, Row Count Spool, Window Spool: operators backed by a tempdb worktable
        public static bool IsSpool(PlanOperator op) =>
            op.PhysicalOp != null && op.PhysicalOp.EndsWith("Spool", StringComparison.Ordinal);

        // A row without a table: a spool, or an operator with reads though no Object names what it read, a worktable in tempdb (a many-to-many Merge Join)
        public static bool ReadsWorktable(PlanOperator op) =>
            IsSpool(op) || (op.ActualLogicalReads ?? 0) + (op.ActualPhysicalReads ?? 0) + (op.ActualReadAheads ?? 0) + (op.ActualLobLogicalReads ?? 0) > 0;

        #endregion
    }
}
