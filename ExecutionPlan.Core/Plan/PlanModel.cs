using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace ExecutionPlan.Core
{
    #region The plan

    // Parsed ShowPlanXML document: statements, each with an operator tree. Built by PlanParser, read-only afterwards
    public sealed class PlanDocument
    {
        internal readonly List<PlanStatement> MutableStatements = new List<PlanStatement>();

        // ShowPlanXML/@Build (SQL Server build that produced the plan)
        public string Build { get; internal set; }
        // ShowPlanXML/@ClusteredMode: a plan of a distributed (clustered) engine; null when the plan leaves it out
        public bool? ClusteredMode { get; internal set; }
        // SQL Server that produced the plan: "SQL Server 2019 (15.0.4470.1)", "SQL Server build 99.0.1.1" for an unknown major version; null without a Build
        public string SqlServerVersion
        {
            get
            {
                if (string.IsNullOrWhiteSpace(Build)) return null;
                var name = SqlServerName(Build);
                return name == null ? "SQL Server build " + Build : name + " (" + Build + ")";
            }
        }

        // Release name of a build ("15.0.4470.1" -> "SQL Server 2019"); null when the major version is unknown
        public static string SqlServerName(string build)
        {
            if (string.IsNullOrWhiteSpace(build)) return null;
            var parts = build.Split('.');
            if (!int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var major)) return null;
            int minor = 0;
            if (parts.Length > 1) int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out minor);
            switch (major)
            {
                case 8: return "SQL Server 2000";
                case 9: return "SQL Server 2005";
                case 10: return minor >= 50 ? "SQL Server 2008 R2" : "SQL Server 2008";
                case 11: return "SQL Server 2012";
                case 12: return "SQL Server 2014";
                case 13: return "SQL Server 2016";
                case 14: return "SQL Server 2017";
                case 15: return "SQL Server 2019";
                case 16: return "SQL Server 2022";
                case 17: return "SQL Server 2025";
                default: return null;
            }
        }
        // The statements in document order; PlanStatement.Index is the position in this list
        public IReadOnlyList<PlanStatement> Statements => MutableStatements;

        // Every operator of every statement
        public IEnumerable<PlanOperator> AllOperators => Statements.SelectMany(s => s.Operators);

        // Statements grouped by batch, in batch order. Grouped once: the model is immutable
        public IReadOnlyList<IGrouping<int, PlanStatement>> Batches =>
            _batches ?? (_batches = Statements.GroupBy(s => s.BatchIndex).OrderBy(g => g.Key).ToList());
        private IReadOnlyList<IGrouping<int, PlanStatement>> _batches;

        // At least one statement has runtime counters. Settled by the parser (ComputeTotals), the lazy branch is a fallback; Totals and Batches are computed on first use
        public bool IsActual => _isActual ?? (_isActual = Statements.Any(s => s.IsActual)).Value;
        private bool? _isActual;

        // Settles IsActual while the parser is still the only one holding the document
        internal void ComputeTotals()
        {
            _isActual = Statements.Any(s => s.IsActual);
        }

        // Totals over the whole plan: a status bar's or an overview's one line per plan. Computed once
        public StatementGroupSummary Totals => _totals ?? (_totals = StatementGroupSummary.For(Statements));
        private StatementGroupSummary _totals;
    }

    #endregion

    #region Optimizer and memory

    // OptimizerHardwareDependentProperties of a QueryPlan: memory grant (KB) and cached pages the optimizer counted on, its degree of parallelism, compile memory (KB)
    public sealed class OptimizerHardware
    {
        public long? EstimatedAvailableMemoryGrant { get; internal set; }
        public long? EstimatedPagesCached { get; internal set; }
        public int? EstimatedAvailableDegreeOfParallelism { get; internal set; }
        public long? MaxCompileMemory { get; internal set; }
    }

    // MemoryGrantInfo of a QueryPlan; all figures in KB, GrantWaitTime in ms
    public sealed class MemoryGrantInfo
    {
        // @SerialRequiredMemory
        public long? SerialRequiredMemory { get; internal set; }
        // @SerialDesiredMemory
        public long? SerialDesiredMemory { get; internal set; }
        // @RequiredMemory
        public long? RequiredMemory { get; internal set; }
        // @DesiredMemory
        public long? DesiredMemory { get; internal set; }
        // @RequestedMemory
        public long? RequestedMemory { get; internal set; }
        // @GrantWaitTime in ms (the schema says seconds, the server writes ms)
        public long? GrantWaitTime { get; internal set; }
        // @GrantedMemory
        public long? GrantedMemory { get; internal set; }
        // @MaxUsedMemory
        public long? MaxUsedMemory { get; internal set; }
        // @MaxQueryMemory
        public long? MaxQueryMemory { get; internal set; }
        // @LastRequestedMemory
        public long? LastRequestedMemory { get; internal set; }
        // @IsMemoryGrantFeedbackAdjusted, a state rather than a flag: "No: First Execution", "Yes: Adjusting", "Yes: Stable"
        public string MemoryGrantFeedbackAdjusted { get; internal set; }
    }

    #endregion

    #region What a statement carries

    // One TraceFlags/TraceFlag entry: a trace flag that was on when the plan was compiled or ran
    public sealed class PlanTraceFlag
    {
        // @Value, the flag number (3226, 4199, ...)
        public int Value { get; internal set; }
        // @Scope: Global or Session
        public string Scope { get; internal set; }
        // "3226 (Global)"
        public override string ToString() => Value.ToString(CultureInfo.InvariantCulture) + (string.IsNullOrEmpty(Scope) ? "" : " (" + Scope + ")");
    }

    // An OptimizerStatsUsage/StatisticsInfo: statistics the optimizer used and their state when the plan was compiled
    public sealed class StatisticsInfo
    {
        // @Database, bracketed
        public string Database { get; internal set; }
        // @Schema, bracketed
        public string Schema { get; internal set; }
        // @Table, bracketed
        public string Table { get; internal set; }
        // @Statistics, bracketed: the name of the statistics object (an index name, _WA_Sys_... for auto-created ones)
        public string Statistics { get; internal set; }
        // @ModificationCount: rows modified since the statistics were last updated
        public long? ModificationCount { get; internal set; }
        // @SamplingPercent: share of the rows the last update sampled (100 = FULLSCAN)
        public double? SamplingPercent { get; internal set; }
        // @LastUpdate as written by the server (local time of the server, no zone); null when absent or unreadable
        public DateTime? LastUpdate { get; internal set; }
    }

    // A ParameterList/ColumnReference: a parameter with the value the plan was compiled for and the one it ran with
    public sealed class PlanParameter
    {
        // @Column: the parameter name with its "@"
        public string Name { get; internal set; }
        // @ParameterDataType, e.g. "datetime", "int"; null in older plans
        public string DataType { get; internal set; }
        // @ParameterCompiledValue as the plan writes it ('2026-09-10 10:00:00.000', (13597)); null when not compiled for one
        public string CompiledValue { get; internal set; }
        // @ParameterRuntimeValue; null in an estimated plan
        public string RuntimeValue { get; internal set; }
        // Both values known and different: compiled for other values than it ran with (parameter sniffing territory)
        public bool Differs => CompiledValue != null && RuntimeValue != null && CompiledValue != RuntimeValue;
    }

    // A predicate of a Dispatcher: OptionalParameterPredicate (SQL Server 2025: the plan for a parameter that is or is not NULL) 
    // or ParameterSensitivePredicate (SQL Server 2022: the plan for a range of rows a value selects, by the statistics named)
    public sealed class DispatcherPredicate
    {
        internal readonly List<StatisticsInfo> MutableStatistics = new List<StatisticsInfo>();

        // "Optional Parameter" or "Parameter Sensitive"; the element's name for a kind a newer schema adds
        public string Kind { get; internal set; }
        // Predicate/ScalarOperator/@ScalarString, e.g. "[@cust] IS NULL"
        public string Predicate { get; internal set; }
        // ParameterSensitivePredicate/@LowBoundary and @HighBoundary; null for another kind
        public double? LowBoundary { get; internal set; }
        public double? HighBoundary { get; internal set; }
        // ParameterSensitivePredicate/StatisticsInfo: the statistics the boundaries come from
        public IReadOnlyList<StatisticsInfo> Statistics => MutableStatistics;
    }

    // One WaitStats/Wait entry of an actual plan
    public sealed class PlanWait
    {
        // @WaitType, e.g. CXPACKET
        public string WaitType { get; internal set; }
        // @WaitTimeMs
        public long WaitTimeMs { get; internal set; }
        // @WaitCount
        public long WaitCount { get; internal set; }
    }

    #endregion

    #region Warnings

    // A warning of a statement or an operator: from the XML, or derived (PlanRules)
    public sealed class PlanWarning
    {
        // The statement the warning belongs to
        public PlanStatement Statement { get; internal set; }
        // StatementId of that statement
        public int StatementId { get; internal set; }
        // NodeId of the operator; null for statement-level warnings
        public int? NodeId { get; internal set; }
        // Operator's name as in the grids (PlanOperator.DisplayName); null for a statement's warning. Looked up when
        // asked: the XML's warnings come before the operator says it is a lookup
        public string Operator => NodeId is int node ? Statement?.Operator(node)?.DisplayName : null;
        // The XML element or attribute name; for a derived warning its rule's name (PlanRules)
        public string Type { get; internal set; }
        // Raw attribute dump of the XML warning (the message text for derived ones)
        public string Details { get; internal set; }
        // Human-readable text in SSMS / Plan Explorer wording
        public string Message { get; internal set; }
        // Not in the XML: PlanRules worked it out from the counters, the text or the shape of the plan
        public bool Derived { get; internal set; }
        // Labels of the tooltip's figures the warning rests on ("Actual Rows Read"): marked there, to be found at a glance. Empty when there are none
        public IReadOnlyList<string> Evidence { get; internal set; } = NoEvidence;

        private static readonly string[] NoEvidence = Array.Empty<string>();
    }

    #endregion

    #region Objects and missing indexes

    // The Object element of a scan / seek / update operator
    public sealed class PlanObject
    {
        // @Database, bracketed
        public string Database { get; internal set; }
        // @Schema, bracketed
        public string Schema { get; internal set; }
        // @Table, bracketed
        public string Table { get; internal set; }
        // @Index, bracketed; null for heaps
        public string Index { get; internal set; }
        // @Alias
        public string Alias { get; internal set; }
        // @IndexKind (Clustered, NonClustered, Heap, ...)
        public string IndexKind { get; internal set; }
        // RowStore / ColumnStore when the Object element says so (insert / update targets)
        public string Storage { get; internal set; }
        // @Filtered (a filtered index), as the plan writes it; null when it does not
        public string Filtered { get; internal set; }
        // @Server: the linked server the object is on; null for a local one
        public string Server { get; internal set; }
        // As the plan writes them: @CloneAccessScope (a distributed engine's), the online index build's index and mapping index, the work table of a graph query's SHORTEST_PATH
        public string CloneAccessScope { get; internal set; }
        public string OnlineInbuildIndex { get; internal set; }
        public string OnlineIndexBuildMappingIndex { get; internal set; }
        public string GraphWorkTableType { get; internal set; }
        public string GraphWorkTableIdentifier { get; internal set; }
    }

    // One MissingIndex suggestion with the impact of its group
    public sealed class MissingIndex
    {
        internal readonly List<string> MutableEqualityColumns = new List<string>();
        internal readonly List<string> MutableInequalityColumns = new List<string>();
        internal readonly List<string> MutableIncludeColumns = new List<string>();

        // StatementId of the statement the suggestion belongs to
        public int StatementId { get; internal set; }
        // MissingIndexGroup/@Impact in percent
        public double Impact { get; internal set; }
        // @Database, bracketed
        public string Database { get; internal set; }
        // @Schema, bracketed
        public string Schema { get; internal set; }
        // @Table, bracketed
        public string Table { get; internal set; }
        // Columns of the EQUALITY group
        public IReadOnlyList<string> EqualityColumns => MutableEqualityColumns;
        // Columns of the INEQUALITY group
        public IReadOnlyList<string> InequalityColumns => MutableInequalityColumns;
        // Columns of the INCLUDE group
        public IReadOnlyList<string> IncludeColumns => MutableIncludeColumns;

        // A ready-to-run CREATE NONCLUSTERED INDEX statement with a generated name
        public string CreateStatement
        {
            get
            {
                var keys = EqualityColumns.Concat(InequalityColumns).ToList();
                var name = "IX_" + Strip(Table) + "_" + string.Join("_", keys.Select(Strip));
                if (name.Length > 120) name = name.Substring(0, 120);

                var sb = new StringBuilder();
                sb.Append("CREATE NONCLUSTERED INDEX [").Append(name).Append("]\n    ON ")
                  .Append(Database).Append('.').Append(Schema).Append('.').Append(Table)
                  .Append(" (").Append(string.Join(", ", keys)).Append(')');
                if (IncludeColumns.Count > 0)
                    sb.Append("\n    INCLUDE (").Append(string.Join(", ", IncludeColumns)).Append(')');
                sb.Append(';');
                return sb.ToString();
            }
        }

        // Suggestion on one line in SSMS wording: "Missing Index (Impact 95.8%): CREATE NONCLUSTERED INDEX [IX_...] ON
        // [db].[schema].[table] ([keys]) INCLUDE ([columns])"
        public string HeaderLine =>
            "Missing Index (Impact " + Impact.ToString("0.#", CultureInfo.InvariantCulture) + "%): "
            + CreateStatement.Replace("\n    ", " ").TrimEnd(';');

        private static string Strip(string s) => (s ?? "").Trim('[', ']').Replace(' ', '_');
    }

    #endregion
}
