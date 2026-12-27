using ExecutionPlan.Core;
using System.Collections.Generic;
using System.Linq;

namespace ExecutionPlan.Render
{
    // The statements grid of the SSMS extension and the web page: the columns, their widths and the figure of their bars
    public static class StatementGridColumns
    {
        public static readonly IReadOnlyList<(StatementColumn Column, int Width, ShareKind? Bar)> All = new (string Name, int Width, ShareKind? Bar)[]
        {
            ("Batch", 50, null), ("Stmt", 50, null), ("SubtreeCost", 100, ShareKind.Cost), ("Type", 100, null), ("Statement", 400, null),
            ("CompileMs", 80, ShareKind.Compile), ("DurationMs", 90, ShareKind.Duration), ("CpuMs", 90, ShareKind.Cpu),
            ("WaitMs", 80, ShareKind.Wait), ("TopWait", 180, null), ("LogicalReads", 90, ShareKind.Reads), ("UdfMs", 70, null),
            ("Dop", 50, null), ("FromCache", 60, null),
        }.Select(c => (StatementColumns.All.First(s => s.Name == c.Name), c.Width, c.Bar)).ToArray();
    }
}
