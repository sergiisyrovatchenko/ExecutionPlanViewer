using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace ExecutionPlan.Viewer
{
    // What an execution stats tab lists: procedures (sys.dm_exec_procedure_stats, a row per cached plan) or statements
    // (sys.dm_exec_query_stats). A procedure's statements are in the statements too, so the two are never added up
    public enum StatsKind { Procedures, Statements }

    // Order of the list, the latest or heaviest first: last run, executions, a total, or the total per execution
    public enum StatsOrder { LastRun, Executions, TotalElapsed, AvgElapsed, TotalCpu, AvgCpu, TotalReads, AvgReads, TotalWrites, AvgWrites }

    // A figure of a row over its executions: sum, the least and the most one of them took, the last one's (writes: sum and most alone)
    public struct StatsFigure
    {
        public double Total, Min, Max, Last;
    }

    // Row of an execution stats tab: a cached procedure, or the statements of one query_hash (ad hoc queries differing
    // only in constants; Plans tells how many plans), figures over all of them (last: the plan run last), times in ms,
    // reads and writes in pages. Plan and text are the row's heaviest (PlanHandle and the statement's offsets)
    public sealed class ExecutionStats
    {
        public StatsKind Kind;
        public string Database;
        // The procedure ("dbo.usp_GetOrders"), or the object a statement is of; null for an ad hoc statement
        public string Name;
        // The statement's text, null for a procedure (its text comes with its plan)
        public string Text;
        public int Plans;
        public long Executions;
        public StatsFigure Elapsed, Cpu, Reads, Writes;
        public DateTime LastExecution, Cached;
        public byte[] PlanHandle;
        public int StatementStart, StatementEnd;

        // The figures in the grid's order (ExecutionStatsGrid.FigureNames)
        public StatsFigure[] Figures => new[] { Elapsed, Cpu, Reads, Writes };

        // A figure per execution
        public double Avg(StatsFigure figure) => figure.Total / Math.Max(1, Executions);
    }

    // Reads the plan cache's execution statistics: the top rows by an order, a row's cached plan, a deadlock's
    // statement's too. Its queries are OPTION (RECOMPILE): not cached, they never list themselves; they run for the
    // dialog's Command Timeout at most. Cancelling the token aborts them
    public static class ExecutionStatsSource
    {
        #region Queries

        // The ORDER BY of an order over the DMV's columns of t: the procedures' d, the statements' s
        // An average with its fraction, as the grid has it: two whole numbers divide to a whole one
        private static string OrderBy(StatsOrder order, string t)
        {
            string Of(string column) => t + ".[" + column + "]";
            switch (order)
            {
                case StatsOrder.AvgElapsed: return Of("total_elapsed_time") + " * 1. / " + Of("execution_count");
                case StatsOrder.TotalCpu: return Of("total_worker_time");
                case StatsOrder.AvgCpu: return Of("total_worker_time") + " * 1. / " + Of("execution_count");
                case StatsOrder.TotalReads: return Of("total_logical_reads");
                case StatsOrder.AvgReads: return Of("total_logical_reads") + " * 1. / " + Of("execution_count");
                case StatsOrder.TotalWrites: return Of("total_logical_writes");
                case StatsOrder.AvgWrites: return Of("total_logical_writes") + " * 1. / " + Of("execution_count");
                case StatsOrder.Executions: return Of("execution_count");
                case StatsOrder.LastRun: return Of("last_execution_time");
                default: return Of("total_elapsed_time");
            }
        }

        // A row per cached procedure plan (not the resource database's)
        private const string ProceduresSql = @"
SELECT TOP (@top) [last_exec]      = d.[last_execution_time]
                , [cached_time]    = d.[cached_time]
                , [db_name]        = DB_NAME(d.[database_id])
                , [schema_name]    = OBJECT_SCHEMA_NAME(d.[object_id], d.[database_id])
                , [object_name]    = OBJECT_NAME(d.[object_id], d.[database_id])
                , [executions]     = d.[execution_count]
                , [text]           = NULL
                , [plan_handle]    = d.[plan_handle]
                , [plans]          = 1
                , [start_offset]   = 0
                , [end_offset]     = -1
                , [total_duration] = d.[total_elapsed_time]
                , [min_duration]   = d.[min_elapsed_time]
                , [max_duration]   = d.[max_elapsed_time]
                , [last_duration]  = d.[last_elapsed_time]
                , [total_cpu]      = d.[total_worker_time]
                , [min_cpu]        = d.[min_worker_time]
                , [max_cpu]        = d.[max_worker_time]
                , [last_cpu]       = d.[last_worker_time]
                , [total_reads]    = d.[total_logical_reads]
                , [min_reads]      = d.[min_logical_reads]
                , [max_reads]      = d.[max_logical_reads]
                , [last_reads]     = d.[last_logical_reads]
                , [total_writes]   = d.[total_logical_writes]
                , [max_writes]     = d.[max_logical_writes]
FROM sys.dm_exec_procedure_stats AS d WITH (NOLOCK)
WHERE d.[database_id] <> 32767
    AND d.[execution_count] > 0{1}
ORDER BY {0} DESC
OPTION (RECOMPILE, MAXDOP 1);";

        // A row per query_hash: database from the plan attribute dbid (an ad hoc batch's too), plan and text of its
        // heaviest statement (n), last figures of the one run last (r), plans counted by their ranks (p); s sums them
        // up under the DMV's own names, as the procedures' d has them (OrderBy)
        // One statement that reads the DMV and the plan attributes once: window aggregates, not grouped and joined back (a
        // CTE used twice was read twice), and no temporary table (a batch of several statements is cached, and listed itself)
        private const string StatementsSql = @"
WITH q AS (
    SELECT qs.*
         , [dbid] = a.[dbid]
         , [n]    = ROW_NUMBER() OVER (PARTITION BY qs.[query_hash] ORDER BY qs.[total_elapsed_time] DESC)
         , [r]    = ROW_NUMBER() OVER (PARTITION BY qs.[query_hash] ORDER BY qs.[last_execution_time] DESC)
         , [p]    = DENSE_RANK() OVER (PARTITION BY qs.[query_hash] ORDER BY qs.[plan_handle])
    FROM sys.dm_exec_query_stats AS qs WITH (NOLOCK)
    CROSS APPLY (
        SELECT [dbid] = CONVERT(INT, pa.[value])
        FROM sys.dm_exec_plan_attributes(qs.[plan_handle]) AS pa
        WHERE pa.[attribute] = N'dbid'
    ) AS a
    WHERE a.[dbid] <> 32767
        AND qs.[execution_count] > 0{1}
), s AS (
    SELECT [n]                      = q.[n]
         , [dbid]                   = q.[dbid]
         , [plan_handle]            = q.[plan_handle]
         , [sql_handle]             = q.[sql_handle]
         , [statement_start_offset] = q.[statement_start_offset]
         , [statement_end_offset]   = q.[statement_end_offset]
         , [plans]                  = MAX(q.[p]) OVER (PARTITION BY q.[query_hash])
         , [execution_count]        = SUM(q.[execution_count]) OVER (PARTITION BY q.[query_hash])
         , [last_execution_time]    = MAX(q.[last_execution_time]) OVER (PARTITION BY q.[query_hash])
         , [cached_time]            = MIN(q.[creation_time]) OVER (PARTITION BY q.[query_hash])
         , [total_elapsed_time]     = SUM(q.[total_elapsed_time]) OVER (PARTITION BY q.[query_hash])
         , [min_elapsed_time]       = MIN(q.[min_elapsed_time]) OVER (PARTITION BY q.[query_hash])
         , [max_elapsed_time]       = MAX(q.[max_elapsed_time]) OVER (PARTITION BY q.[query_hash])
         , [last_elapsed_time]      = MAX(CASE q.[r] WHEN 1 THEN q.[last_elapsed_time] END) OVER (PARTITION BY q.[query_hash])
         , [total_worker_time]      = SUM(q.[total_worker_time]) OVER (PARTITION BY q.[query_hash])
         , [min_worker_time]        = MIN(q.[min_worker_time]) OVER (PARTITION BY q.[query_hash])
         , [max_worker_time]        = MAX(q.[max_worker_time]) OVER (PARTITION BY q.[query_hash])
         , [last_worker_time]       = MAX(CASE q.[r] WHEN 1 THEN q.[last_worker_time] END) OVER (PARTITION BY q.[query_hash])
         , [total_logical_reads]    = SUM(q.[total_logical_reads]) OVER (PARTITION BY q.[query_hash])
         , [min_logical_reads]      = MIN(q.[min_logical_reads]) OVER (PARTITION BY q.[query_hash])
         , [max_logical_reads]      = MAX(q.[max_logical_reads]) OVER (PARTITION BY q.[query_hash])
         , [last_logical_reads]     = MAX(CASE q.[r] WHEN 1 THEN q.[last_logical_reads] END) OVER (PARTITION BY q.[query_hash])
         , [total_logical_writes]   = SUM(q.[total_logical_writes]) OVER (PARTITION BY q.[query_hash])
         , [max_logical_writes]     = MAX(q.[max_logical_writes]) OVER (PARTITION BY q.[query_hash])
    FROM q
)
SELECT TOP (@top) [last_exec]      = s.[last_execution_time]
                , [cached_time]    = s.[cached_time]
                , [db_name]        = DB_NAME(s.[dbid])
                , [schema_name]    = OBJECT_SCHEMA_NAME(t.[objectid], t.[dbid])
                , [object_name]    = OBJECT_NAME(t.[objectid], t.[dbid])
                , [executions]     = s.[execution_count]
                , [text]           = SUBSTRING(t.[text], s.[statement_start_offset] / 2 + 1,
                                       (CASE s.[statement_end_offset] WHEN -1 THEN DATALENGTH(t.[text]) ELSE s.[statement_end_offset] END - s.[statement_start_offset]) / 2 + 1)
                , [plan_handle]    = s.[plan_handle]
                , [plans]          = s.[plans]
                , [start_offset]   = s.[statement_start_offset]
                , [end_offset]     = s.[statement_end_offset]
                , [total_duration] = s.[total_elapsed_time]
                , [min_duration]   = s.[min_elapsed_time]
                , [max_duration]   = s.[max_elapsed_time]
                , [last_duration]  = s.[last_elapsed_time]
                , [total_cpu]      = s.[total_worker_time]
                , [min_cpu]        = s.[min_worker_time]
                , [max_cpu]        = s.[max_worker_time]
                , [last_cpu]       = s.[last_worker_time]
                , [total_reads]    = s.[total_logical_reads]
                , [min_reads]      = s.[min_logical_reads]
                , [max_reads]      = s.[max_logical_reads]
                , [last_reads]     = s.[last_logical_reads]
                , [total_writes]   = s.[total_logical_writes]
                , [max_writes]     = s.[max_logical_writes]
FROM s
OUTER APPLY sys.dm_exec_sql_text(s.[sql_handle]) AS t
WHERE s.[n] = 1
ORDER BY {0} DESC
OPTION (RECOMPILE, MAXDOP 1);";

        #endregion

        #region Reading

        // The top heaviest rows by order, of these databases (null or none: of all)
        public static async Task<List<ExecutionStats>> GetTopAsync(string connectionString, StatsKind kind, IReadOnlyList<string> databases, int top, StatsOrder order,
            int timeoutSeconds, CancellationToken ct = default(CancellationToken))
        {
            databases = databases ?? new string[0];
            // Databases by parameters, @db0, @db1, ... (no table-valued one or STRING_SPLIT: SQL Server 2008 too)
            var inDatabases = databases.Count == 0 ? ""
                : " AND " + (kind == StatsKind.Procedures ? "d.database_id" : "a.dbid") + " IN (" + string.Join(", ", databases.Select((d, i) => "DB_ID(@db" + i + ")")) + ")";
            var sql = kind == StatsKind.Procedures
                ? string.Format(ProceduresSql, OrderBy(order, "d"), inDatabases)
                : string.Format(StatementsSql, OrderBy(order, "s"), inDatabases);
            using (var conn = await PlanSource.OpenAsync(connectionString, ct).ConfigureAwait(false))
            {
                using (var cmd = PlanSource.Command(conn, sql, timeoutSeconds, ct))
                {
                    cmd.Parameters.AddWithValue("@top", top);
                    for (var i = 0; i < databases.Count; i++) cmd.Parameters.AddWithValue("@db" + i, databases[i]);
                    using (var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false))
                    {
                        var rows = new List<ExecutionStats>();
                        // A column by its name, null for NULL
                        object Column(string name) => reader[name] is DBNull ? null : reader[name];
                        // Figure's four columns, [total_name], [min_name], [max_name], [last_name]; times from microseconds
                        StatsFigure Figure(string name, double scale = 1)
                        {
                            double Value(string aggregate) => Convert.ToInt64(reader[aggregate + "_" + name]) / scale;
                            return new StatsFigure { Total = Value("total"), Min = Value("min"), Max = Value("max"), Last = Value("last") };
                        }
                        while (await reader.ReadAsync(ct).ConfigureAwait(false))
                            rows.Add(new ExecutionStats
                            {
                                Kind = kind,
                                Database = (string)Column("db_name"),
                                Name = Column("object_name") == null ? null : Column("schema_name") + "." + Column("object_name"),
                                Text = (string)Column("text"),
                                Plans = Convert.ToInt32(reader["plans"]),
                                Executions = Convert.ToInt64(reader["executions"]),
                                LastExecution = (DateTime)reader["last_exec"],
                                Cached = (DateTime)reader["cached_time"],
                                PlanHandle = (byte[])reader["plan_handle"],
                                StatementStart = Convert.ToInt32(reader["start_offset"]),
                                StatementEnd = Convert.ToInt32(reader["end_offset"]),
                                Elapsed = Figure("duration", 1000),
                                Cpu = Figure("cpu", 1000),
                                Reads = Figure("reads"),
                                Writes = new StatsFigure { Total = Convert.ToInt64(reader["total_writes"]), Max = Convert.ToInt64(reader["max_writes"]) },
                            });
                        return rows;
                    }
                }
            }
        }

        // Row's cached plan (sys.dm_exec_text_query_plan: text, so a plan nested deeper than XML allows still comes; a
        // statement's alone, a procedure's whole); null when it has left the cache
        public static Task<string> GetCachedPlanAsync(string connectionString, ExecutionStats row,
            int timeoutSeconds, CancellationToken ct = default(CancellationToken)) =>
            ReadPlanAsync(connectionString, @"
SELECT p.[query_plan]
FROM sys.dm_exec_text_query_plan(@handle, @start, @end) AS p
OPTION (RECOMPILE);", row.PlanHandle, row.StatementStart, row.StatementEnd, timeoutSeconds, ct);

        // A statement's cached plan by the sql_handle of its batch or procedure (a deadlock's frame has it), null when
        // it has left the cache. The plan the statistics name, the last run first
        // A batch stopped before any statement ended (a deadlock's victim) has none there: found by its text; with the
        // text gone too the cache is not searched
        public static Task<string> GetCachedPlanAsync(string connectionString, byte[] sqlHandle, int start, int end,
            int timeoutSeconds, CancellationToken ct = default(CancellationToken)) =>
            ReadPlanAsync(connectionString, @"
DECLARE @plan VARBINARY(64);
SELECT TOP (1) @plan = h.[plan_handle]
FROM (
    SELECT TOP (1) [plan_handle], [last_execution_time]
    FROM sys.dm_exec_procedure_stats WITH (NOLOCK)
    WHERE sql_handle = @handle
    ORDER BY [last_execution_time] DESC
    UNION ALL
    SELECT TOP (1) [plan_handle], [last_execution_time]
    FROM sys.dm_exec_query_stats WITH (NOLOCK)
    WHERE sql_handle = @handle
    ORDER BY [last_execution_time] DESC
) AS h
ORDER BY h.[last_execution_time] DESC
OPTION (RECOMPILE);

DECLARE @text NVARCHAR(MAX);
IF @plan IS NULL SELECT @text = text FROM sys.dm_exec_sql_text(@handle) OPTION (RECOMPILE);

IF @text IS NOT NULL
    SELECT TOP (1) @plan = cp.[plan_handle]
    FROM sys.dm_exec_cached_plans AS cp WITH (NOLOCK)
    CROSS APPLY sys.dm_exec_sql_text(cp.[plan_handle]) AS t
    WHERE cp.[cacheobjtype] = 'Compiled Plan' AND t.[text] = @text
    OPTION (RECOMPILE);

SELECT p.[query_plan]
FROM sys.dm_exec_text_query_plan(@plan, @start, @end) AS p
WHERE @plan IS NOT NULL
OPTION (RECOMPILE);", sqlHandle, start, end, timeoutSeconds, ct);

        private static async Task<string> ReadPlanAsync(string connectionString, string sql, byte[] handle, int start, int end,
            int timeoutSeconds, CancellationToken ct)
        {
            using (var conn = await PlanSource.OpenAsync(connectionString, ct).ConfigureAwait(false))
            {
                using (var cmd = PlanSource.Command(conn, sql, timeoutSeconds, ct))
                {
                    cmd.Parameters.Add("@handle", SqlDbType.VarBinary, 64).Value = handle;
                    cmd.Parameters.AddWithValue("@start", start);
                    cmd.Parameters.AddWithValue("@end", end);
                    // The plan, megabytes, as PlanSource reads one
                    using (var reader = await cmd.ExecuteReaderAsync(PlanSource.LargeValues, ct).ConfigureAwait(false))
                        return await reader.ReadAsync(ct).ConfigureAwait(false) && !reader.IsDBNull(0) ? reader.GetString(0) : null;
                }
            }
        }

        #endregion
    }
}
