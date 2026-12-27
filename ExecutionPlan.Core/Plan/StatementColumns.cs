using ExecutionPlan.Core.Diagram;
using System;
using System.Collections.Generic;

namespace ExecutionPlan.Core
{
    // A column of the Statements grid as a value of a statement; the designer's columns name one of these by Name (DesignerTests checks the headers)
    public sealed class StatementColumn
    {
        internal StatementColumn(string name, string header, Type type, Func<PlanStatement, object> value)
        {
            Name = name; Header = header; Type = type; _value = value;
        }

        private readonly Func<PlanStatement, object> _value;

        // The field a grid column of the designer names
        public string Name { get; }
        // The column header
        public string Header { get; }
        // The type of the values (for sorting): int, long, double, bool or string
        public Type Type { get; }

        // The value of a statement; null when it has none (an estimated plan has no actual rows)
        public object Value(PlanStatement statement) => _value(statement);
    }

    // Columns of the statements table in display order. All figures are the model's aggregates (PlanStatement.*)
    public static class StatementColumns
    {
        public const string TopWaitHeader = "Top wait", StatementHeader = "Statement";

        // Top wait cell: the longest wait (the first of equals) and its share of all the waits' time; a lone one has no share
        public static string TopWait(IReadOnlyList<PlanWait> waits)
        {
            PlanWait top = null;
            long total = 0;
            foreach (var w in waits)
            {
                total += w.WaitTimeMs;
                if (top == null || w.WaitTimeMs > top.WaitTimeMs) top = w;
            }
            return top == null ? null : top.WaitType + (waits.Count > 1 && total > 0 ? Figures.Share(top.WaitTimeMs * 100.0 / total) : "");
        }

        public static readonly IReadOnlyList<StatementColumn> All = new[]
        {
            new StatementColumn("Batch", "Batch", typeof(int), s => s.BatchIndex),
            new StatementColumn("Stmt", "STMT", typeof(int), s => s.StatementId),
            new StatementColumn("SubtreeCost", "Cost", typeof(double), s => s.SubtreeCost),
            new StatementColumn("Type", "Type", typeof(string), s => s.StatementType),
            new StatementColumn("Statement", StatementHeader, typeof(string), s => DiagramData.StatementLine(s.StatementText, 400) ?? ""),
            new StatementColumn("CompileMs", "Compile", typeof(double), s => s.CompileTimeMs),
            new StatementColumn("DurationMs", "Duration", typeof(long), s => s.DurationMs),
            new StatementColumn("CpuMs", "CPU", typeof(long), s => s.CpuMs),
            new StatementColumn("WaitMs", "Wait", typeof(long), s => s.TotalWaitMs), // WaitStats total; the grid's tooltip has the breakdown
            new StatementColumn("TopWait", TopWaitHeader, typeof(string), s => TopWait(s.Waits)),
            new StatementColumn("LogicalReads", "Reads", typeof(long), s => s.TotalLogicalReads),
            new StatementColumn("EstRows", "Est. rows", typeof(double), s => s.EstimateRows),
            new StatementColumn("ActualRows", "Actual rows", typeof(long), s => s.ActualRows),
            new StatementColumn("UdfMs", "UDF", typeof(long), s => s.UdfElapsedTimeMs), // Time inside scalar UDFs (QueryTimeStats/@UdfElapsedTime, SQL Server 2017+)
            // Executions of the Key and RID Lookups (actual, else estimated): rows fetched one by one, not the operators
            new StatementColumn("Lookups", "Lookups", typeof(double), s => s.LookupExecutions),
            new StatementColumn("MissingIndexes", "Missing", typeof(int), s => s.MissingIndexes.Count),
            new StatementColumn("Warnings", "Warnings", typeof(int), s => s.WarningCount),
            new StatementColumn("Dop", "DOP", typeof(int), s => s.DegreeOfParallelism),
            new StatementColumn("PlanKb", "Plan", typeof(long), s => s.CachedPlanSizeKb),
            new StatementColumn("CompileMemoryKb", "Compile", typeof(long), s => s.CompileMemoryKb),
            new StatementColumn("GrantedKb", "Granted", typeof(long), s => s.GrantedMemoryKb), // The memory grant (MemoryGrantInfo/@GrantedMemory)
            new StatementColumn("Mode", "Mode", typeof(string), s => s.ExecutionModeSummary),
            new StatementColumn("OptimizationLevel", "Optimization", typeof(string), s => s.OptimizationLevel),
            new StatementColumn("CeModel", "CE", typeof(int), s => s.CardinalityEstimationModelVersion),
            new StatementColumn("FromCache", "Cached", typeof(bool), s => s.RetrievedFromCache),
            // Hidden at first (the column chooser shows them): the Properties panel's other figures, CPU inside UDFs, operators counted
            new StatementColumn("NonParallelReason", "Non-parallel Reason", typeof(string), s => s.NonParallelPlanReason),
            new StatementColumn("EarlyAbortReason", "Early Termination", typeof(string), s => s.EarlyAbortReason),
            new StatementColumn("MaxUsedKb", "Max used", typeof(long), s => s.MemoryGrant?.MaxUsedMemory),
            new StatementColumn("RequestedKb", "Requested", typeof(long), s => s.MemoryGrant?.RequestedMemory),
            new StatementColumn("RequiredKb", "Required", typeof(long), s => s.MemoryGrant?.RequiredMemory),
            new StatementColumn("DesiredKb", "Desired", typeof(long), s => s.MemoryGrant?.DesiredMemory),
            new StatementColumn("SerialRequiredKb", "Serial Required", typeof(long), s => s.MemoryGrant?.SerialRequiredMemory),
            new StatementColumn("SerialDesiredKb", "Serial Desired", typeof(long), s => s.MemoryGrant?.SerialDesiredMemory),
            new StatementColumn("LastRequestedKb", "Last Requested", typeof(long), s => s.MemoryGrant?.LastRequestedMemory),
            new StatementColumn("UdfCpuMs", "UDF CPU", typeof(long), s => s.UdfCpuTimeMs), // QueryTimeStats/@UdfCpuTime
            new StatementColumn("Operators", "Operators", typeof(int), s => s.Operators.Count),
        };

        // The position of the column with header; -1 when there is none
        public static int IndexOf(string header)
        {
            for (var i = 0; i < All.Count; i++) if (All[i].Header == header) return i;
            return -1;
        }
    }
}
