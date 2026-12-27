using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ExecutionPlan.Core.Diagram;
using ExecutionPlan.Core.Text;

namespace ExecutionPlan.Core
{
    // Properties of a statement or an operator as SSMS lists them, from the model alone: XML names in words, derived
    // figures, counters with a row per thread, what the model does not name (Extras) last. The tooltips open with the same rows (Summary)
    public static class PlanProperties
    {
        #region Statement

        // A row per wait, the longest first, with its time and share (the tooltip's "Wait Stats"): a statement's, or a
        // plan's summed for the Overview's tooltip
        public static IReadOnlyList<PlanProperty> WaitRows(IEnumerable<PlanWait> waits)
        {
            var list = waits.ToList();
            var waited = list.Sum(w => (double)w.WaitTimeMs);
            return list.OrderByDescending(w => w.WaitTimeMs).Select(w =>
            {
                var share = waited > 0 ? w.WaitTimeMs * 100.0 / waited : (double?)null;
                return new PlanProperty(w.WaitType, Figures.Duration(w.WaitTimeMs) + (share.HasValue ? Figures.Share(share) : ""))
                {
                    Category = "Waits", Share = share, ShareKind = share.HasValue ? ShareKind.Wait : ShareKind.None, Show = TipShow.Table
                };
            }).ToList();
        }

        // A statement's groups (Summary, also the tooltip's), then Others: what the model does not name. Parameters,
        // statistics, missing indexes and warnings have their own panels
        public static IReadOnlyList<PlanProperty> OfStatement(PlanStatement st)
        {
            if (st == null) return PlanProperty.NoChildren;
            var rows = Summary(st).ToList();
            foreach (var extra in Extras(st.Extras))
            {
                // One the panel names goes last in its group, the rest to Others
                extra.Category = extra.Category ?? "Others";
                var at = rows.FindLastIndex(r => r.Category == extra.Category);
                rows.Insert(at < 0 ? rows.Count : at + 1, extra);
            }
            return rows;
        }

        // A statement's groups in order: what it is, actual figures, estimates, memory grant, waits, dispatcher, SET
        // options, trace flags. Marked where a warning rests on a value
        public static IReadOnlyList<PlanProperty> Summary(PlanStatement st)
        {
            var rows = new List<PlanProperty>();
            void Row(string group, string name, string value, double? share = null, ShareKind kind = ShareKind.None, IReadOnlyList<PlanProperty> children = null, TipShow show = TipShow.Row)
            {
                if (string.IsNullOrEmpty(value)) return;
                // Memory grant, waits, dispatcher, SET options and trace flags: a table each in the tooltip
                if (show == TipShow.Row && (group == "Memory Grant" || group == "Waits" || group == "Options" || group == "Trace Flags" || group == "Dispatcher")) show = TipShow.Table;
                // The memory figures' share is their bar alone: no percent written
                var written = share.HasValue && kind != ShareKind.Memory ? Figures.Share(share) : "";
                rows.Add(new PlanProperty(name, value + written, children) { Category = group, Share = share, ShareKind = share.HasValue ? kind : ShareKind.None, Show = show });
            }
            string Int(int? v) => v?.ToString(CultureInfo.InvariantCulture);
            var hw = st.OptimizerHardware;

            // Text a section of the tooltip (DiagramData: at its end, cut), parent object and handles the panel's
            Row("Statement", "Statement ID", Int(st.StatementId));
            Row("Statement", "Statement Type", st.StatementType);
            Row("Statement", "Statement", DiagramData.StatementLine(st.StatementText, int.MaxValue), show: TipShow.None);
            Row("Statement", "Parent Object ID", st.ParentObjectId, show: TipShow.None);
            // Procedure the statement calls or is part of, or its function; the cursor it declares (its operation is the statement's name on the diagram)
            if (st.RoutineKind != null) Row("Statement", st.RoutineKind, st.Routine);
            Row("Statement", "Natively Compiled", Switch(st.NativelyCompiled));
            Row("Statement", "Cursor Name", st.CursorName);
            Row("Statement", "Cursor Actual Type", st.CursorType);
            Row("Statement", "Cursor Requested Type", st.CursorRequestedType);
            Row("Statement", "Cursor Concurrency", st.CursorConcurrency);
            Row("Statement", "Forward Only", Switch(st.CursorForwardOnly));
            Row("Statement", "External Distributed Computation", st.ExternalShowplan, show: TipShow.None);
            Row("Statement", "Clustered Mode", Switch(st.Plan?.ClusteredMode), show: TipShow.None); // The document's: a distributed engine's plan
            Row("Statement", "Query Hash", st.QueryHash);
            Row("Statement", "Query Plan Hash", st.QueryPlanHash);
            Row("Statement", "Query Variant ID", Int(st.QueryVariantId));
            Row("Statement", "Batch SQL Handle", st.BatchSqlHandle, show: TipShow.None);
            Row("Statement", "Statement SQL Handle", st.StatementSqlHandle, show: TipShow.None);
            Row("Statement", "Degree of Parallelism", Int(st.DegreeOfParallelism));
            Row("Statement", "Non-Parallel Plan Reason", st.NonParallelPlanReason);
            Row("Statement", "Branches", Int(st.ThreadBranches));
            Row("Statement", "Used Threads", Int(st.UsedThreads));
            if (st.ThreadReservations.Count > 0)
                Row("Statement", "Reserved Threads", Figures.Count(st.ThreadReservations.Sum(r => (long)r.Value)), children: st.ThreadReservations.Count > 1
                    ? st.ThreadReservations.Select(r => new PlanProperty("Node " + r.Key.ToString(CultureInfo.InvariantCulture), Figures.Count(r.Value))).ToList() : null);
            Row("Statement", "Contains Inline Scalar T-SQL UDFs", Switch(st.ContainsInlineScalarTsqlUdfs));

            // Total (100 %), then the own time the root operator does not account for ("+58 ms" on the node), scalar UDFs, compilation
            Row("Actual", "Actual Elapsed Time", Figures.Duration(st.DurationMs), st.DurationMs.HasValue ? 100 : (double?)null, ShareKind.Duration);
            Row("Actual", "Actual Elapsed CPU Time", Figures.Duration(st.CpuMs), st.CpuMs.HasValue ? 100 : (double?)null, ShareKind.Cpu);
            Row("Actual", "Operator Elapsed Time", Figures.Duration(st.ElapsedStepMs), DiagramLayout.StatementShare(st, DiagramCostMode.Duration), ShareKind.Duration);
            Row("Actual", "Operator CPU Time", Figures.Duration(st.CpuStepMs), DiagramLayout.StatementShare(st, DiagramCostMode.Cpu), ShareKind.Cpu);
            Row("Actual", "UDF Elapsed Time", Figures.Duration(st.UdfElapsedTimeMs));
            Row("Actual", "UDF CPU Time", Figures.Duration(st.UdfCpuTimeMs));
            Row("Actual", "Compile Time", Figures.Duration(st.CompileTimeMs));
            Row("Actual", "Compile CPU", Figures.Duration(st.CompileCpuMs));
            Row("Actual", "Compile Memory", Figures.Size(st.CompileMemoryKb));
            Row("Actual", "Max Compile Memory", Figures.Size(hw?.MaxCompileMemory));
            Row("Actual", "Cached Plan Size", Figures.Size(st.CachedPlanSizeKb));
            Row("Actual", "Optimization Level", st.OptimizationLevel);
            Row("Actual", "Reason For Early Termination Of Statement Optimization", st.EarlyAbortReason);
            Row("Actual", "Cardinality Estimation Model", Int(st.CardinalityEstimationModelVersion));
            if (st.BatchModeOnRowStoreUsed == true) Row("Actual", "Batch Mode On RowStore Used", "True"); // Only when it was
            Row("Actual", "Retrieved From Cache", Switch(st.RetrievedFromCache)); // Either way: a plan compiled now says so

            Row("Estimated", "Estimated Subtree Cost", Figures.Cost(st.SubtreeCost));
            // What the cost is made of, as the Statements grid splits it: the operators' CPU times executions, the rest
            // I/O (PlanStatement.IoCost, negative when a row goal took the cost below the CPU). No shares: a repeated operator's CPU is overstated
            if (st.Operators.Count > 0)
            {
                var io = Math.Abs(st.IoCost) < 1e-9 ? 0 : st.IoCost; // A difference of doubles: no "-0" for none
                Row("Estimated", "Estimated CPU Cost", Figures.Cost(st.EstimateCpuTotal));
                Row("Estimated", "Estimated I/O Cost", Figures.Cost(io));
            }
            // No operator cost (a statement's is 0). A statement runs once: no row per execution, the number would be the same
            Row("Estimated", "Estimated Number of Rows for All Executions", Figures.Grouped(st.EstimateRows));
            Row("Estimated", "Estimated Available Degree of Parallelism", Int(hw?.EstimatedAvailableDegreeOfParallelism));
            Row("Estimated", "Estimated Available Memory Grant", Figures.Size(hw?.EstimatedAvailableMemoryGrant));
            Row("Estimated", "Estimated Pages Cached", hw?.EstimatedPagesCached.HasValue == true ? Figures.Count(hw.EstimatedPagesCached.Value) : null);

            // QueryPlan/@MemoryGrant when MemoryGrantInfo has none or another figure. Shares and bars are of the largest figure; Max Query Memory is a limit and does not count
            var g = st.MemoryGrant;
            var showGrant = g?.GrantedMemory == null || g.GrantedMemory != st.MemoryGrantKb;
            var largest = new[] { showGrant ? st.MemoryGrantKb : null, g?.RequestedMemory, g?.GrantedMemory, g?.MaxUsedMemory, g?.RequiredMemory, g?.DesiredMemory,
                g?.SerialRequiredMemory, g?.SerialDesiredMemory, g?.LastRequestedMemory }.Max() ?? 0;
            void Memory(string name, long? kb) => Row("Memory Grant", name, Figures.Size(kb), kb.HasValue && largest > 0 ? kb.Value * 100.0 / largest : (double?)null, ShareKind.Memory);
            if (showGrant) Memory("Memory Grant", st.MemoryGrantKb);
            if (g != null)
            {
                Memory("Max Used Memory", g.MaxUsedMemory);
                Memory("Requested Memory", g.RequestedMemory);
                Memory("Granted Memory", g.GrantedMemory);
                Memory("Required Memory", g.RequiredMemory);
                Memory("Desired Memory", g.DesiredMemory);
                Memory("Serial Required Memory", g.SerialRequiredMemory);
                Memory("Serial Desired Memory", g.SerialDesiredMemory);
                Memory("Last Requested Memory", g.LastRequestedMemory);
                Row("Memory Grant", "Max Query Memory", Figures.Size(g.MaxQueryMemory));
                Row("Memory Grant", "Grant Wait Time", g.GrantWaitTime.HasValue ? DiagramText.Ms(g.GrantWaitTime) : null);
                Row("Memory Grant", "Memory Grant Feedback Adjusted", g.MemoryGrantFeedbackAdjusted);
            }

            rows.AddRange(WaitRows(st.Waits));
            // Predicates that choose among a statement's plans: kind and text, a parameter sensitive one's boundaries and statistics under it
            foreach (var d in st.Dispatcher)
            {
                var details = new List<PlanProperty>();
                if (d.LowBoundary.HasValue) details.Add(new PlanProperty("Low Boundary", Figures.Grouped(d.LowBoundary.Value)));
                if (d.HighBoundary.HasValue) details.Add(new PlanProperty("High Boundary", Figures.Grouped(d.HighBoundary.Value)));
                foreach (var s in d.Statistics)
                    details.Add(new PlanProperty("Statistics", string.Join(".", new[] { s.Database, s.Schema, s.Table, s.Statistics }.Where(p => !string.IsNullOrEmpty(p)))));
                Row("Dispatcher", d.Kind, d.Predicate ?? "", children: details.Count > 0 ? details : null);
            }
            foreach (var o in st.SetOptions)
                Row("Options", o.Key, Switch(Figures.Flag(o.Value)) ?? o.Value);
            // Trace flags by scope and when they were on ("Global/Compile", "Global/Run", "Global/Compile/Run"), by number
            var flags = st.CompileTimeTraceFlags.Select(f => new { f.Value, f.Scope, Compile = true })
                .Concat(st.RuntimeTraceFlags.Select(f => new { f.Value, f.Scope, Compile = false }))
                .GroupBy(f => new { f.Value, f.Scope })
                .Select(f => new { f.Key.Value, f.Key.Scope, When = f.Any(x => x.Compile) && f.Any(x => !x.Compile) ? "Compile/Run" : f.Any(x => x.Compile) ? "Compile" : "Run" });
            foreach (var set in flags.GroupBy(f => (string.IsNullOrEmpty(f.Scope) ? "" : f.Scope + "/") + f.When).OrderBy(x => x.Key, StringComparer.Ordinal))
                Row("Trace Flags", set.Key, string.Join(", ", set.Select(f => f.Value).OrderBy(v => v).Select(v => v.ToString(CultureInfo.InvariantCulture))));
            Mark(rows, st.Warnings);
            return rows;
        }

        // A switch the plan wrote as True / False; null when it left it out
        private static string Switch(bool? value) => value.HasValue ? (value.Value ? "True" : "False") : null;

        #endregion

        #region Operator

        // An operator's Common, Actual, Estimated and Object groups (Summary) with a row per thread under a parallel operator's counters, several objects as a list, then Other
        public static IReadOnlyList<PlanProperty> OfOperator(PlanOperator op)
        {
            if (op == null) return PlanProperty.NoChildren;
            var objectList = op.Objects.Count > 1;
            var rows = Summary(op).Where(r => !(objectList && r.Category == "Object" && r.Name != "Table Cardinality")).ToList();
            var threads = op.Threads; // Unpacked on every read: once here for all the counters' rows
            if (threads.Count > 0)
                for (var i = 0; i < rows.Count; i++)
                    if (ThreadCounters.TryGetValue(rows[i].Name, out var counter))
                    {
                        var perThread = counter == ThreadCounter.ElapsedMs ? ElapsedThreadRows(threads, op) : ThreadRows(threads, counter);
                        if (perThread != null) rows[i] = rows[i].WithChildren(perThread);
                    }
            if (objectList)
            {
                // The list in the Object group, before the table's cardinality; the tooltip shows the first object
                var objects = op.Objects.Select((o, i) => new PlanProperty("[" + (i + 1).ToString(CultureInfo.InvariantCulture) + "]", ObjectName(o))).ToList();
                var at = rows.FindIndex(r => r.Category == "Object");
                rows.Insert(at < 0 ? rows.Count : at, new PlanProperty("Object", Summary(objects), objects) { Category = "Object", Show = TipShow.None });
            }
            rows.AddRange(Other(op));
            return rows;
        }

        #endregion

        #region Threads

        // The counters of the Actual rows that have a row per thread, by the row's name
        private static readonly Dictionary<string, ThreadCounter> ThreadCounters = new Dictionary<string, ThreadCounter>(StringComparer.Ordinal)
        {
            ["Actual Elapsed Time"] = ThreadCounter.ElapsedMs,
            ["Actual Elapsed CPU Time"] = ThreadCounter.CpuMs,
            ["Number of Executions"] = ThreadCounter.Executions,
            ["Actual Number of Rows Read"] = ThreadCounter.RowsRead,
            ["Actual Number of Rows for All Executions"] = ThreadCounter.Rows,
            ["Actual Number of Batches"] = ThreadCounter.Batches,
            ["Actual Logical Reads"] = ThreadCounter.LogicalReads,
            ["Actual Physical Reads"] = ThreadCounter.PhysicalReads,
            ["Actual Read Aheads"] = ThreadCounter.ReadAheads,
            ["Actual LOB Logical Reads"] = ThreadCounter.LobLogicalReads,
            ["Actual LOB Physical Reads"] = ThreadCounter.LobPhysicalReads,
            ["Actual LOB Read Aheads"] = ThreadCounter.LobReadAheads,
            ["Actual Scans"] = ThreadCounter.Scans,
            ["Actual End of Scans"] = ThreadCounter.EndOfScans,
            ["Actual Rebinds"] = ThreadCounter.Rebinds,
            ["Actual Rewinds"] = ThreadCounter.Rewinds,
            ["Actual Row Requalifications"] = ThreadCounter.RowRequalifications,
            ["Actual Locally Aggregated Rows"] = ThreadCounter.LocallyAggregatedRows,
            ["Actual Segment Reads"] = ThreadCounter.SegmentReads,
            ["Actual Segment Skips"] = ThreadCounter.SegmentSkips,
            ["Input Memory Grant"] = ThreadCounter.InputMemoryGrant,
            ["Output Memory Grant"] = ThreadCounter.OutputMemoryGrant,
            ["Used Memory Grant"] = ThreadCounter.UsedMemoryGrant,
        };

        // A counter's figure as its row writes it: a time, a size in KB, else a count
        private static string Format(ThreadCounter c, long v)
        {
            switch (c)
            {
                case ThreadCounter.ElapsedMs: case ThreadCounter.CpuMs: return Figures.Duration(v);
                case ThreadCounter.InputMemoryGrant: case ThreadCounter.OutputMemoryGrant: case ThreadCounter.UsedMemoryGrant: return Figures.Size(v);
                default: return Figures.Grouped(v);
            }
        }


        // A counter's row per thread with its share of their sum; null under two threads (the counter's row says it all)
        private static IReadOnlyList<PlanProperty> ThreadRows(IReadOnlyList<PlanThread> threads, ThreadCounter counter)
        {
            var values = threads.Where(t => t[counter].HasValue).OrderBy(t => t.Thread).ToList();
            if (values.Count < 2) return null;
            var sum = values.Sum(t => (double)t[counter].Value);
            return values.Select(t =>
            {
                var v = t[counter].Value;
                var share = sum > 0 ? v / sum * 100 : (double?)null;
                return new PlanProperty("Thread " + t.Thread.ToString(CultureInfo.InvariantCulture), Format(counter, v) + Figures.Share(share))
                    { Share = share, ShareKind = ShareKind.Thread };
            }).ToList();
        }

        // Elapsed time per thread, laid out so the operator's figure can be read off (OperatorTimes): threads run side
        // by side, so shares are of the operator's time, not of their sum. In a parallel branch it is thread 0's offset
        // plus the slowest worker (61.5 % + 38.5 % = 100 %)
        // An operator on thread 0 above such branches: its thread's figure, then what was counted twice and taken off
        private static IReadOnlyList<PlanProperty> ElapsedThreadRows(IReadOnlyList<PlanThread> threads, PlanOperator op)
        {
            var values = threads.Where(t => t[ThreadCounter.ElapsedMs].HasValue).OrderBy(t => t.Thread).ToList();
            if (values.Count == 0 || !(op.ActualElapsedMs is long elapsed)) return null;
            if (values.Count == 1)
            {
                var reported = values[0][ThreadCounter.ElapsedMs].Value;
                if (reported <= elapsed) return null; // The row says it all
                return new[]
                {
                    new PlanProperty("Thread " + values[0].Thread.ToString(CultureInfo.InvariantCulture), Figures.Duration(reported)),
                    new PlanProperty("Offset counted twice", "−" + Figures.Duration(reported - elapsed)),
                };
            }
            var parallel = values.Any(t => t.Thread != 0);
            return values.Select(t =>
            {
                var v = t[ThreadCounter.ElapsedMs].Value;
                var share = elapsed > 0 ? v * 100.0 / elapsed : (double?)null;
                var name = "Thread " + t.Thread.ToString(CultureInfo.InvariantCulture) + (parallel && t.Thread == 0 && v > 0 ? " (offset)" : "");
                return new PlanProperty(name, Figures.Duration(v) + Figures.Share(share)) { Share = share, ShareKind = ShareKind.Thread };
            }).ToList();
        }

        #endregion

        #region Operator summary

        // An operator's Common, Actual, Estimated and Object rows with group, share, bar and mark, for the Properties
        // panel and the tooltip alike, so the two say the same
        public static IReadOnlyList<PlanProperty> Summary(PlanOperator op)
        {
            var rows = new List<PlanProperty>();
            void Row(string group, string name, string value, double? share = null, ShareKind kind = ShareKind.None)
            {
                if (string.IsNullOrEmpty(value)) return;
                rows.Add(new PlanProperty(name, value + (share.HasValue ? Figures.Share(share) : "")) { Category = group, Share = share, ShareKind = share.HasValue ? kind : ShareKind.None });
            }
            string Amount(double? v) => v.HasValue ? Figures.Grouped(v.Value) : null; // With thousands separators
            // A counter only some plans have, as its row writes it
            void Counter(string name, ThreadCounter c) { if (op.Counter(c) is long v) Row("Actual", name, Format(c, v)); }
            // One execution's rows: only when they say more than the rows for all executions
            void RowPerExecution(string group, string name, string all, string one) { if (one != all) Row(group, name, one); }

            Row("Common", "Node ID", op.NodeId.ToString(CultureInfo.InvariantCulture));
            foreach (var pair in new[] { DiagramData.Operation(op), DiagramData.ExecutionMode(op) }) Row("Common", pair.Key, pair.Value);

            // Times with the inputs as on the diagram (batch mode counts its own only; without counters its input's) and
            // their share of the statement; then the own ones, not for an operator without inputs: they are the same
            Row("Actual", "Actual Elapsed Time", Figures.Duration(op.ElapsedCumulativeMs), DiagramLayout.TotalShare(op, DiagramCostMode.Duration), ShareKind.Duration);
            Row("Actual", "Actual Elapsed CPU Time", Figures.Duration(op.CpuCumulativeMs), DiagramLayout.TotalShare(op, DiagramCostMode.Cpu), ShareKind.Cpu);
            if (op.Children.Count > 0)
            {
                Row("Actual", "Operator Elapsed Time", Figures.Duration(op.ElapsedStepMs), DiagramLayout.Share(op, DiagramCostMode.Duration), ShareKind.Duration);
                Row("Actual", "Operator CPU Time", Figures.Duration(op.CpuStepMs), DiagramLayout.Share(op, DiagramCostMode.Cpu), ShareKind.Cpu);
            }
            // Without runtime counters of its own (PlanOperator.ActualRowsInherited) it shows its input's as they are
            Row("Actual", "Number of Executions", Amount(op.ActualExecutions));
            Row("Actual", "Actual Number of Rows Read", Amount(op.ActualRowsRead));
            // The rows for all executions; one execution's only when they differ (the estimated ones alike)
            Row("Actual", "Actual Number of Rows for All Executions", Amount(op.ActualRows));
            if (op.ActualRows.HasValue && op.ActualExecutions > 1)
                RowPerExecution("Actual", "Actual Number of Rows Per Execution", Amount(op.ActualRows), Amount(op.ActualRows.Value / (double)op.ActualExecutions.Value));
            Row("Actual", "Actual Number of Batches", Amount(op.ActualBatches));
            // Logical reads (with LOB) with every input, which branch read most: only when an input read, else they are its own; then the own ones
            if (op.Children.Any(c => c.ActualReadsCumulative.HasValue))
                Row("Actual", "Actual Cumulative Total Reads", Amount(op.ActualReadsCumulative), DiagramLayout.TotalShare(op, DiagramCostMode.Io), ShareKind.Reads);
            Row("Actual", "Actual Logical Reads", Amount(op.ActualLogicalReads), op.ActualLogicalReads.HasValue ? DiagramLayout.Share(op, DiagramCostMode.Io) : null, ShareKind.Reads);
            Row("Actual", "Actual Physical Reads", Amount(op.ActualPhysicalReads));
            Row("Actual", "Actual Read Aheads", Amount(op.ActualReadAheads));
            Row("Actual", "Actual LOB Logical Reads", Amount(op.ActualLobLogicalReads));
            Row("Actual", "Actual LOB Physical Reads", Amount(op.ActualLobPhysicalReads));
            Row("Actual", "Actual LOB Read Aheads", Amount(op.ActualLobReadAheads));
            Row("Actual", "Actual Scans", Amount(op.ActualScans));
            Row("Actual", "Actual End of Scans", Amount(op.ActualEndOfScans));
            Row("Actual", "Actual Rebinds", Amount(op.ActualRebinds));
            Row("Actual", "Actual Rewinds", Amount(op.ActualRewinds));
            Row("Actual", "Actual Row Requalifications", Amount(op.ActualRowRequalifications));
            // Adaptive Join's actual join, interleaved function, columnstore segments and locally aggregated rows, memory granted and used
            Row("Actual", "Actual Join Type", op.ActualJoinType);
            Row("Actual", "Is Interleaved Executed", Switch(op.IsInterleavedExecuted));
            Counter("Actual Segment Reads", ThreadCounter.SegmentReads);
            Counter("Actual Segment Skips", ThreadCounter.SegmentSkips);
            Counter("Actual Locally Aggregated Rows", ThreadCounter.LocallyAggregatedRows);
            Counter("Input Memory Grant", ThreadCounter.InputMemoryGrant);
            Counter("Output Memory Grant", ThreadCounter.OutputMemoryGrant);
            Counter("Used Memory Grant", ThreadCounter.UsedMemoryGrant);
            // What went through, as the arrow out of the operator writes it in an actual plan: the group's last row
            Row("Actual", "Actual Data Size", op.ActualDataSize.HasValue ? Figures.Bytes(op.ActualDataSize.Value) : null);

            // Costs with their shares of the statement (the subtree's only with inputs: else it is the operator's)
            if (op.Children.Count > 0) Row("Estimated", "Estimated Subtree Cost", Figures.Cost(op.SubtreeCost), op.SubtreeCostPercent, ShareKind.Cost);
            Row("Estimated", "Estimated Operator Cost", Figures.Cost(op.OperatorCost), op.CostPercent, ShareKind.Cost);
            // CPU and I/O of one execution, no share: times the executions they overstate a repeated operator far beyond its cost (a spool's index is built once)
            Row("Estimated", "Estimated CPU Cost", Figures.Cost(op.EstimateCpu));
            Row("Estimated", "Estimated I/O Cost", Figures.Cost(op.EstimateIo));
            Row("Estimated", "Estimated Number of Executions", Amount(op.EstimateExecutions));
            Row("Estimated", "Estimated Number of Rows to be Read", Amount(op.EstimateRowsRead));
            Row("Estimated", "Estimated Number of Rows for All Executions", Amount(op.EstimateRowsTotal));
            RowPerExecution("Estimated", "Estimated Number of Rows Per Execution", Amount(op.EstimateRowsTotal), Amount(op.EstimateRows));
            Row("Estimated", "Estimated Rebinds", Amount(op.EstimateRebinds));
            Row("Estimated", "Estimated Rewinds", Amount(op.EstimateRewinds));
            if (op.AvgRowSize.HasValue)
            {
                Row("Estimated", "Estimated Row Size", Figures.Bytes(op.AvgRowSize.Value));
                Row("Estimated", "Estimated Data Size", Figures.Bytes(op.EstimatedDataSize.Value)); // The rows it hands on, all executions
            }
            Row("Estimated", "Estimated Rows Without Row Goal", Amount(op.EstimateRowsWithoutRowGoal));

            var o = op.Object;
            if (o != null)
            {
                Row("Object", "Alias", o.Alias);
                Row("Object", "Server", o.Server);
                Row("Object", "Database", o.Database);
                Row("Object", "Schema", o.Schema);
                Row("Object", "Table", o.Table);
                Row("Object", "Index", o.Index);
                Row("Object", "Index Kind", o.IndexKind);
                Row("Object", "Storage", o.Storage ?? op.Storage);
                Row("Object", "Filtered", o.Filtered);
                Row("Object", "Clone Access Scope", o.CloneAccessScope);
                Row("Object", "Online Inbuild Index", o.OnlineInbuildIndex);
                Row("Object", "Online Index Build Mapping Index", o.OnlineIndexBuildMappingIndex);
                Row("Object", "Graph Work Table Type", o.GraphWorkTableType);
                Row("Object", "Graph Work Table Identifier", o.GraphWorkTableIdentifier);
            }
            Row("Object", "Table Cardinality", Amount(op.TableCardinality));
            Mark(rows, op.Warnings);
            return rows;
        }

        #endregion

        #region Other properties

        // An operator's Other rows in order: figures and switches, expressions, column lists and output, extras. The panel
        // shows them all, the tooltip a set figure or switch as a row, an expression or list as a section (PlanProperty.Show)
        public static IReadOnlyList<PlanProperty> Other(PlanOperator op) => Other(op, true);

        // For the tooltip (panel false) a list is its lines alone, without the joined value and rows only the panel
        // shows: a tooltip is built on every hover
        internal static IReadOnlyList<PlanProperty> Other(PlanOperator op, bool panel)
        {
            var rows = new List<PlanProperty>();
            void Row(string name, string value, IReadOnlyList<PlanProperty> children = null, TipShow show = TipShow.Row, IReadOnlyList<string> lines = null)
            {
                if (!string.IsNullOrEmpty(value) || children != null)
                    rows.Add(new PlanProperty(name, value, children) { Category = "Other", Show = show, Lines = lines });
            }
            // A switch in the tooltip only when it is set
            void Flag(string name, bool? value) => Row(name, Switch(value), show: value == true ? TipShow.Row : TipShow.None);
            void Expression(string name, string text) => Row(name, text, show: TipShow.Expression, lines: text == null ? null : new[] { text });
            void List(string name, IReadOnlyList<string> items, TipShow show = TipShow.Lines)
            {
                if (items.Count == 0) return;
                if (panel) Row(name, string.Join(", ", items), items.Count > 1 ? Items(items) : null, show, items);
                else Row(name, items[0], null, show, items);
            }
            // Columns: qualified in the panel, short in the tooltip, as its output list
            void Columns(string name, IReadOnlyList<string> items) => List(name, panel ? items : items.Select(OperatorCatalog.ShortColumn).ToList());

            if (op.TopRows.HasValue) Row("Top Rows", Figures.Count(op.TopRows.Value)); // The N of a TopN Sort
            Flag("Ordered", op.Ordered);
            Row("Scan Direction", op.ScanDirection);
            Flag("Forced Index", op.Switch(OperatorSwitch.ForcedIndex));
            Flag("Force Scan", op.ForceScan);
            Flag("Force Seek", op.Switch(OperatorSwitch.ForceSeek));
            Flag("No Expand", op.NoExpandHint);
            Flag("Many To Many", op.Switch(OperatorSwitch.ManyToMany));
            if (op.Parallel) Row("Parallel", "True"); // Only a parallel operator's
            Flag("Partitioned", op.Switch(OperatorSwitch.Partitioned));
            if (op.PartitionsAccessed.HasValue)
                Row("Partitions Accessed", Figures.Count(op.PartitionsAccessed.Value) + (op.PartitionRanges.Count > 0 ? " (" + string.Join(", ", op.PartitionRanges) + ")" : ""));
            if (op.Object == null) Row("Storage", op.Storage); // With an object, the Object group's
            Flag("Bitmap Creator", op.BitmapCreator);
            Flag("Distinct", op.Distinct);
            Flag("DML Request Sort", op.DmlRequestSort);
            Flag("Optimized", op.Optimized);
            Flag("Stack", op.Stack);
            Flag("Startup Expression", op.StartupExpression);
            Flag("With Ordered Prefetch", op.WithOrderedPrefetch);
            Flag("With Unordered Prefetch", op.WithUnorderedPrefetch);
            Flag("Row Count", op.RowCount);
            Flag("Is Percent", op.IsPercent);
            Flag("With Ties", op.WithTies);
            Row("Partitioning Type", op.PartitioningType);
            Row("UDX Name", op.UdxName);
            // One row, short: "IN: 0.25, OUT: 0.5", or "IN/OUT: 0.25" when the two are the same
            if (op.MemoryFractionInput.HasValue && op.MemoryFractionInput == op.MemoryFractionOutput)
                Row("Memory Fractions", "IN/OUT: " + Figures.Plain(op.MemoryFractionInput.Value));
            else if (op.MemoryFractionInput.HasValue || op.MemoryFractionOutput.HasValue)
                Row("Memory Fractions", string.Join(", ", new[]
                {
                    op.MemoryFractionInput.HasValue ? "IN: " + Figures.Plain(op.MemoryFractionInput.Value) : null,
                    op.MemoryFractionOutput.HasValue ? "OUT: " + Figures.Plain(op.MemoryFractionOutput.Value) : null,
                }.Where(p => p != null)));

            // The seek: its key sets as the tooltip writes them (Prefix / Start / End of each key)
            List("Seek Predicates", op.SeekPredicateLines, TipShow.Seek);
            Expression("Predicate", op.Predicate);
            Expression("Residual", op.Residual);
            Expression("Probe Residual", op.ProbeResidual);
            Expression("Build Residual", op.BuildResidual);
            Expression("PassThru", op.PassThru);
            // Update's assignments, one an item (a line in the tooltip); what it inserts and what it updates apart
            foreach (var set in op.SetPredicates)
            {
                var items = PredicateFormatter.Items(set.Value);
                List(set.Key == null ? "Set Predicate" : "Set Predicate (" + set.Key + ")",
                    panel ? items : items.Select(i => PredicateFormatter.ShortenAssignment(i, op.Object?.Table)).ToList());
            }
            Columns("Hash Keys Build", op.HashKeysBuild);
            Columns("Hash Keys Probe", op.HashKeysProbe);
            // Merge's join columns: the panel's only (the tooltip has the Residual and the inputs' output lists)
            List("Outer Side Join Columns", op.OuterSideJoinColumns, TipShow.None);
            List("Inner Side Join Columns", op.InnerSideJoinColumns, TipShow.None);
            Columns("Outer References", op.OuterReferences);
            Columns("Order By", op.OrderBy);
            Columns("Group By", op.GroupBy);
            Columns("Partition Columns", op.PartitionColumns);
            // In the tooltip only when the operator outputs nothing (an insert's, an update's): else the output says it
            List("Defined Values", op.DefinedValues, op.OutputList.Count == 0 ? TipShow.Lines : TipShow.None);
            Expression("Top Expression", op.TopExpression);
            List("Parameter List", op.ParameterList);
            List("Named Parameters", op.NamedParameters);
            Columns("UDX Columns", op.UdxColumns);
            List("Values", op.Values);
            // The warnings: the tooltip draws its own block of them
            if (op.Warnings.Count > 0)
            {
                var warnings = op.Warnings.Select(w => new PlanProperty(w.Type ?? "", DiagramData.WarningText(w))).ToList();
                Row("Warnings", string.Join(", ", op.Warnings.Select(w => w.Type).Distinct()), warnings, TipShow.None);
            }
            List("Output List", op.OutputList);

            // What the model does not name (a newer schema's), last; one named like a group's rows goes to that group
            foreach (var extra in Extras(op.Extras)) { extra.Category = extra.Category ?? CategoryOf(extra.Name); rows.Add(extra); }
            return rows;
        }

        // What the model does not name: a row per name (a repeated one is a list), switches as True / False. Those in
        // Named come first, in words, in its order and group; the rest as the XML names them
        private static IEnumerable<PlanProperty> Extras(IReadOnlyList<PlanExtra> extras) =>
            extras.GroupBy(e => e.Name, StringComparer.Ordinal)
                .OrderBy(g => NamedAt.TryGetValue(g.Key, out var at) ? at : int.MaxValue).ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase).Select(g =>
                {
                    var named = NamedAt.TryGetValue(g.Key, out var at) ? Named[at] : default;
                    var items = g.Select(e => Switch(named.Switch && (e.Value == "1" || e.Value == "0") ? e.Value == "1" : Figures.Flag(e.Value)) ?? e.Value).ToList();
                    return new PlanProperty(named.Name ?? g.Key, string.Join(", ", items), items.Count > 1 ? Items(items) : null) { Category = named.Group };
                });

        // Attributes the model does not name that tell why a plan is as it is or what an operator does: name in words,
        // group (null: Other / Others), whether the schema has it as a switch (written 1 / 0 as often as true / false)
        // A statement's: plan guide, hints, forced plan, parameterization, DOP feedback, ... An operator's: Adaptive
        // Join estimate, Top's OFFSET, forced seek columns, remote source, exchange details, ...
        private static readonly (string Xml, string Name, string Group, bool Switch)[] Named =
        {
            ("PlanGuideName", "Plan Guide", "Statement", false),
            ("PlanGuideDB", "Plan Guide Database", "Statement", false),
            ("TemplatePlanGuideName", "Template Plan Guide", "Statement", false),
            ("TemplatePlanGuideDB", "Template Plan Guide Database", "Statement", false),
            ("QueryStoreStatementHintText", "Query Store Hint", "Statement", false),
            ("QueryStoreStatementHintId", "Query Store Hint ID", "Statement", false),
            ("QueryStoreStatementHintSource", "Query Store Hint Source", "Statement", false),
            ("UsePlan", "Use Plan", "Statement", true),
            ("ParameterizedText", "Parameterized Text", "Statement", false),
            ("ContainsLedgerTables", "Contains Ledger Tables", "Statement", true),
            ("ContainsInterleavedExecutionCandidates", "Contains Interleaved Execution Candidates", "Statement", true),
            ("EffectiveDegreeOfParallelism", "Effective Degree of Parallelism", "Statement", false),
            ("DOPFeedbackAdjusted", "DOP Feedback Adjusted", "Statement", false),
            ("UnmatchedIndexes", "Unmatched Indexes", "Statement", false),
            ("GuessedSelectivity", "Guessed Selectivity", "Statement", false),
            ("QueryCompilationReplay", "Query Compilation Replay", "Statement", false),
            ("OptimizationReplay", "Optimization Replay", "Statement", false),
            ("IsAdaptive", "Is Adaptive", null, true),
            ("EstimatedJoinType", "Estimated Join Type", "Estimated", false),
            ("AdaptiveThresholdRows", "Adaptive Threshold Rows", "Estimated", false),
            ("OffsetExpression", "Offset Expression", null, false),
            ("TieColumns", "Tie Columns", null, false),
            ("ForceSeekColumnCount", "Force Seek Column Count", null, false),
            ("DynamicSeek", "Dynamic Seek", null, true),
            ("PartitionId", "Partition ID", null, false),
            ("StarJoinInfo", "Star Join Info", null, false),
            ("IndexedViewInfo", "Indexed Views", null, false),
            ("RollupInfo", "Rollup Info", null, false),
            ("ForeignKeyReferencesCount", "Foreign Key References Count", null, false),
            ("NoMatchingIndexCount", "No Matching Index Count", null, false),
            ("PartialMatchingIndexCount", "Partial Matching Index Count", null, false),
            ("ForeignKeyReferenceCheck", "Foreign Key Reference Checks", null, false),
            ("RemoteSource", "Remote Source", null, false),
            ("RemoteObject", "Remote Object", null, false),
            ("RemoteQuery", "Remote Query", null, false),
            ("HashKeys", "Hash Keys", null, false),
            ("ProbeColumn", "Probe Column", null, false),
            ("Activation", "Activation", null, false),
            ("Remoting", "Remoting", null, true),
            ("LocalParallelism", "Local Parallelism", null, true),
            ("InRow", "In Row", null, true),
            ("OptimizedHalloweenProtectionUsed", "Optimized Halloween Protection Used", null, true),
            ("GroupExecuted", "Group Executed", null, true),
            ("RemoteDataAccess", "Remote Data Access", null, true),
            ("StatsCollectionId", "Stats Collection ID", null, false),
            ("GraphSequenceIdentifier", "Graph Sequence Identifier", null, false),
            ("IsGraphDBTransitiveClosure", "Is Graph DB Transitive Closure", null, true),
        };
        private static readonly Dictionary<string, int> NamedAt = Named.Select((n, i) => (n.Xml, i)).ToDictionary(n => n.Xml, n => n.i, StringComparer.Ordinal);

        // A list's items as rows [1], [2], ...
        private static IReadOnlyList<PlanProperty> Items(IReadOnlyList<string> items) =>
            items.Select((v, i) => new PlanProperty("[" + (i + 1).ToString(CultureInfo.InvariantCulture) + "]", v)).ToList();

        // The group of a row the model does not name, by its name
        private static string CategoryOf(string name) =>
            name.StartsWith("Actual ", StringComparison.Ordinal) ? "Actual" : name.StartsWith("Estimated ", StringComparison.Ordinal) ? "Estimated" : "Other";

        #endregion

        #region The values the warnings rest on

        // Rows behind the labels a warning names (PlanWarning.Evidence); "a|b" is row a, else b (a is shown only when it says more than b: the plan's memory grant)
        private static readonly Dictionary<string, string> Evidence = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Actual Rows"] = "Actual Number of Rows for All Executions",
            ["Actual Rows Read"] = "Actual Number of Rows Read",
            ["Actual Executions"] = "Number of Executions",
            ["Actual Rebinds"] = "Actual Rebinds",
            ["Actual Rewinds"] = "Actual Rewinds",
            ["Actual Logical Reads"] = "Actual Logical Reads",
            ["Estimated Rows"] = "Estimated Number of Rows for All Executions",
            ["Estimated Rows To Be Read"] = "Estimated Number of Rows to be Read",
            ["Estimated Executions"] = "Estimated Number of Executions",
            ["Estimated Operator Cost"] = "Estimated Operator Cost",
            ["Estimated Row Size"] = "Estimated Row Size",
            ["Table Cardinality"] = "Table Cardinality",
            ["Object"] = "Table",
            ["Reason For Early Termination"] = "Reason For Early Termination Of Statement Optimization",
            ["Compile CPU"] = "Compile CPU",
            ["Degree of Parallelism"] = "Degree of Parallelism",
            ["Elapsed Time"] = "Actual Elapsed Time",
            ["CPU Time"] = "Actual Elapsed CPU Time",
            ["UDF Elapsed Time"] = "UDF Elapsed Time",
            ["UDF CPU Time"] = "UDF CPU Time",
            ["Non-Parallel Plan Reason"] = "Non-Parallel Plan Reason",
            ["Memory Grant"] = "Memory Grant|Granted Memory",
            ["Granted"] = "Granted Memory",
            ["Max Used"] = "Max Used Memory",
            ["Used Memory Grant"] = "Used Memory Grant",
            ["Grant Wait Time"] = "Grant Wait Time",
        };

        private static void Mark(List<PlanProperty> rows, IEnumerable<PlanWarning> warnings)
        {
            foreach (var label in warnings.SelectMany(w => w.Evidence).Distinct())
            {
                if (!Evidence.TryGetValue(label, out var name)) continue;
                var row = name.Split('|').Select(n => rows.FirstOrDefault(r => r.Name == n)).FirstOrDefault(r => r != null);
                if (row != null) row.Marked = true;
            }
        }

        #endregion

        #region Values

        // A list's value: its items' values, when they have one
        private static string Summary(IEnumerable<PlanProperty> items)
        {
            var values = items.Select(i => i.Value).Where(v => v.Length > 0).ToList();
            return values.Count == 0 ? "" : string.Join(", ", values);
        }

        // [Server].[Database].[Schema].[Table].[Index] [Alias], the parts there are
        private static string ObjectName(PlanObject o)
        {
            var name = string.Join(".", new[] { o.Server, o.Database, o.Schema, o.Table, o.Index }.Where(p => !string.IsNullOrEmpty(p)));
            return o.Alias != null ? name + " " + o.Alias : name;
        }

        #endregion
    }
}
