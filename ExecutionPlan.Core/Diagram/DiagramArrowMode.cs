using System;

namespace ExecutionPlan.Core.Diagram
{
    // What the arrows of an actual plan carry (thickness, labels): rows returned and their size (default), or the
    // estimated ones. An estimated plan has only the estimate
    public static class DiagramArrowMode
    {
        public const string ActualRows = "actualRows", EstimatedRows = "estimatedRows";
        public static readonly string[] All = { ActualRows, EstimatedRows };

        // The mode itself when it is one of All, else ActualRows
        public static string Normalize(string mode) => Array.IndexOf(All, mode) >= 0 ? mode : ActualRows;
    }
}
