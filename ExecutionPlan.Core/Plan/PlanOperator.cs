using System;
using System.Collections.Generic;

namespace ExecutionPlan.Core
{
    // The operator element's switches kept two bits each in PlanOperator (at most 32)
    internal enum OperatorSwitch
    {
        ForceScan, NoExpandHint, Optimized, WithOrderedPrefetch, WithUnorderedPrefetch, StartupExpression, Distinct,
        DmlRequestSort, RowCount, IsPercent, WithTies, Stack, BitmapCreator, ForcedIndex, ForceSeek, Lookup, ManyToMany, Partitioned, Ordered,
        IsInterleavedExecuted,
    }

    // Attribute or element of an operator the model does not name (a newer schema's, or only the Properties panel's): XML name and value as text
    public struct PlanExtra
    {
        public PlanExtra(string name, string value) { Name = name; Value = value; }
        public string Name { get; }
        public string Value { get; }
    }

    // One RelOp of a statement: estimates, runtime counters (summed over threads), predicates, warnings
    public sealed class PlanOperator
    {
        #region Fields

        // Collections are created on first use: most stay empty on most operators, twelve lists each were 120k objects
        // on a 10k-operator plan. The parser writes through Mutable*, readers see a shared empty list; Freeze makes
        // every list an array of its size, or null when empty
        private static readonly string[] NoStrings = Array.Empty<string>();
        private static readonly PlanOperator[] NoOperators = Array.Empty<PlanOperator>();
        private static readonly KeyValuePair<string, string>[] NoSetPredicates = Array.Empty<KeyValuePair<string, string>>();
        private static readonly PlanWarning[] NoWarnings = Array.Empty<PlanWarning>();
        private static readonly PlanThread[] NoThreads = Array.Empty<PlanThread>();
        private static readonly long[] NoLongs = Array.Empty<long>();
        private static readonly PlanObject[] NoObjects = Array.Empty<PlanObject>();
        private static readonly PlanExtra[] NoExtras = Array.Empty<PlanExtra>();

        private IReadOnlyList<PlanOperator> _children;
        private IReadOnlyList<PlanWarning> _warnings;
        private byte[] _threads; // ThreadPacker's bytes

        #endregion

        #region Rarely filled properties

        // What only some operators have (predicates, join keys, sort columns, ...): one object when there is any of it,
        // not a field each on every operator
        private sealed class Rare
        {
            public string SeekPredicate, Residual, ProbeResidual, TopExpression, ScanDirection, PassThru, BuildResidual, PartitioningType, UdxName, ActualJoinType;
            public IReadOnlyList<string> SeekPredicateLines, HashKeysBuild, HashKeysProbe, OuterReferences, OrderBy, GroupBy, DefinedValues, PartitionRanges;
            public IReadOnlyList<string> OuterSideJoinColumns, InnerSideJoinColumns, ParameterList, NamedParameters, PartitionColumns, UdxColumns, Values;
            public IReadOnlyList<PlanObject> Objects;
            public IReadOnlyList<PlanExtra> Extras;
            public IReadOnlyList<KeyValuePair<string, string>> SetPredicates;
            public double? EstimateRowsWithoutRowGoal, MemoryFractionInput, MemoryFractionOutput;
            public int? TopRows, PartitionsAccessed;

            public void Freeze()
            {
                SeekPredicateLines = Exact(SeekPredicateLines); HashKeysBuild = Exact(HashKeysBuild); HashKeysProbe = Exact(HashKeysProbe);
                OuterReferences = Exact(OuterReferences); OrderBy = Exact(OrderBy); GroupBy = Exact(GroupBy); DefinedValues = Exact(DefinedValues);
                PartitionRanges = Exact(PartitionRanges); OuterSideJoinColumns = Exact(OuterSideJoinColumns); InnerSideJoinColumns = Exact(InnerSideJoinColumns);
                ParameterList = Exact(ParameterList); NamedParameters = Exact(NamedParameters); PartitionColumns = Exact(PartitionColumns); UdxColumns = Exact(UdxColumns); Values = Exact(Values);
                Objects = Exact(Objects); Extras = Exact(Extras); SetPredicates = Exact(SetPredicates);
            }
        }
        private Rare _rare;
        private Rare R => _rare ?? (_rare = new Rare());

        // A list the parser fills: the one there, else a new one put in place
        private static List<T> Mutable<T>(ref IReadOnlyList<T> field) => (List<T>)(field ?? (field = new List<T>()));
        // A list as an array of its size; null when empty
        private static IReadOnlyList<T> Exact<T>(IReadOnlyList<T> list) => list is List<T> l ? (l.Count == 0 ? null : l.ToArray()) : list;

        #endregion

        #region Filled by the parser

        // The statement is read (its derived warnings too): the lists become arrays of their size
        internal void Freeze()
        {
            _children = Exact(_children);
            _warnings = Exact(_warnings);
            _rare?.Freeze();
        }

        internal List<PlanOperator> MutableChildren => Mutable(ref _children);
        internal List<string> MutableHashKeysBuild => Mutable(ref R.HashKeysBuild);
        internal List<string> MutableHashKeysProbe => Mutable(ref R.HashKeysProbe);
        internal List<string> MutableOuterReferences => Mutable(ref R.OuterReferences);
        internal List<string> MutableOrderBy => Mutable(ref R.OrderBy);
        internal List<string> MutableGroupBy => Mutable(ref R.GroupBy);
        internal List<string> MutableDefinedValues => Mutable(ref R.DefinedValues);
        internal List<PlanObject> MutableObjects => Mutable(ref R.Objects);
        internal List<PlanExtra> MutableExtras => Mutable(ref R.Extras);
        internal List<KeyValuePair<string, string>> MutableSetPredicates => Mutable(ref R.SetPredicates);
        internal void SetThreads(byte[] packed) => _threads = packed;

        // Keeps thread 0's counters before its elapsed time is changed (OperatorTimes.TakeOffThreadZero): the Properties panel shows the plan's own figure
        internal void KeepOwnThread(ThreadPacker packer)
        {
            if (_threads != null) return;
            var values = new long[ThreadPacker.Counters];
            int written = 0, nonZero = 0;
            for (var c = 0; c < ThreadPacker.Counters; c++)
                if (Actual(c) is long v) { values[c] = v; written |= 1 << c; if (v != 0) nonZero |= 1 << c; }
            packer.Reset();
            packer.Add(0, written, nonZero, values);
            _threads = packer.ToArray(one: true);
        }
        internal List<string> MutablePartitionRanges => Mutable(ref R.PartitionRanges);
        internal List<PlanWarning> MutableWarnings => Mutable(ref _warnings);
        internal List<string> MutableOuterSideJoinColumns => Mutable(ref R.OuterSideJoinColumns);
        internal List<string> MutableInnerSideJoinColumns => Mutable(ref R.InnerSideJoinColumns);
        internal List<string> MutableParameterList => Mutable(ref R.ParameterList);
        internal List<string> MutableNamedParameters => Mutable(ref R.NamedParameters);
        internal List<string> MutablePartitionColumns => Mutable(ref R.PartitionColumns);
        internal List<string> MutableUdxColumns => Mutable(ref R.UdxColumns);
        internal List<string> MutableValues => Mutable(ref R.Values);

        #endregion

        #region The tree

        // The statement this operator belongs to
        public PlanStatement Statement { get; internal set; }
        // The operator that consumes this one's rows; null for the root
        public PlanOperator Parent { get; internal set; }
        // Input operators, in plan order (outer input first)
        public IReadOnlyList<PlanOperator> Children => _children ?? NoOperators;
        // No XElement of the RelOp: the parser streams. A parsed document finds it by the statement's Index and this NodeId

        // RelOp/@NodeId (-1 when missing)
        public int NodeId { get; internal set; }
        // RelOp/@PhysicalOp, e.g. "Clustered Index Seek"
        public string PhysicalOp { get; internal set; }
        // RelOp/@LogicalOp, e.g. "Inner Join"
        public string LogicalOp { get; internal set; }
        // Local name of the operator-specific child element (IndexScan, NestedLoops, TableValuedFunction, ...)
        public string ElementName { get; internal set; }

        #endregion

        #region Estimates

        // RelOp/@EstimateRows (per execution)
        public double EstimateRows { get; internal set; }
        // 1 + EstimateRebinds + EstimateRewinds (SSMS "Estimated Number of Executions")
        public double EstimateExecutions { get; internal set; }
        // RelOp/@EstimateCPU
        public double EstimateCpu { get; internal set; }
        // RelOp/@EstimateIO
        public double EstimateIo { get; internal set; }
        // RelOp/@EstimatedTotalSubtreeCost
        public double SubtreeCost { get; internal set; }
        // Cost of this operator only (subtree cost minus children subtree costs)
        public double OperatorCost { get; internal set; }
        // RelOp/@Parallel
        public bool Parallel { get; internal set; }
        // Effective execution mode: actual when present, else estimated ("Row" / "Batch")
        public string ExecutionMode { get; internal set; }
        // RelOp/@EstimatedExecutionMode (named after the attribute; other estimates follow the Estimate* ones)
        public string EstimatedExecutionMode { get; internal set; }
        // RelOp/@ActualExecutionMode
        public string ActualExecutionMode { get; internal set; }
        // RelOp/@AvgRowSize in bytes
        public int? AvgRowSize { get; internal set; }
        // EstimatedRowsRead attribute (per execution); null when the plan does not carry it
        public double? EstimateRowsRead { get; internal set; }
        // RelOp/@EstimateRowsWithoutRowGoal: the estimate before a TOP / FAST / EXISTS row goal cut it down; null without one
        public double? EstimateRowsWithoutRowGoal { get => _rare?.EstimateRowsWithoutRowGoal; internal set { if (value != null || _rare != null) R.EstimateRowsWithoutRowGoal = value; } }
        // RelOp/@TableCardinality
        public double? TableCardinality { get; internal set; }
        // RelOp/@EstimateRebinds and @EstimateRewinds (EstimateExecutions is 1 plus both); null when the plan has none
        public double? EstimateRebinds { get; internal set; }
        public double? EstimateRewinds { get; internal set; }

        #endregion

        #region Actual figures

        // ActualRows summed over the threads; 0 when there are counters but none has the attribute; null without counters
        public long? ActualRows { get => Actual((int)ThreadCounter.Rows); internal set => SetActual((int)ThreadCounter.Rows, value); }
        // ActualRows and ActualExecutions taken from the single input: SQL Server writes no RunTimeInformation for a
        // Compute Scalar whose expressions a later operator evaluates, and it passes every row through once
        // Only these two are inherited, and no derived warning is raised on them
        public bool ActualRowsInherited { get; internal set; }
        // Sum of ActualRowsRead over all threads
        public long? ActualRowsRead => Actual((int)ThreadCounter.RowsRead);
        // Sum of ActualExecutions over all threads
        public long? ActualExecutions { get => Actual((int)ThreadCounter.Executions); internal set => SetActual((int)ThreadCounter.Executions, value); }
        // Sum of ActualRebinds over all threads
        public long? ActualRebinds => Actual((int)ThreadCounter.Rebinds);
        // Sum of ActualRewinds over all threads
        public long? ActualRewinds => Actual((int)ThreadCounter.Rewinds);
        // Sum of ActualScans over all threads
        public long? ActualScans => Actual((int)ThreadCounter.Scans);
        // Sum of ActualEndOfScans over all threads
        public long? ActualEndOfScans => Actual((int)ThreadCounter.EndOfScans);
        // Sum of ActualLogicalReads over all threads
        public long? ActualLogicalReads => Actual((int)ThreadCounter.LogicalReads);
        // Sum of ActualPhysicalReads over all threads
        public long? ActualPhysicalReads => Actual((int)ThreadCounter.PhysicalReads);
        // Sum of ActualLobLogicalReads over all threads
        public long? ActualLobLogicalReads => Actual((int)ThreadCounter.LobLogicalReads);
        // The logical reads, LOB ones too; null when it reports neither
        internal long? ActualReads => Figures.Add(ActualLogicalReads, ActualLobLogicalReads);
        // Other runtime counters, summed over the threads; null when no thread reports one
        public long? ActualBatches => Actual((int)ThreadCounter.Batches);
        public long? ActualReadAheads => Actual((int)ThreadCounter.ReadAheads);
        public long? ActualLobPhysicalReads => Actual((int)ThreadCounter.LobPhysicalReads);
        public long? ActualLobReadAheads => Actual((int)ThreadCounter.LobReadAheads);
        // RowRequalifications (SQL Server 2025, optimized locking): rows qualified again because another transaction
        // changed them during the wait for their lock
        public long? ActualRowRequalifications => Actual((int)ThreadCounter.RowRequalifications);
        // Any runtime counter by ThreadCounter, the operator's figure of its threads; null when no thread reports it
        public long? Counter(ThreadCounter c) => Actual((int)c);
        // @ActualJoinType: the join an Adaptive Join ran (Hash Match / Nested Loops), the same on every thread; null
        // for other operators
        public string ActualJoinType { get => _rare?.ActualJoinType; internal set { if (value != null || _rare != null) R.ActualJoinType = value; } }
        // @IsInterleavedExecuted: a multi-statement TVF run before the rest was compiled (interleaved execution), so
        // its rows are known, not guessed
        public bool? IsInterleavedExecuted => Switch(OperatorSwitch.IsInterleavedExecuted);
        // ActualRows per worker thread (Thread > 0) of a parallel operator, for the thread-skew and cardinality rules;
        // empty for a serial one
        public IReadOnlyList<long> ThreadRows => _threads == null ? NoLongs : ThreadPacker.WorkerRows(_threads);
        // Every thread's counters when there are several, or thread 0's alone when the elapsed time is not what it reported
        // (KeepOwnThread); else empty. Unpacked on every call: only the Properties panel and OperatorTimes read them
        public IReadOnlyList<PlanThread> Threads => _threads == null ? NoThreads : PlanThread.Unpack(_threads);
        // RunTimePartitionSummary/PartitionsAccessed/@PartitionCount
        public int? PartitionsAccessed { get => _rare?.PartitionsAccessed; internal set { if (value != null || _rare != null) R.PartitionsAccessed = value; } }
        // PartitionRange entries as "start" or "start..end"
        public IReadOnlyList<string> PartitionRanges => _rare?.PartitionRanges ?? NoStrings;

        #endregion

        #region Times

        // Slowest thread, ms (row mode with the inputs, batch mode without); in a parallel branch thread 0's offset
        // plus the slowest worker, on thread 0 above it without the offsets (OperatorTimes)
        public long? ActualElapsedMs { get => Actual((int)ThreadCounter.ElapsedMs); internal set => SetActual((int)ThreadCounter.ElapsedMs, value); }
        // Sum of ActualCPUms over all threads
        public long? ActualCpuMs { get => Actual((int)ThreadCounter.CpuMs); internal set => SetActual((int)ThreadCounter.CpuMs, value); }
        // Duration with the inputs: row mode as reported (inclusive), never less than any child; batch mode adds the children
        public long? ElapsedCumulativeMs { get => Actual(ElapsedCumulative); internal set => SetActual(ElapsedCumulative, value); }
        // Operator's own duration: cumulative minus what the children already accumulated (≥ 0)
        public long? ElapsedStepMs { get => Actual(ElapsedStep); internal set => SetActual(ElapsedStep, value); }
        // CPU with the inputs: row mode as reported (inclusive), never less than the children's sum; batch mode reports
        // its own, the children are added
        public long? CpuCumulativeMs { get => Actual(CpuCumulative); internal set => SetActual(CpuCumulative, value); }
        // CPU spent by this operator itself: cumulative CPU minus the children's cumulative CPU (≥ 0)
        public long? CpuStepMs { get => Actual(CpuStep); internal set => SetActual(CpuStep, value); }
        // Logical reads (with LOB) with every input: which branch read most. Null while neither it nor an input reports any
        public long? ActualReadsCumulative { get => Actual(ReadsCumulative); internal set => SetActual(ReadsCumulative, value); }

        #endregion

        #region Object and predicates

        // Formatted "[db].[schema].[table].[index] AS alias [Kind]" for grids
        public string ObjectName { get; internal set; }
        // The Object element of a scan / seek / update operator; null for operators without one
        public PlanObject Object { get; internal set; }
        // All its Object elements: several for an update of a table and its indexes, empty without one
        public IReadOnlyList<PlanObject> Objects => _rare?.Objects ?? (Object != null ? new[] { Object } : NoObjects);
        // Predicate/ScalarOperator/@ScalarString
        public string Predicate { get; internal set; }
        // Seek predicate with bare column names, for grids
        public string SeekPredicate { get => _rare?.SeekPredicate; internal set { if (value != null || _rare != null) R.SeekPredicate = value; } }
        // One line per SeekKeys with fully qualified column names, for the tooltip
        public IReadOnlyList<string> SeekPredicateLines { get => _rare?.SeekPredicateLines ?? NoStrings; internal set { if (value.Count > 0 || _rare != null) R.SeekPredicateLines = value; } }
        // Residual scalar string: the join condition checked on the matched rows besides the keys (Merge Join, ...)
        public string Residual { get => _rare?.Residual; internal set { if (value != null || _rare != null) R.Residual = value; } }
        // Hash/ProbeResidual scalar string: the same for a Hash Match, checked on the probe rows of a bucket
        public string ProbeResidual { get => _rare?.ProbeResidual; internal set { if (value != null || _rare != null) R.ProbeResidual = value; } }
        // TopExpression scalar string
        public string TopExpression { get => _rare?.TopExpression; internal set { if (value != null || _rare != null) R.TopExpression = value; } }
        // TopSort/@Rows: the N of a TopN Sort (ORDER BY with TOP folded into the sort); null for other operators
        public int? TopRows { get => _rare?.TopRows; internal set { if (value != null || _rare != null) R.TopRows = value; } }
        // HashKeysBuild column references
        public IReadOnlyList<string> HashKeysBuild => _rare?.HashKeysBuild ?? NoStrings;
        // HashKeysProbe column references
        public IReadOnlyList<string> HashKeysProbe => _rare?.HashKeysProbe ?? NoStrings;
        // OuterReferences column references
        public IReadOnlyList<string> OuterReferences => _rare?.OuterReferences ?? NoStrings;
        // OrderBy columns with direction
        public IReadOnlyList<string> OrderBy => _rare?.OrderBy ?? NoStrings;
        // GroupBy column references
        public IReadOnlyList<string> GroupBy => _rare?.GroupBy ?? NoStrings;
        // DefinedValues as "column = expression" lines, the column alone when it has no expression
        public IReadOnlyList<string> DefinedValues => _rare?.DefinedValues ?? NoStrings;
        // OutputList columns as "alias.column"
        public IReadOnlyList<string> OutputList { get; internal set; } = NoStrings;

        #endregion

        #region Scans and lookups

        // IndexScan/@Ordered when present
        public bool? Ordered => Switch(OperatorSwitch.Ordered);
        // IndexScan/@ScanDirection (FORWARD / BACKWARD)
        public string ScanDirection { get => _rare?.ScanDirection; internal set { if (value != null || _rare != null) R.ScanDirection = value; } }
        // Operator element @ForcedIndex
        public bool ForcedIndex => Switch(OperatorSwitch.ForcedIndex) == true;
        // Operator element @ForceSeek
        public bool ForceSeek => Switch(OperatorSwitch.ForceSeek) == true;
        // IndexScan/@Lookup: a Key or RID Lookup
        public bool Lookup => Switch(OperatorSwitch.Lookup) == true;
        // Merge/@ManyToMany: a Merge Join with duplicates on both sides (it replays them from a worktable in tempdb)
        public bool ManyToMany => Switch(OperatorSwitch.ManyToMany) == true;
        // Lookup into a clustered index (Key Lookup), not a heap (RID Lookup). Icon, label, description and warnings share it
        public bool IsKeyLookup => Lookup && Object?.IndexKind == "Clustered";
        // "Key Lookup" / "RID Lookup" for a lookup operator, null otherwise
        public string LookupKind => !Lookup ? null : IsKeyLookup ? "Key Lookup" : "RID Lookup";

        // How many times the operator ran: the actual executions of an actual plan (all threads), else the estimate
        public double LookupExecutions => ActualExecutions.HasValue ? ActualExecutions.Value : EstimateExecutions;
        // Writes to its object: Insert, Update or Delete (Table / Index / Clustered Index ...), or a Clustered Index Merge
        public bool Modifies => PhysicalOp != null && (PhysicalOp.Contains("Insert") || PhysicalOp.Contains("Update") || PhysicalOp.Contains("Delete") || PhysicalOp.Contains("Index Merge"));
        // Operator element @Partitioned
        public bool Partitioned => Switch(OperatorSwitch.Partitioned) == true;
        // Operator element @Storage (RowStore / ColumnStore / MemoryOptimized)
        public string Storage { get; internal set; }

        #endregion

        #region Setting the counters and times

        // Runtime figures by ThreadCounter, then the times with the inputs and the own ones. Only those the plan has
        // are kept, a bit each in _actualSet: twenty long? were 320 bytes an operator
        private const int ElapsedCumulative = ThreadPacker.Counters, ElapsedStep = ElapsedCumulative + 1, CpuCumulative = ElapsedCumulative + 2, CpuStep = ElapsedCumulative + 3,
            ReadsCumulative = ElapsedCumulative + 4;
        private long[] _actual;
        private int _actualSet;
        private long? Actual(int f) => (_actualSet >> f & 1) == 0 ? (long?)null : _actual[Bits(_actualSet & ((1 << f) - 1))];

        internal void SetActual(int f, long? value)
        {
            var bit = 1 << f;
            var at = Bits(_actualSet & (bit - 1));
            if ((_actualSet & bit) != 0)
            {
                if (value.HasValue) { _actual[at] = value.Value; return; }
                var less = new long[_actual.Length - 1];
                Array.Copy(_actual, less, at);
                Array.Copy(_actual, at + 1, less, at, less.Length - at);
                _actual = less;
                _actualSet &= ~bit;
                return;
            }
            if (!value.HasValue) return;
            var more = new long[(_actual?.Length ?? 0) + 1];
            if (_actual != null)
            {
                Array.Copy(_actual, more, at);
                Array.Copy(_actual, at, more, at + 1, _actual.Length - at);
            }
            more[at] = value.Value;
            _actual = more;
            _actualSet |= bit;
        }

        // The counters of RunTimeInformation at once, by ThreadCounter; set says which
        internal void SetCounters(int set, long[] byCounter)
        {
            if (_actualSet != 0 || set == 0)
            {
                for (var c = 0; c < ThreadPacker.Counters; c++)
                    if ((set >> c & 1) != 0) SetActual(c, byCounter[c]);
                return;
            }
            _actual = new long[Bits(set)];
            for (int c = 0, i = 0; c < ThreadPacker.Counters; c++)
                if ((set >> c & 1) != 0) _actual[i++] = byCounter[c];
            _actualSet = set;
        }

        // The times with the inputs and the operator's own, and the reads with the inputs, at once
        internal void SetTimes(long? elapsedCumulative, long? elapsedStep, long? cpuCumulative, long? cpuStep, long? readsCumulative)
        {
            var add = (elapsedCumulative.HasValue ? 1 << ElapsedCumulative : 0) | (elapsedStep.HasValue ? 1 << ElapsedStep : 0)
                | (cpuCumulative.HasValue ? 1 << CpuCumulative : 0) | (cpuStep.HasValue ? 1 << CpuStep : 0) | (readsCumulative.HasValue ? 1 << ReadsCumulative : 0);
            if ((_actualSet >> ElapsedCumulative) != 0 || add == 0)
            {
                ElapsedCumulativeMs = elapsedCumulative; ElapsedStepMs = elapsedStep; CpuCumulativeMs = cpuCumulative; CpuStepMs = cpuStep;
                ActualReadsCumulative = readsCumulative;
                return;
            }
            // These come last: the counters stay where they are
            var n = Bits(_actualSet);
            var all = new long[n + Bits(add)];
            if (_actual != null) Array.Copy(_actual, all, n);
            if (elapsedCumulative.HasValue) all[n++] = elapsedCumulative.Value;
            if (elapsedStep.HasValue) all[n++] = elapsedStep.Value;
            if (cpuCumulative.HasValue) all[n++] = cpuCumulative.Value;
            if (cpuStep.HasValue) all[n++] = cpuStep.Value;
            if (readsCumulative.HasValue) all[n] = readsCumulative.Value;
            _actual = all;
            _actualSet |= add;
        }

        // The bits set in v
        private static int Bits(int v)
        {
            v -= (v >> 1) & 0x55555555;
            v = (v & 0x33333333) + ((v >> 2) & 0x33333333);
            return (((v + (v >> 4)) & 0x0F0F0F0F) * 0x01010101) >> 24;
        }

        #endregion

        #region Switches

        // Switches of the operator element, null when the plan has none: two bits each (written, value) in one field
        // rather than a bool? each
        private long _switches;
        internal void SetSwitch(OperatorSwitch s, bool value) =>
            _switches = (_switches | 1L << 2 * (int)s) & ~(2L << 2 * (int)s) | (value ? 2L << 2 * (int)s : 0);
        internal bool? Switch(OperatorSwitch s) => (_switches >> 2 * (int)s & 1) == 0 ? (bool?)null : (_switches >> 2 * (int)s & 2) != 0;
        // @ForceScan, @NoExpandHint (an index or a seek / scan hint, NOEXPAND on an indexed view)
        public bool? ForceScan => Switch(OperatorSwitch.ForceScan);
        public bool? NoExpandHint => Switch(OperatorSwitch.NoExpandHint);
        // Nested Loops: @Optimized (outer rows sorted for the inner seeks), @WithOrderedPrefetch, @WithUnorderedPrefetch
        public bool? Optimized => Switch(OperatorSwitch.Optimized);
        public bool? WithOrderedPrefetch => Switch(OperatorSwitch.WithOrderedPrefetch);
        public bool? WithUnorderedPrefetch => Switch(OperatorSwitch.WithUnorderedPrefetch);

        #endregion

        #region Properties of single operators

        // Filter/@StartupExpression: the filter decides once per execution whether its input runs at all
        public bool? StartupExpression => Switch(OperatorSwitch.StartupExpression);
        // Sort/@Distinct: the sort removes duplicates
        public bool? Distinct => Switch(OperatorSwitch.Distinct);
        // Update (Insert / Update / Delete)/@DMLRequestSort: the rows are sorted before they are written
        public bool? DmlRequestSort => Switch(OperatorSwitch.DmlRequestSort);
        // Top: @RowCount (SET ROWCOUNT), @IsPercent (TOP ... PERCENT), @WithTies
        public bool? RowCount => Switch(OperatorSwitch.RowCount);
        public bool? IsPercent => Switch(OperatorSwitch.IsPercent);
        public bool? WithTies => Switch(OperatorSwitch.WithTies);
        // Spool/@Stack: a stack spool (a recursive CTE's)
        public bool? Stack => Switch(OperatorSwitch.Stack);
        // Hash/@BitmapCreator: the hash join builds a bitmap that filters the probe side early
        public bool? BitmapCreator => Switch(OperatorSwitch.BitmapCreator);

        // Update/SetPredicate: values an Insert or Update writes ("[t].[c] = expression, ...") by type: a MERGE and an
        // UPDATE of a key column have "Insert" and "Update", others one without a type (null)
        public IReadOnlyList<KeyValuePair<string, string>> SetPredicates => _rare?.SetPredicates ?? NoSetPredicates;
        // Nested Loops/PassThru: the condition under which an outer row skips the inner side
        public string PassThru { get => _rare?.PassThru; internal set { if (value != null || _rare != null) R.PassThru = value; } }
        // Hash/BuildResidual: the condition the build rows of a hash bucket are matched on besides the keys
        public string BuildResidual { get => _rare?.BuildResidual; internal set { if (value != null || _rare != null) R.BuildResidual = value; } }
        // Merge Join: the join columns of the outer and the inner input, qualified as the hash keys are
        public IReadOnlyList<string> OuterSideJoinColumns => _rare?.OuterSideJoinColumns ?? NoStrings;
        public IReadOnlyList<string> InnerSideJoinColumns => _rare?.InnerSideJoinColumns ?? NoStrings;
        // The operator's ParameterList (a table-valued function's arguments): one expression each
        public IReadOnlyList<string> ParameterList => _rare?.ParameterList ?? NoStrings;
        // NamedParameterList (a Vector Index Seek's COLUMN, SIMILAR_TO, METRIC, TOP_N, ...): "NAME = expression" each
        public IReadOnlyList<string> NamedParameters => _rare?.NamedParameters ?? NoStrings;
        // MemoryFractions/@Input and @Output: share of the grant taken while the input is read and while rows are
        // handed on; null without the element
        public double? MemoryFractionInput { get => _rare?.MemoryFractionInput; internal set { if (value != null || _rare != null) R.MemoryFractionInput = value; } }
        public double? MemoryFractionOutput { get => _rare?.MemoryFractionOutput; internal set { if (value != null || _rare != null) R.MemoryFractionOutput = value; } }
        // Parallelism/@PartitioningType (Hash, Round Robin, Broadcast, ...) and its PartitionColumns
        public string PartitioningType { get => _rare?.PartitioningType; internal set { if (value != null || _rare != null) R.PartitioningType = value; } }
        public IReadOnlyList<string> PartitionColumns => _rare?.PartitionColumns ?? NoStrings;
        // Extension (a CLR user-defined operator): @UDXName and its UsedUDXColumns
        public string UdxName { get => _rare?.UdxName; internal set { if (value != null || _rare != null) R.UdxName = value; } }
        public IReadOnlyList<string> UdxColumns => _rare?.UdxColumns ?? NoStrings;
        // Constant Scan/Values: one line per row, its expressions separated by commas
        public IReadOnlyList<string> Values => _rare?.Values ?? NoStrings;

        // Attributes and elements the model does not name, in the plan's order; those no panel shows (PlanParser's
        // Hidden) are not kept
        public IReadOnlyList<PlanExtra> Extras => _rare?.Extras ?? NoExtras;

        // XML warnings plus derived ones (see PlanWarning.Derived)
        public IReadOnlyList<PlanWarning> Warnings => _warnings ?? NoWarnings;

        #endregion

        #region Derived figures

        // Share of the statement's cost in percent: own cost over the sum of all own costs (PlanStatement.OperatorCostTotal)
        public double CostPercent =>
            Statement.OperatorCostTotal > 0 ? OperatorCost / Statement.OperatorCostTotal * 100.0 : 0.0;
        // The same share for the operator with everything under it (its subtree cost): about 100 for the root
        public double SubtreeCostPercent =>
            Statement.OperatorCostTotal > 0 ? SubtreeCost / Statement.OperatorCostTotal * 100.0 : 0.0;

        // Total estimated rows across all executions, comparable to ActualRows
        public double EstimateRowsTotal => EstimateRows * (EstimateExecutions > 0 ? EstimateExecutions : 1.0);

        // Bytes handed on over all executions (row size times rows), estimated and actual; null without a row size or rows
        public double? EstimatedDataSize => AvgRowSize.HasValue ? AvgRowSize.Value * EstimateRowsTotal : (double?)null;
        public double? ActualDataSize => AvgRowSize.HasValue && ActualRows.HasValue ? AvgRowSize.Value * (double)ActualRows.Value : (double?)null;

        // Total estimated rows read across all executions, comparable to ActualRowsRead
        public double? EstimateRowsReadTotal =>
            EstimateRowsRead.HasValue ? EstimateRowsRead.Value * (EstimateExecutions > 0 ? EstimateExecutions : 1.0) : (double?)null;

        // Actual / estimated ratio when both are available; null otherwise
        public double? EstimateSkew
        {
            get
            {
                if (!ActualRows.HasValue) return null;
                var est = EstimateRowsTotal;
                if (est <= 0) return ActualRows.Value == 0 ? 1.0 : double.PositiveInfinity;
                return ActualRows.Value / est;
            }
        }

        // Red row counts on arrows: actual and estimated rows differ by Thresholds.SkewRatio, on more than
        // Thresholds.SkewMinRows rows
        public bool HasEstimateSkew
        {
            get
            {
                var skew = EstimateSkew;
                if (!skew.HasValue) return false;
                // An estimate of 0 against real rows is the worst misestimate there is, not an exception to the rule
                if (double.IsInfinity(skew.Value)) return (ActualRows ?? 0) > Thresholds.SkewMinRows;
                return (skew.Value >= Thresholds.SkewRatio || skew.Value <= 1 / Thresholds.SkewRatio)
                       && (ActualRows ?? 0) + EstimateRowsTotal > Thresholds.SkewMinRows;
            }
        }

        // Colour of the arrow by the estimate: 0 within HasEstimateSkew's rule; 1..3 more rows than estimated by
        // Thresholds.SkewRatio, 10 x and 100 x that (an estimate of 0 is 3); -1..-3 fewer
        public int EstimateDivergence
        {
            get
            {
                if (!HasEstimateSkew) return 0;
                var skew = EstimateSkew.Value;
                var under = skew >= 1;
                var factor = under ? skew : (skew > 0 ? 1 / skew : double.PositiveInfinity);
                var level = factor >= Thresholds.SkewRatio * 100 ? 3 : factor >= Thresholds.SkewRatio * 10 ? 2 : 1;
                return under ? level : -level;
            }
        }

        // Rows read against returned (actual plans): 0 within the skew rule, else 1..3 for 10x, 100x, 1000x (none
        // returned is 3). Always "more": an operator cannot return rows it did not read
        public int ReadDivergence
        {
            get
            {
                if (!ActualRowsRead.HasValue || !ActualRows.HasValue) return 0;
                double read = ActualRowsRead.Value, returned = ActualRows.Value;
                if (read <= returned || read + returned <= Thresholds.SkewMinRows) return 0;
                var factor = returned > 0 ? read / returned : double.PositiveInfinity;
                if (factor < Thresholds.SkewRatio) return 0;
                return factor >= Thresholds.SkewRatio * 100 ? 3 : factor >= Thresholds.SkewRatio * 10 ? 2 : 1;
            }
        }

        // Colour of the arrow, -3..3: rows read against returned first (warm, like more rows than estimated), else the estimate; 0 the plain one
        public int ArrowDivergence
        {
            get
            {
                var read = ReadDivergence;
                return read != 0 ? read : EstimateDivergence;
            }
        }

        // "Physical (Logical)" when they differ; a lookup is "Key Lookup" / "RID Lookup" as on the diagram (physically
        // it is a seek)
        public string DisplayName => Lookup ? LookupKind :
            string.IsNullOrEmpty(LogicalOp) || LogicalOp == PhysicalOp ? PhysicalOp : PhysicalOp + " (" + LogicalOp + ")";

        #endregion
    }
}
