using ExecutionPlan.Core.Text;
using System;
using System.Collections.Generic;
using System.Linq;

namespace ExecutionPlan.Core
{
    // One statement (QueryPlan) of the plan with its operator tree, warnings and missing indexes
    public sealed class PlanStatement
    {
        #region Filled by the parser

        internal readonly List<PlanOperator> MutableOperators = new List<PlanOperator>();
        internal readonly List<PlanWarning> MutableWarnings = new List<PlanWarning>();
        internal readonly List<MissingIndex> MutableMissingIndexes = new List<MissingIndex>();
        internal readonly List<PlanWait> MutableWaits = new List<PlanWait>();
        internal readonly List<PlanParameter> MutableParameters = new List<PlanParameter>();
        internal readonly List<KeyValuePair<string, string>> MutableSetOptions = new List<KeyValuePair<string, string>>();
        internal readonly List<PlanTraceFlag> MutableCompileTimeTraceFlags = new List<PlanTraceFlag>();
        internal readonly List<PlanTraceFlag> MutableRuntimeTraceFlags = new List<PlanTraceFlag>();
        internal readonly List<StatisticsInfo> MutableStatisticsUsed = new List<StatisticsInfo>();
        internal readonly List<KeyValuePair<int, int>> MutableThreadReservations = new List<KeyValuePair<int, int>>();
        internal readonly List<PlanExtra> MutableExtras = new List<PlanExtra>();
        internal readonly List<DispatcherPredicate> MutableDispatcher = new List<DispatcherPredicate>();

        #endregion

        #region The statement

        // The plan this statement belongs to
        public PlanDocument Plan { get; internal set; }
        // 0-based position in PlanDocument.Statements. Unique even when StatementId repeats (a cursor's several QueryPlans), so the diagram keys nodes by it
        public int Index { get; internal set; }
        // 1-based index of the Batch element this statement belongs to
        public int BatchIndex { get; internal set; }
        // Stmt*/@StatementId as written by SQL Server (may repeat inside cursor plans)
        public int StatementId { get; internal set; }
        // For QueryPlans inside a cursor: the Operation type (FetchQuery, PopulateQuery, OpenCursor, ...)
        public string CursorOperation { get; internal set; }
        // CursorPlan/@CursorActualType (Dynamic, FastForward, Keyset, SnapShot) when the statement declares a cursor
        public string CursorType { get; internal set; }
        // Local name of the Stmt* element: StmtSimple, StmtCond, StmtCursor, StmtUseDb, ...
        public string StatementKind { get; internal set; }
        // True when the statement element carries a StoredProc child (the plan of a procedure call)
        public bool IsStoredProcedure { get; internal set; }
        // Procedure a call runs (StoredProc child), else the nearest procedure or function around the statement (@ProcName), its kind in RoutineKind, @IsNativelyCompiled with it. Null outside any
        public string Routine { get; internal set; }
        public string RoutineKind { get; internal set; }
        public bool? NativelyCompiled { get; internal set; }
        // Cursor the statement declares: name, the type asked for (CursorType: the one it got), @CursorConcurrency, @ForwardOnly; null without one
        public string CursorName { get; internal set; }
        public string CursorRequestedType { get; internal set; }
        public string CursorConcurrency { get; internal set; }
        public bool? CursorForwardOnly { get; internal set; }
        // ExternalDistributedComputation/@EdcShowplanXml: plan of the part run elsewhere, as text (Azure Synapse); null otherwise
        public string ExternalShowplan { get; internal set; }
        // Stmt*/@StatementType (SELECT, INSERT, ...)
        public string StatementType { get; internal set; }
        // Stmt*/@StatementText
        public string StatementText { get; internal set; }

        #endregion

        #region Compilation and times

        // Stmt*/@StatementSubTreeCost, or the root operator's subtree cost when the attribute is missing
        public double SubtreeCost { get; internal set; }
        // Stmt*/@StatementEstRows
        public double EstimateRows { get; internal set; }
        // QueryPlan/@DegreeOfParallelism
        public int? DegreeOfParallelism { get; internal set; }
        // QueryPlan/@CompileTime in ms
        public double? CompileTimeMs { get; internal set; }
        // QueryPlan/@CompileCPU in ms
        public double? CompileCpuMs { get; internal set; }
        // QueryPlan/@CompileMemory in KB
        public long? CompileMemoryKb { get; internal set; }
        // QueryPlan/@CachedPlanSize in KB
        public long? CachedPlanSizeKb { get; internal set; }
        // QueryTimeStats/@CpuTime in ms (actual plans)
        public long? CpuTimeMs { get; internal set; }
        // QueryTimeStats/@ElapsedTime in ms (actual plans)
        public long? ElapsedTimeMs { get; internal set; }
        // QueryTimeStats/@UdfCpuTime, ms: CPU inside scalar UDFs (SQL Server 2017+ actual plans; null when absent)
        public long? UdfCpuTimeMs { get; internal set; }
        // QueryTimeStats/@UdfElapsedTime, ms: time inside scalar UDFs (SQL Server 2017+ actual plans; null when absent)
        public long? UdfElapsedTimeMs { get; internal set; }
        // QueryPlan/@NonParallelPlanReason
        public string NonParallelPlanReason { get; internal set; }
        // QueryPlan/@ContainsInlineScalarTsqlUdfs: scalar UDFs inlined into the plan (SQL Server 2019+); null when absent
        public bool? ContainsInlineScalarTsqlUdfs { get; internal set; }
        // Stmt*/@StatementOptmLevel: "TRIVIAL" or "FULL"
        public string OptimizationLevel { get; internal set; }
        // @StatementOptmEarlyAbortReason: "TimeOut", "MemoryLimitExceeded" or "GoodEnoughPlanFound"; null when it completed
        public string EarlyAbortReason { get; internal set; }
        // Stmt*/@CardinalityEstimationModelVersion (70, 120, 130, ...)
        public int? CardinalityEstimationModelVersion { get; internal set; }
        // Stmt*/@QueryHash: identity of the query text family (what Query Store keys on)
        public string QueryHash { get; internal set; }
        // Stmt*/@QueryPlanHash: identity of the plan shape
        public string QueryPlanHash { get; internal set; }

        #endregion

        #region Parameters, memory and options

        // ParameterList as "name compiled=... runtime=..." lines ('\n') for the header and the tooltip; null without
        // the element, "" when empty. Built when first asked for: most statements are never shown as text
        public string ParameterList
        {
            get
            {
                if (!HasParameterList) return null;
                return _parameterList ?? (_parameterList = string.Join("\n", Parameters.Select(p => p.Name + " compiled=" + (p.CompiledValue ?? "-") + " runtime=" + (p.RuntimeValue ?? "-"))));
            }
        }
        private string _parameterList;
        // True when the plan has a ParameterList element, even an empty one (that makes ParameterList non-null)
        internal bool HasParameterList { get; set; }
        // QueryPlan/ParameterList: parameters in plan order with their compiled (sniffed) and runtime values
        public IReadOnlyList<PlanParameter> Parameters => MutableParameters;
        // @ParentObjectId (the statement's module), @BatchSqlHandle and @StatementSqlHandle (plans from the cache), as written
        public string ParentObjectId { get; internal set; }
        public string BatchSqlHandle { get; internal set; }
        public string StatementSqlHandle { get; internal set; }
        // Stmt*/@RetrievedFromCache, @BatchModeOnRowStoreUsed; null when the plan leaves them out
        public bool? RetrievedFromCache { get; internal set; }
        public bool? BatchModeOnRowStoreUsed { get; internal set; }
        // QueryPlan/OptimizerHardwareDependentProperties: what the optimizer assumed of the server; null without it
        public OptimizerHardware OptimizerHardware { get; internal set; }
        // ThreadStat of a parallel plan: branches, used threads, threads reserved per node (NodeId, ReservedThreads); null without it
        public int? ThreadBranches { get; internal set; }
        public int? UsedThreads { get; internal set; }
        public IReadOnlyList<KeyValuePair<int, int>> ThreadReservations => MutableThreadReservations;
        // What the model does not name of Stmt*, QueryPlan and its elements, in the plan's order; those no panel shows (PlanParser's Hidden) are not kept
        public IReadOnlyList<PlanExtra> Extras => MutableExtras;
        // QueryPlan/@MemoryGrant: the grant of the executed statement in KB (actual plans only)
        public long? MemoryGrantKb { get; internal set; }
        // MemoryGrantInfo element (SQL Server 2012+); null when the plan does not carry it
        public MemoryGrantInfo MemoryGrant { get; internal set; }
        // Memory granted in KB: MemoryGrantInfo/@GrantedMemory, else QueryPlan/@MemoryGrant (older plans); null with neither
        public long? GrantedMemoryKb => MemoryGrant?.GrantedMemory ?? MemoryGrantKb;
        // WaitStats/Wait entries of an actual plan, in plan order (the server lists the top waits by time)
        public IReadOnlyList<PlanWait> Waits => MutableWaits;
        // StatementSetOptions as (option, value) in document order: ANSI_NULLS, ARITHABORT, ... ("true" / "false")
        public IReadOnlyList<KeyValuePair<string, string>> SetOptions => MutableSetOptions;
        // TraceFlags[@IsCompileTime="true"]: in effect when the plan was compiled (SQL Server 2014 SP2+ / 2016 SP1+)
        public IReadOnlyList<PlanTraceFlag> CompileTimeTraceFlags => MutableCompileTimeTraceFlags;
        // QueryPlan/TraceFlags[@IsCompileTime="false"]: the trace flags in effect when the plan ran (actual plans)
        public IReadOnlyList<PlanTraceFlag> RuntimeTraceFlags => MutableRuntimeTraceFlags;
        // OptimizerStatsUsage: statistics the optimizer loaded, as at compile time (SQL Server 2017+ / 2016 SP2+)
        public IReadOnlyList<StatisticsInfo> StatisticsUsed => MutableStatisticsUsed;
        // Dispatcher of a statement with several plans (SQL Server 2022 parameter sensitive, 2025 optional parameter
        // optimization): predicates that choose a variant. Its own statement has no QueryPlan ("MULTIPLE PLAN", Root
        // null); a variant's (PLAN PER VALUE in the text) carries it with its QueryVariantId
        public IReadOnlyList<DispatcherPredicate> Dispatcher => MutableDispatcher;
        // QueryPlan/@QueryVariantID: which variant of a statement with several plans this plan is; null for any other
        public int? QueryVariantId { get; internal set; }

        #endregion

        #region Operators and warnings

        // Statistics to the index they are named after: database.object.statistics = database.object.index, case aside.
        // None for _WA_Sys_..., CREATE STATISTICS or an index no operator touches (loaded, but not on the plan)
        // A temporary table has tempdb's name in the statistics and the statement's in the operators
        private static string IndexKey(string database, string schema, string table, string index) =>
            database + "." + schema + "." + SqlVocabulary.TableName(table) + "." + SqlVocabulary.IndexName(index);
        private static string IndexKey(PlanObject o) => IndexKey(o.Database, o.Schema, o.Table, o.Index);
        private static string IndexKey(StatisticsInfo s) => IndexKey(s.Database, s.Schema, s.Table, s.Statistics);

        // Operators on each index (IndexKey), built once: a lookup per statistics, not a pass over the operators.
        // Published whole: a second thread at worst builds its own
        private Dictionary<string, List<PlanOperator>> _operatorsOnIndex;

        private Dictionary<string, List<PlanOperator>> OperatorsOnIndex
        {
            get
            {
                var map = _operatorsOnIndex;
                if (map != null) return map;
                map = new Dictionary<string, List<PlanOperator>>(StringComparer.OrdinalIgnoreCase);
                foreach (var op in Operators)
                    foreach (var o in op.Objects)
                    {
                        var key = IndexKey(o);
                        if (!map.TryGetValue(key, out var on)) map.Add(key, on = new List<PlanOperator>());
                        if (on.Count == 0 || on[on.Count - 1] != op) on.Add(op); // Once, whatever number of its objects are on the index
                    }
                return _operatorsOnIndex = map;
            }
        }

        // Whether an operator of the statement works on the index statistics are named after
        public bool HasOperatorOnIndexOf(StatisticsInfo statistics) => OperatorsOnIndex.ContainsKey(IndexKey(statistics));

        // The operators of the statement on the index statistics are named after
        public IEnumerable<PlanOperator> OperatorsOnIndexOf(StatisticsInfo statistics) =>
            OperatorsOnIndex.TryGetValue(IndexKey(statistics), out var on) ? on : Enumerable.Empty<PlanOperator>();

        // The root operator (QueryPlan/RelOp); null when the QueryPlan has none
        public PlanOperator Root { get; internal set; }

        // How deep the operators nest: 1 for a root without inputs; what a walk of the tree recurses through (DeepTree)
        public int OperatorDepth { get; internal set; }
        // Every operator of the tree in post-order (children before their parent)
        public IReadOnlyList<PlanOperator> Operators => MutableOperators;

        // Operator with this NodeId (the first of two), null when none. A map built on the first call: clicks, grid rows and warnings do not walk thousands of operators
        public PlanOperator Operator(int nodeId)
        {
            var map = _byNodeId;
            if (map == null)
            {
                map = new Dictionary<int, PlanOperator>(MutableOperators.Count);
                foreach (var op in MutableOperators) if (!map.ContainsKey(op.NodeId)) map.Add(op.NodeId, op);
                _byNodeId = map; // Built whole before it is published: a second thread at worst builds its own
            }
            return map.TryGetValue(nodeId, out var found) ? found : null;
        }
        private Dictionary<int, PlanOperator> _byNodeId;
        // Statement-level warnings: QueryPlan/Warnings and the derived ones
        public IReadOnlyList<PlanWarning> Warnings => MutableWarnings;
        // Its own warnings, then those of its operators, in plan order
        public IEnumerable<PlanWarning> AllWarnings => MutableWarnings.Concat(MutableOperators.SelectMany(o => o.Warnings));
        // Missing index suggestions of this statement
        public IReadOnlyList<MissingIndex> MissingIndexes => MutableMissingIndexes;

        // True when the operators carry runtime counters
        public bool IsActual => Agg.Actual;

        #endregion

        #region Aggregates for grids (the same figures for every host)

        // The model is immutable once parsed: everything that needs a pass over the operators is computed in one, on first use, and kept. A grid asks for six of these per row

        private sealed class Aggregates
        {
            public bool Actual;
            public long? Reads;
            public long? OperatorReads; // Logical and LOB logical reads, of the operators that report either
            public int WarningCount;
            public string Mode;
            public double EstCpu;
            public double Lookups; // Executions of the Key / RID Lookups
            public long? WaitMs;
            public long? ElapsedSteps, CpuSteps;
            public PlanWait TopWait;
        }

        private Aggregates _agg;
        private Aggregates Agg => _agg ?? (_agg = ComputeAggregates());

        private Aggregates ComputeAggregates()
        {
            var a = new Aggregates { WarningCount = Warnings.Count };
            bool anyBatch = false, allBatch = Operators.Count > 0;
            foreach (var o in Operators)
            {
                if (o.ActualRows.HasValue) a.Actual = true;
                a.Reads = Figures.Add(a.Reads, o.ActualLogicalReads);
                a.OperatorReads = Figures.Add(a.OperatorReads, o.ActualReads);
                a.WarningCount += o.Warnings.Count;
                if (o.ExecutionMode == "Batch") anyBatch = true; else allBatch = false;
                a.EstCpu += o.EstimateCpu * o.EstimateExecutions;
                if (o.Lookup) a.Lookups += o.LookupExecutions;
                a.ElapsedSteps = Figures.Add(a.ElapsedSteps, o.ElapsedStepMs);
                a.CpuSteps = Figures.Add(a.CpuSteps, o.CpuStepMs);
            }
            a.Mode = anyBatch ? (allBatch ? "Batch" : "Mixed") : "Row";
            foreach (var w in Waits)
            {
                a.WaitMs = Figures.Add(a.WaitMs, w.WaitTimeMs);
                if (a.TopWait == null || w.WaitTimeMs > a.TopWait.WaitTimeMs) a.TopWait = w;
            }
            return a;
        }

        // Rows and reads on tables and indexes per operator, index or table (the "Reads" view); each grouping computed once
        public IReadOnlyList<TableAccess> TableAccesses(TableGrouping by = TableGrouping.Operator) =>
            _tableAccesses[(int)by] ?? (_tableAccesses[(int)by] = TableAccess.Of(Operators, by));
        private readonly IReadOnlyList<TableAccess>[] _tableAccesses = new IReadOnlyList<TableAccess>[3];

        // Rows the root operator produced (actual plans)
        public long? ActualRows => Root?.ActualRows;
        // Duration: QueryTimeStats, else the root operator's cumulative time (as under the root), else its reported one
        public long? DurationMs => ElapsedTimeMs ?? Root?.ElapsedCumulativeMs ?? Root?.ActualElapsedMs;
        // CPU: QueryTimeStats, else the root operator's cumulative CPU (what the diagram shows), else its reported one
        public long? CpuMs => CpuTimeMs ?? Root?.CpuCumulativeMs ?? Root?.ActualCpuMs;
        // Statement's own time: total less its root operator's, what no operator accounts for ("+58 ms = 125 ms" on the node); null without a total (an estimated plan)
        public long? ElapsedStepMs => DurationMs is long d ? Math.Max(0, d - (Root?.ElapsedCumulativeMs ?? d)) : (long?)null;
        public long? CpuStepMs => CpuMs is long c ? Math.Max(0, c - (Root?.CpuCumulativeMs ?? c)) : (long?)null;
        // Sum of the operators' logical reads; null when no operator reports any
        public long? TotalLogicalReads => Agg.Reads;
        // Logical reads of the operators with LOB (100 % of an operator's reads); null when none reports any
        public long? OperatorReadsTotal => Agg.OperatorReads;
        // Statement-level plus operator-level warnings, XML and derived
        public int WarningCount => Agg.WarningCount;
        // "Batch" when every operator runs in batch mode, "Mixed" when some do, else "Row"
        public string ExecutionModeSummary => Agg.Mode;
        // Sum of the operators' estimated CPU, each times its executions
        public double EstimateCpuTotal => Agg.EstCpu;
        // I/O part of the cost: SubtreeCost less EstimateCpuTotal. Not EstimateIO times executions: pages stay in cache,
        // and that sum overstates the inner sides of loops (Example_02: 11.4 % where the costs and Plan Explorer say 4.7 %)
        // Negative when a row goal scaled the cost but not the CPU (Example_01), kept as it is
        public double IoCost => SubtreeCost - EstimateCpuTotal;
        // Executions of the Key and RID Lookups, summed: how many times a row was fetched, not how many lookups there are
        public double LookupExecutions => Agg.Lookups;
        // Sum of own costs, the denominator of PlanOperator.CostPercent, as in Plan Explorer. Not SubtreeCost: under a
        // row goal (Example_01's Concatenation) operators add up to more than the root, and shares would exceed 100 %
        // Cached apart from Agg: the parser needs it before the derived warnings Agg counts are complete
        public double OperatorCostTotal => _operatorCostTotal ?? (_operatorCostTotal = Operators.Sum(o => o.OperatorCost)).Value;
        private double? _operatorCostTotal;

        // Settles OperatorCostTotal once the tree is complete, so no reader thread computes it first (lazy as a fallback)
        internal void ComputeTotals()
        {
            _operatorCostTotal = Operators.Sum(o => o.OperatorCost);
        }
        // Sum of own durations (PlanOperator.ElapsedStepMs), 100 % of the Duration mode and the tooltip's shares. Null in an estimated plan
        public long? OperatorElapsedTotal => Agg.ElapsedSteps;
        // Sum of the operators' own CPU (PlanOperator.CpuStepMs), 100 % of the CPU shares. Null in an estimated plan
        public long? OperatorCpuTotal => Agg.CpuSteps;
        // Sum of the WaitStats wait times; null when the plan has none
        public long? TotalWaitMs => Agg.WaitMs;
        // The wait with the most time; null when the plan has none
        public PlanWait TopWait => Agg.TopWait;

        #endregion
    }
}
