using ExecutionPlan.Core;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace ExecutionPlan.Viewer
{
    // Index of a table or view as its database tells it (IndexSource), figures summed over the partitions; null where
    // the server has none (a heap's name, usage of an index nobody used since the start)
    public sealed class ServerIndex
    {
        public string Database; // DB_NAME()
        public int ObjectId;
        public string Name, Columns, Includes, Type, Filter;
        // UncompressedMb: the partitions without compression, not the size the index would have
        public decimal? SizeMb, UncompressedMb, UnusedMb;
        public long? Rows, Partitions, Seeks, Scans, Lookups, Updates;
        public DateTime? LastRead, LastWrite;
        public bool IsPrimaryKey, IsUnique, IsDisabled;
    }

    // What a Refresh of the Indexes panel read: indexes of each object found, by its plan name (IndexSource.NameOf);
    // objects not found (none such, no access, database offline); the errors of queries that failed
    public sealed class IndexesRead
    {
        public readonly Dictionary<string, List<ServerIndex>> Indexes = new Dictionary<string, List<ServerIndex>>(StringComparer.OrdinalIgnoreCase);
        public readonly HashSet<string> Missing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public readonly List<string> Errors = new List<string>();
    }

    // Reads the indexes of a plan's tables and views: first the ids (OBJECT_ID of three-part names, the database online
    // and open to the login), kept for the server so a later Refresh asks only for new names, then the indexes of
    // GroupSize objects a query, a database at a time
    // Queries are OPTION (RECOMPILE), read uncommitted, wait for a lock LockTimeout at most and run for the dialog's
    // Command Timeout at most. Cancelling the token aborts them
    public static class IndexSource
    {
        #region Names and limits

        private const int LockTimeout = 5000; // ms
        private const int GroupSize = 32;

        // The ids found, by the server (its Data Source) and the object's name
        private static readonly ConcurrentDictionary<string, int> Ids = new ConcurrentDictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        // Name an object is asked by and known by: [database].[schema].[object] as the plan writes it; null for one not
        // asked about: without a database (a function's result), a temporary table ([tempdb]...[#t]) or the server's
        // own ([sys]: Query Store's plan_persist_* tables, system views' internal ones)
        public static string NameOf(PlanObject o) =>
            string.IsNullOrEmpty(o.Database) || string.IsNullOrEmpty(o.Table)
            || o.Table.StartsWith("[#", StringComparison.Ordinal) && string.Equals(o.Database, "[tempdb]", StringComparison.OrdinalIgnoreCase)
            || string.Equals(o.Schema, "[sys]", StringComparison.OrdinalIgnoreCase)
                ? null : o.Database + "." + o.Schema + "." + o.Table;

        #endregion

        #region Reading

        // The indexes of the objects (each name once)
        public static async Task<IndexesRead> ReadAsync(string connectionString, IEnumerable<PlanObject> objects, int timeoutSeconds, CancellationToken ct = default(CancellationToken))
        {
            var names = objects.Select(NameOf).Where(n => n != null).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var server = new SqlConnectionStringBuilder(connectionString).DataSource + "|";
            var read = new IndexesRead();
            if (names.Count == 0) return read;
            using (var conn = await PlanSource.OpenAsync(connectionString, ct).ConfigureAwait(false))
            {
                await ExecuteAsync(conn, timeoutSeconds, "SET NOCOUNT ON; SET ARITHABORT ON; SET NUMERIC_ROUNDABORT OFF; SET LOCK_TIMEOUT " + LockTimeout
                    + "; SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED;", ct).ConfigureAwait(false);

                var ask = names.Where(n => !Ids.ContainsKey(server + n)).ToList();
                if (ask.Count > 0)
                    foreach (var (name, id) in await IdsAsync(conn, ask, timeoutSeconds, ct).ConfigureAwait(false))
                        if (id.HasValue) Ids[server + name] = id.Value;

                foreach (var name in names) if (!Ids.ContainsKey(server + name)) read.Missing.Add(name);
                foreach (var db in names.Where(n => !read.Missing.Contains(n)).GroupBy(n => n.Substring(0, DatabaseLength(n)), StringComparer.OrdinalIgnoreCase))
                {
                    var list = db.ToList();
                    try
                    {
                        conn.ChangeDatabase(Unquote(db.Key));
                        for (var at = 0; at < list.Count; at += GroupSize)
                        {
                            var group = list.Skip(at).Take(GroupSize).Select(n => (Name: n, Id: Ids[server + n])).ToList();
                            var rows = await IndexesAsync(conn, group.Select(g => g.Id), timeoutSeconds, ct).ConfigureAwait(false);
                            foreach (var g in group)
                            {
                                var of = rows.Where(r => r.ObjectId == g.Id).ToList();
                                // None: the object is gone since its id was read (or another has it): asked by name next time
                                if (of.Count == 0) Ids.TryRemove(server + g.Name, out _);
                                read.Indexes[g.Name] = of;
                            }
                        }
                    }
                    // The database's next groups would fail alike (offline, no access): told once, the next database is read
                    catch (SqlException ex) when (!ct.IsCancellationRequested)
                    {
                        read.Errors.Add(db.Key + ": " + ex.Message);
                        if (conn.State != System.Data.ConnectionState.Open) return read;
                    }
                }
            }
            return read;
        }

        // The length of the database part of a name ([a]]b].[dbo].[t]: 6), its brackets' escapes ("]]") skipped
        private static int DatabaseLength(string name)
        {
            if (name[0] != '[') return name.IndexOf('.');
            for (var i = 1; i < name.Length; i++)
                if (name[i] == ']') { if (i + 1 < name.Length && name[i + 1] == ']') i++; else return i + 1; }
            return name.Length;
        }

        // [a]]b] is a]b; a bare name is itself
        private static string Unquote(string name) =>
            name.Length >= 2 && name[0] == '[' && name[name.Length - 1] == ']' ? name.Substring(1, name.Length - 2).Replace("]]", "]") : name;

        private static string Literal(string s) => "N'" + s.Replace("'", "''") + "'";

        private static async Task ExecuteAsync(SqlConnection conn, int timeoutSeconds, string sql, CancellationToken ct)
        {
            using (var cmd = PlanSource.Command(conn, sql, timeoutSeconds, ct))
                await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        // The ids of the names; null where the object is not there for the login (or its database is not)
        private static async Task<List<(string Name, int? Id)>> IdsAsync(SqlConnection conn, List<string> names, int timeoutSeconds, CancellationToken ct)
        {
            var sql = new StringBuilder(@"
SELECT [object_name] = t.[object_name]
     , [object_id]   = CASE WHEN EXISTS(
                               SELECT 1
                               FROM sys.databases AS d WITH(NOLOCK)
                               WHERE d.[state] = 0
                                   AND ISNULL(HAS_DBACCESS(d.[name]), 0) = 1
                                   AND d.database_id = DB_ID(t.[db_name])
                           ) THEN OBJECT_ID(t.[object_name]) END
FROM (
    VALUES
");
            for (var i = 0; i < names.Count; i++)
                sql.Append(i == 0 ? "          (" : "        , (").Append(Literal(Unquote(names[i].Substring(0, DatabaseLength(names[i])))))
                   .Append(", ").Append(Literal(names[i])).Append(")\r\n");
            sql.Append(") AS t([db_name], [object_name])\r\nOPTION (RECOMPILE);");
            using (var cmd = PlanSource.Command(conn, sql.ToString(), timeoutSeconds, ct))
            using (var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false))
            {
                var ids = new List<(string, int?)>();
                while (await reader.ReadAsync(ct).ConfigureAwait(false))
                    ids.Add((reader.GetString(0), reader.IsDBNull(1) ? (int?)null : reader.GetInt32(1)));
                return ids;
            }
        }

        #endregion

        #region Indexes

        // The indexes of the objects of the connection's database (the query of the Indexes panel's design, as given)
        private const string IndexesSql = @"
SELECT [db_name]              = DB_NAME()
     , [object_id]            = i.[object_id]
     , [index_name]           = i.[name]
     , [index_columns]        = STUFF((
                                    SELECT ', ' + QUOTENAME(COL_NAME(ic.[object_id], ic.[column_id]))
                                    FROM sys.index_columns AS ic WITH (NOLOCK)
                                    WHERE ic.[object_id] = i.[object_id]
                                        AND ic.[index_id] = i.[index_id]
                                        AND ic.[is_included_column] = 0
                                    ORDER BY ic.[key_ordinal]
                                    FOR XML PATH('')
                                ) , 1, 2, '')
     , [includes]             = STUFF((
                                    SELECT ', ' + QUOTENAME(COL_NAME(ic.[object_id], ic.[column_id]))
                                    FROM sys.index_columns AS ic WITH (NOLOCK)
                                    WHERE ic.[object_id] = i.[object_id]
                                        AND ic.[index_id] = i.[index_id]
                                        AND ic.[is_included_column] = 1
                                        AND i.[type] <> 5
                                    ORDER BY ic.[index_column_id]
                                    FOR XML PATH('')
                                ) , 1, 2, '')
     , [index_type]           = i.[type_desc]
     , [size_mb]              = p.[size_mb]
     , [uncompressed_size_mb] = p.[uncompressed_size_mb]
     , [unused_space_mb]      = p.[unused_space_mb]
     , [row_count]            = p.[row_count]
     , [partition_count]      = p.[partition_count]
     , [total_seeks]          = us.[user_seeks]
     , [total_scans]          = us.[user_scans]
     , [total_lookups]        = us.[user_lookups]
     , [total_updates]        = us.[user_updates]
     , [last_read]            = (
                                    SELECT MAX(t.[last_action])
                                    FROM (
                                             VALUES (us.[last_user_seek])
                                                  , (us.[last_user_scan])
                                                  , (us.[last_user_lookup])
                                         ) t ([last_action])
                                )
     , [last_write]           = us.[last_user_update]
     , [is_pk]                = ISNULL(i.[is_primary_key], 0)
     , [is_unique]            = ISNULL(i.[is_unique], 0)
     , [is_disabled]          = ISNULL(i.[is_disabled], 0)
     , [filter_definition]    = i.[filter_definition]
FROM sys.indexes AS i WITH (NOLOCK)
LEFT JOIN (
    SELECT [object_id]            = p.[object_id]
         , [index_id]             = p.[index_id]
         , [partition_count]      = COUNT_BIG(DISTINCT p.[partition_id])
         , [size_mb]              = CAST(SUM(a.[total_pages]) * 8. / 1024 AS DECIMAL(32, 2))
         , [uncompressed_size_mb] = CAST(SUM(CASE WHEN p.[data_compression] = 0 THEN a.[total_pages] ELSE 0 END) * 8. / 1024 AS DECIMAL(32, 2))
         , [unused_space_mb]      = CAST(SUM(a.[total_pages] - a.[used_pages]) * 8. / 1024 AS DECIMAL(32, 2))
         , [row_count]            = SUM(CASE WHEN a.[type] = 1 THEN p.[rows] END)
    FROM sys.partitions       AS p WITH (NOLOCK)
    JOIN sys.allocation_units AS a WITH (NOLOCK) ON p.[partition_id] = a.[container_id]
    WHERE p.[object_id] IN ({0})
    GROUP BY p.[object_id]
           , p.[index_id]
) AS p ON p.[object_id] = i.[object_id] AND p.[index_id] = i.[index_id]
LEFT JOIN sys.dm_db_index_usage_stats AS us ON us.[index_id] = i.[index_id]
                                           AND i.[object_id] = us.[object_id]
                                           AND us.[database_id] = DB_ID()
WHERE i.[object_id] in ({0})
   AND i.[type] NOT IN (3, 4)
   AND i.[is_hypothetical] = 0
OPTION (RECOMPILE, MAXDOP 1);";

        private static async Task<List<ServerIndex>> IndexesAsync(SqlConnection conn, IEnumerable<int> ids, int timeoutSeconds, CancellationToken ct)
        {
            var sql = string.Format(IndexesSql, string.Join(", ", ids.Select(id => id.ToString(System.Globalization.CultureInfo.InvariantCulture))));
            using (var cmd = PlanSource.Command(conn, sql, timeoutSeconds, ct))
            using (var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false))
            {
                string Text(int i) => r.IsDBNull(i) ? null : r.GetString(i);
                decimal? Dec(int i) => r.IsDBNull(i) ? (decimal?)null : r.GetDecimal(i);
                long? Long(int i) => r.IsDBNull(i) ? (long?)null : Convert.ToInt64(r.GetValue(i));
                DateTime? Date(int i) => r.IsDBNull(i) ? (DateTime?)null : r.GetDateTime(i);
                bool Flag(int i) => !r.IsDBNull(i) && Convert.ToBoolean(r.GetValue(i));
                var rows = new List<ServerIndex>();
                while (await r.ReadAsync(ct).ConfigureAwait(false))
                    rows.Add(new ServerIndex
                    {
                        Database = Text(0),
                        ObjectId = r.GetInt32(1),
                        Name = Text(2),
                        Columns = Text(3),
                        Includes = Text(4),
                        Type = Text(5),
                        SizeMb = Dec(6),
                        UncompressedMb = Dec(7),
                        UnusedMb = Dec(8),
                        Rows = Long(9),
                        Partitions = Long(10),
                        Seeks = Long(11),
                        Scans = Long(12),
                        Lookups = Long(13),
                        Updates = Long(14),
                        LastRead = Date(15),
                        LastWrite = Date(16),
                        IsPrimaryKey = Flag(17),
                        IsUnique = Flag(18),
                        IsDisabled = Flag(19),
                        Filter = Text(20),
                    });
                return rows;
            }
        }

        #endregion
    }
}
