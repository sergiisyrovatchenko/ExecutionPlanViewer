using ExecutionPlan.Core; // PlanParser.Ns (ExecutionPlan.Core)
using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace ExecutionPlan.Viewer
{
    public enum PlanMode
    {
        // SET SHOWPLAN_XML ON: query is compiled, not executed
        Estimated,
        // SET STATISTICS XML ON: query is executed, plan contains runtime counters
        Actual
    }

    // Retrieves showplan XML from a SQL Server instance: no thread waits while the server works; reading a plan's value
    // holds a pool thread (LargeValues)
    public static class PlanSource
    {
        #region Connection

        // What the server sees as the program of every query of ours (Profiler, sys.dm_exec_sessions.program_name)
        internal const string ApplicationName = "ExecutionPlan.Viewer";

        // Opened connection for every server source (PlanSource, ExecutionStatsSource, IndexSource), named as ours
        // unless its string names another program; cancelling the token aborts the attempt
        internal static async Task<SqlConnection> OpenAsync(string connectionString, CancellationToken ct)
        {
            var named = new SqlConnectionStringBuilder(connectionString);
            if (named.ApplicationName == new SqlConnectionStringBuilder().ApplicationName) named.ApplicationName = ApplicationName;
            var conn = new SqlConnection(named.ConnectionString);
            try { await conn.OpenAsync(ct).ConfigureAwait(false); }
            catch { conn.Dispose(); throw; }
            return conn;
        }

        // Command the token stops (SqlCommand.Cancel: the server stops it, the await of its reader ends) as long as the
        // command lives: the registration goes with it
        internal static SqlCommand Command(SqlConnection conn, string sql, int timeoutSeconds, CancellationToken ct)
        {
            var cmd = new SqlCommand(sql, conn) { CommandTimeout = timeoutSeconds };
            var stop = ct.Register(() => { try { cmd.Cancel(); } catch (Exception) { } });
            cmd.Disposed += (s, e) => stop.Dispose();
            return cmd;
        }

        // Opens a connection and closes it: the dialog's Connect, before it is remembered. Cancelling the token aborts it
        public static async Task CheckConnectionAsync(string connectionString, CancellationToken ct = default(CancellationToken))
        {
            using (await OpenAsync(connectionString, ct).ConfigureAwait(false)) { }
        }

        // Databases the login can open (online, HAS_DBACCESS), the system ones first, each group by name, for the
        // dialog's Database Name. Cancelling the token aborts it
        public static async Task<string[]> GetDatabasesAsync(string connectionString, CancellationToken ct = default(CancellationToken))
        {
            const string sql = "SELECT name FROM sys.databases WITH (NOLOCK) WHERE state = 0 AND HAS_DBACCESS(name) = 1 ORDER BY CASE WHEN database_id <= 4 THEN 0 ELSE 1 END, name OPTION (RECOMPILE)";
            using (var conn = await OpenAsync(connectionString, ct).ConfigureAwait(false))
            {
                using (var cmd = Command(conn, sql, 15, ct))
                using (var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false))
                {
                    var names = new List<string>();
                    while (await reader.ReadAsync(ct).ConfigureAwait(false)) names.Add(reader.GetString(0));
                    return names.ToArray();
                }
            }
        }

        #endregion

        #region Getting a plan

        // Runs the script in the requested mode and returns the (merged) showplan XML. Cut into batches by GO lines as
        // Management Studio does; "GO 10" runs the batch before it ten times (Actual: each run is a batch of the plan).
        // A failed batch is the last one run: the plans received by then come with its error (null: none), without any the
        // error is thrown. Cancelling the token aborts the connection attempt or the command and throws OperationCanceledException
        public static async Task<(string Xml, string Error)> GetPlanAsync(string connectionString, string query, PlanMode mode, int timeoutSeconds, CancellationToken ct = default(CancellationToken))
        {
            if (string.IsNullOrWhiteSpace(query))
                throw new ArgumentException("Query is empty.", nameof(query));

            // A session of its own: a pooled one keeps the isolation level of its last user (IndexSource's READ UNCOMMITTED),
            // and a transaction the script leaves open would hold its locks in the pool
            var own = new SqlConnectionStringBuilder(connectionString) { Pooling = false }.ConnectionString;
            using (var conn = await OpenAsync(own, ct).ConfigureAwait(false))
            {
                ct.ThrowIfCancellationRequested();
                var batches = SplitBatches(query);
                var docs = new List<string>();
                string error = null;

                switch (mode)
                {
                    case PlanMode.Estimated:
                        await ExecAsync(conn, "SET SHOWPLAN_XML ON", ct).ConfigureAwait(false);
                        // Compiled only: a repeat would give the same plan again, so each batch runs once
                        try
                        {
                            for (var b = 0; b < batches.Count && error == null; b++)
                                error = await ReadPlansAsync(conn, batches[b].Text, docs, timeoutSeconds, ct).ConfigureAwait(false);
                        }
                        finally { await TryExecAsync(conn, "SET SHOWPLAN_XML OFF").ConfigureAwait(false); }
                        break;

                    case PlanMode.Actual:
                        var runs = new List<(int Batch, int Run, string Xml)>();
                        await ExecAsync(conn, "SET STATISTICS XML ON", ct).ConfigureAwait(false);
                        try
                        {
                            for (var b = 0; b < batches.Count; b++)
                                for (var run = 0; run < batches[b].Count && error == null; run++)
                                {
                                    var plans = new List<string>();
                                    error = await ReadPlansAsync(conn, batches[b].Text, plans, timeoutSeconds, ct).ConfigureAwait(false);
                                    runs.AddRange(plans.Select(xml => (b, run, xml)));
                                }
                        }
                        finally { await TryExecAsync(conn, "SET STATISTICS XML OFF").ConfigureAwait(false); }
                        docs.AddRange(await WithWrittenTextAsync(conn, batches, runs, timeoutSeconds, ct).ConfigureAwait(false));
                        break;
                }

                // USE or CREATE TABLE before the failed batch: a document without a plan, only the error to tell
                if (docs.Count == 0 || error != null && !docs.Any(d => d.Contains("<QueryPlan")))
                    throw new InvalidOperationException(error ?? "The server returned no showplan XML.");

                return (docs.Count == 1 ? docs[0] : ShowplanXml.Merge(docs), error);
            }
        }

        // "GO" or "GO 10" alone on a line, a -- comment after it allowed: batch separator of Management Studio and sqlcmd
        private static readonly Regex Separator = new Regex(@"^\s*GO(?:\s+(\d+))?\s*(?:--.*)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        // Cuts the script into the batches a client sends, each with its repeat count; blank ones are dropped. A GO
        // inside a string, a quoted name or a block comment is text
        public static List<(string Text, int Count)> SplitBatches(string script)
        {
            var batches = new List<(string Text, int Count)>();
            var text = new StringBuilder();
            var open = '\0'; // The closing quote or bracket of the literal the line ends inside
            var comments = 0; // Block comments nest in T-SQL

            foreach (var line in script.Split('\n'))
            {
                var separator = Separator.Match(line.TrimEnd('\r'));
                if (open == '\0' && comments == 0 && separator.Success)
                {
                    var count = separator.Groups[1].Value;
                    Add(count.Length == 0 ? 1 : int.TryParse(count, out var n) && n > 0 ? n : throw new ArgumentException("Invalid batch count: " + line.Trim()));
                    continue;
                }

                for (var i = 0; i < line.Length; i++)
                {
                    var c = line[i];
                    var next = i + 1 < line.Length ? line[i + 1] : '\0';
                    if (comments > 0)
                    {
                        if (c == '*' && next == '/') { comments--; i++; }
                        else if (c == '/' && next == '*') { comments++; i++; }
                    }
                    else if (open != '\0')
                    {
                        if (c == open) { if (next == open) i++; else open = '\0'; } // A doubled quote is the quote itself
                    }
                    else if (c == '-' && next == '-') break; // The rest of the line is a comment
                    else if (c == '/' && next == '*') { comments++; i++; }
                    else if (c == '\'' || c == '"') open = c;
                    else if (c == '[') open = ']';
                }
                text.Append(line).Append('\n');
            }
            Add(1);

            if (batches.Count == 0)
                throw new ArgumentException("Query is empty.", nameof(script));
            return batches;

            void Add(int count)
            {
                if (!string.IsNullOrWhiteSpace(text.ToString())) batches.Add((text.ToString(), count));
                text.Clear();
            }
        }

        private static async Task ExecAsync(SqlConnection conn, string sql, CancellationToken ct)
        {
            using (var cmd = new SqlCommand(sql, conn))
                await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        // Cleanup after a cancelled or failed batch: the connection may be unusable, which is fine
        private static async Task TryExecAsync(SqlConnection conn, string sql)
        {
            try { if (conn.State == ConnectionState.Open) await ExecAsync(conn, sql, CancellationToken.None).ConfigureAwait(false); }
            catch (SqlException) { }
            catch (InvalidOperationException) { }
        }

        #endregion

        #region Reading the result

        // The one column SHOWPLAN_XML and STATISTICS XML return a statement's plan in (the same name since SQL Server
        // 2005), known by it: one column, the name in any case
        private const string ShowplanColumn = "Microsoft SQL Server 2005 XML Showplan";

        // A plan is one value of megabytes. ReadAsync of System.Data.SqlClient reads a buffered value again from its
        // start on every network packet: quadratic, a 2.9 MB plan took 6 s of CPU, a 37 MB one (1,603 operators deep) a
        // quarter of an hour, the server waiting on ASYNC_NETWORK_IO
        // Read sequentially and by GetString (GetFieldValueAsync is as slow): 0.3 s for the 2.9 MB. It blocks the pool
        // thread while it reads, Cancel still ends it
        internal const CommandBehavior LargeValues = CommandBehavior.SequentialAccess;

        // Runs the batch and adds its plans: the result sets of their column only. The query's own rows (an actual
        // plan runs it) are skipped unread, NextResult drains them inside the driver: no value of theirs is made
        // Returns the batch's errors, null for none. The server goes on after most of them (a division by zero), so they
        // are taken as messages and the plans after them are read too; a timeout or a lost connection ends the reading
        private static async Task<string> ReadPlansAsync(SqlConnection conn, string query, List<string> plans, int timeoutSeconds, CancellationToken ct)
        {
            var errors = new List<string>();
            void Told(object sender, SqlInfoMessageEventArgs e) => errors.AddRange(e.Errors.Cast<SqlError>().Where(x => x.Class > 10).Select(x => x.Message));
            conn.InfoMessage += Told;
            conn.FireInfoMessageEventOnUserErrors = true;
            using (var cmd = Command(conn, query, timeoutSeconds, ct))
            {
                try
                {
                    using (var reader = await cmd.ExecuteReaderAsync(LargeValues, ct).ConfigureAwait(false))
                    {
                        do
                        {
                            if (reader.FieldCount != 1 || !string.Equals(reader.GetName(0), ShowplanColumn, StringComparison.OrdinalIgnoreCase)) continue;
                            while (await reader.ReadAsync(ct).ConfigureAwait(false))
                                if (!reader.IsDBNull(0)) plans.Add(reader.GetString(0));
                        } while (await reader.NextResultAsync(ct).ConfigureAwait(false));
                    }
                }
                catch (SqlException ex) { errors.Add(ex.Message); }
                finally
                {
                    conn.FireInfoMessageEventOnUserErrors = false;
                    conn.InfoMessage -= Told;
                }
            }
            ct.ThrowIfCancellationRequested(); // SqlCommand.Cancel surfaces as an error of the batch
            // A loop may repeat one error thousands of times
            return errors.Count == 0 ? null : string.Join(Environment.NewLine, errors.Distinct().Take(10));
        }

        // A statement text with @1, @2 ...: one the server may have parameterized by itself
        private static readonly Regex AutoParameterized = new Regex(@"StatementText=""[^""]*@\d", RegexOptions.CultureInvariant);

        // SET STATISTICS XML gives a statement the server parameterized by itself in that form only: one line, @1, @2
        // ... for the constants. The batch compiled (SHOWPLAN_XML: not run again) has the text as written and the
        // parameterized one apart (ParameterizedText), and the actual plans get both
        // A batch that does not compile on its own (a temporary table it creates) keeps the server's text
        private static async Task<List<string>> WithWrittenTextAsync(SqlConnection conn, List<(string Text, int Count)> batches,
            List<(int Batch, int Run, string Xml)> runs, int timeoutSeconds, CancellationToken ct)
        {
            var result = runs.Select(r => r.Xml).ToList();
            var parameterized = Enumerable.Range(0, runs.Count).Where(i => AutoParameterized.IsMatch(runs[i].Xml)).ToList();
            if (parameterized.Count == 0 || conn.State != ConnectionState.Open) return result; // A failed batch may have lost it

            var ns = PlanParser.Ns;
            var compiled = new Dictionary<int, List<XElement>>();
            await ExecAsync(conn, "SET SHOWPLAN_XML ON", ct).ConfigureAwait(false);
            try
            {
                foreach (var b in parameterized.Select(i => runs[i].Batch).Distinct())
                {
                    var plans = new List<string>();
                    if (await ReadPlansAsync(conn, batches[b].Text, plans, timeoutSeconds, ct).ConfigureAwait(false) == null)
                        compiled[b] = plans.SelectMany(x => XDocument.Parse(x).Descendants(ns + "StmtSimple")).ToList();
                }
            }
            finally { await TryExecAsync(conn, "SET SHOWPLAN_XML OFF").ConfigureAwait(false); }

            // A run of a batch gives a document per statement: the compiled ones are matched once each, in order
            var unmatched = new Dictionary<(int Batch, int Run), List<XElement>>();
            foreach (var i in parameterized)
            {
                if (!compiled.TryGetValue(runs[i].Batch, out var statements)) continue;
                var key = (runs[i].Batch, runs[i].Run);
                if (!unmatched.TryGetValue(key, out var written))
                    unmatched[key] = written = statements.Where(s => s.Attribute("ParameterizedText") != null).ToList();
                var doc = XDocument.Parse(result[i]);
                var changed = false;
                foreach (var st in doc.Descendants(ns + "StmtSimple"))
                {
                    var text = (string)st.Attribute("StatementText");
                    if (text == null || st.Attribute("ParameterizedText") != null) continue;
                    // "(@1 tinyint,@2 tinyint)SELECT ...": the declarations, then the statement's text
                    var source = written.FirstOrDefault(w => ((string)w.Attribute("ParameterizedText")).EndsWith(")" + text, StringComparison.Ordinal));
                    if (source == null) continue;
                    written.Remove(source);
                    // The compiled text of a statement after another starts with the other's ";" and the line break
                    st.SetAttributeValue("StatementText", Regex.Replace((string)source.Attribute("StatementText"), @"^;\s*", ""));
                    st.SetAttributeValue("ParameterizedText", (string)source.Attribute("ParameterizedText"));
                    changed = true;
                }
                if (changed) result[i] = (doc.Declaration != null ? doc.Declaration + Environment.NewLine : "") + doc.ToString(SaveOptions.DisableFormatting);
            }
            return result;
        }

        #endregion
    }
}
