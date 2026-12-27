using System;

namespace ExecutionPlan.Core.Diagram
{
    // What the percentage above an operator is a share of: estimated cost (default) or, in an actual plan, duration,
    // CPU or I/O (logical reads incl. LOB). Own share, without the inputs, so a statement adds up to 100
    public static class DiagramCostMode
    {
        public const string Cost = "cost", Duration = "duration", Cpu = "cpu", Io = "io";
        public static readonly string[] All = { Cost, Duration, Cpu, Io };

        // The mode itself when it is one of All, else Cost
        public static string Normalize(string mode) => Array.IndexOf(All, mode) >= 0 ? mode : Cost;

        // Kind of a mode's colour: cost amber, duration red, CPU blue, I/O green
        public static ShareKind Kind(string mode) =>
            mode == Duration ? ShareKind.Duration : mode == Cpu ? ShareKind.Cpu : mode == Io ? ShareKind.Reads : ShareKind.Cost;

        // Menu text of a mode
        public static string Label(string mode)
        {
            switch (Normalize(mode))
            {
                case Duration: return "Duration";
                case Cpu: return "CPU";
                case Io: return "I/O (logical reads)";
                default: return "Estimated cost";
            }
        }
    }
}
