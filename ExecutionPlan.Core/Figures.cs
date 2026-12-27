using System;
using System.Globalization;

namespace ExecutionPlan.Core
{
    // Null-aware arithmetic of the model's figures (a missing counter is null, not 0) and how every host writes them:
    // en-US whatever the culture; null when the plan has none, so the host leaves its place out
    public static class Figures
    {
        // A running sum: a value that is not there leaves the sum as it was (null stays null)
        internal static long? Add(long? sum, long? value) => value.HasValue ? (sum ?? 0) + value.Value : sum;
        internal static double? Add(double? sum, double? value) => value.HasValue ? (sum ?? 0) + value.Value : sum;

        // Time in ms as the grids, panels and status bar write it (the diagram's own form is DiagramText.Ms: "480 ms",
        // "2.4 s"): larger units only once reached ("12", "15.621", "05:17.630", "01:17:17.630", "1 01:00:00.000")
        public static string Duration(double? ms)
        {
            if (!ms.HasValue || double.IsNaN(ms.Value) || double.IsInfinity(ms.Value)) return null;
            var total = (long)Math.Round(Math.Abs(ms.Value), MidpointRounding.AwayFromZero);
            long milli = total % 1000, seconds = total / 1000 % 60, minutes = total / 60000 % 60, hours = total / 3600000 % 24, days = total / 86400000;
            var c = CultureInfo.InvariantCulture;
            var sign = ms.Value < 0 && total > 0 ? "-" : "";
            if (total < 1000) return sign + total.ToString(c);
            var text = days > 0 ? days.ToString(c) + " " + hours.ToString("00", c) + ":" + minutes.ToString("00", c) + ":" + seconds.ToString("00", c)
                : hours > 0 ? hours.ToString("00", c) + ":" + minutes.ToString("00", c) + ":" + seconds.ToString("00", c)
                : minutes > 0 ? minutes.ToString("00", c) + ":" + seconds.ToString("00", c)
                : seconds.ToString(c);
            return sign + text + "." + milli.ToString("000", c);
        }

        // Truth value of the plan and the panels ("true", "False"), a check box in the panel and the tooltips; null for
        // other text. Asked of every tooltip value: the length first turns most down without a comparison
        public static bool? Flag(string text) =>
            text == null || text.Length < 4 || text.Length > 5 ? (bool?)null
            : string.Equals(text, "true", StringComparison.OrdinalIgnoreCase) ? true
            : string.Equals(text, "false", StringComparison.OrdinalIgnoreCase) ? false : (bool?)null;

        // "378,065"
        public static string Count(long? n) => n.HasValue ? n.Value.ToString("#,0", CultureInfo.InvariantCulture) : null;

        // Size in KB in the largest unit it is at least one of, KB to PB, up to two decimals ("880 KB", "17.94 MB")
        public static string Size(long? kb) => kb.HasValue ? Scaled(kb.Value, 1) : null;

        // Size in bytes the same way, from B ("512 B", "19.85 KB"): a row, an arrow's data; "" when not a number
        public static string Bytes(double bytes) =>
            double.IsNaN(bytes) || double.IsInfinity(bytes) ? "" : Scaled(Math.Abs(bytes) < 1024 ? Math.Round(bytes) : bytes, 0);

        private static readonly string[] SizeUnits = { " B", " KB", " MB", " GB", " TB", " PB" };

        private static string Scaled(double value, int unit)
        {
            while (Math.Abs(value) >= 1024 && unit < SizeUnits.Length - 1) { value /= 1024; unit++; }
            return value.ToString("#,0.##", CultureInfo.InvariantCulture) + SizeUnits[unit];
        }

        // Optimizer's cost with thousands separators, four decimals when there is a fraction ("550,511", "4.6251", "0"): the same everywhere (grids: RowGridControl.ShowCosts)
        public static string Cost(double cost)
        {
            var rounded = Math.Round(cost, 4, MidpointRounding.AwayFromZero);
            return rounded.ToString(rounded == Math.Truncate(rounded) ? "N0" : "N4", CultureInfo.InvariantCulture);
        }

        // Share in percent, one decimal, halves up ("4.9%", "0.0%"): above an operator, in the tooltips and the Properties panel
        public static string Percent(double pct) => RoundPercent(pct).ToString("0.0", CultureInfo.InvariantCulture) + "%";

        // Rounded to Percent's one decimal, halves up (Math.Round takes 12.25 to 12.2): grids show the diagram's figure
        public static double RoundPercent(double pct) => Diagram.DiagramLayout.RoundHalfUp(pct * 10) / 10;

        // " (12.3%)": a share after a figure; "" without one
        public static string Share(double? pct) => pct.HasValue ? " (" + Percent(pct.Value) + ")" : "";

        // "#,0.#", "#,0.##", ... built once: Number runs about thirty times per operator in a tooltip. Index 0 is "N0":
        // same text as "#,0" for a whole value, by the standard formats' faster path
        private static readonly string[] NumFormats = { "N0", "#,0.#", "#,0.##", "#,0.###", "#,0.####", "#,0.#####", "#,0.######", "#,0.#######" };

        // Thousands separators and at most maxDecimals decimals, none for a whole value ("1,416.67", "18,707"): the tooltips' numbers; "" for none
        public static string Number(double? v, int maxDecimals)
        {
            if (!v.HasValue || double.IsNaN(v.Value) || double.IsInfinity(v.Value)) return "";
            var d = Math.Abs(v.Value - Math.Round(v.Value)) < 1e-9 ? 0 : Math.Min(maxDecimals, NumFormats.Length - 1);
            return v.Value.ToString(NumFormats[d], CultureInfo.InvariantCulture);
        }

        // As the plan writes it, up to seven decimals, no separators ("3.05619"): the Properties panel's, as in SSMS
        public static string Plain(double v) => v.ToString("0.#######", CultureInfo.InvariantCulture);

        // The same with thousands separators ("1,366.67"): counters and estimates in the Properties panel and the tooltip
        public static string Grouped(double v) => v.ToString("#,0.#######", CultureInfo.InvariantCulture);
    }
}

namespace ExecutionPlan.Core.Diagram
{
    // The texts of the diagram, in the en-US number format whatever the culture
    public static class DiagramText
    {
        // "480 ms", "14.2 s", "2 min 5 s"; empty for null
        public static string Ms(double? ms)
        {
            if (!ms.HasValue || double.IsNaN(ms.Value)) return "";
            var v = ms.Value;
            if (v < 1000) return DiagramLayout.RoundHalfUp(v).ToString("0", CultureInfo.InvariantCulture) + " ms";
            if (v < 60000) return (DiagramLayout.RoundHalfUp(v / 100) / 10).ToString("#,0.###", CultureInfo.InvariantCulture) + " s";
            var totalSeconds = DiagramLayout.RoundHalfUp(v / 1000); // Round first: 119.6 s is "2 min 0 s", not "1 min 60 s"
            var minutes = Math.Floor(totalSeconds / 60);
            var seconds = totalSeconds - minutes * 60;
            return minutes.ToString("0", CultureInfo.InvariantCulture) + " min " + seconds.ToString("0", CultureInfo.InvariantCulture) + " s";
        }

        // "+4 ms = 14 ms" when the stage added something on top of its inputs, else the total alone
        public static string Cumulative(long total, long? step, bool hasInputs) =>
            hasInputs && step.HasValue && step.Value > 0 ? "+" + Ms(step.Value) + " = " + Ms(total) : Ms(total);

        // Logical reads in full up to 9,999, then "12.3K reads", "345K reads", "1.2M reads", so a line stays short
        public static string Reads(double reads)
        {
            var v = DiagramLayout.RoundHalfUp(reads);
            if (v < 10000) return v.ToString("#,0", CultureInfo.InvariantCulture) + (v == 1 ? " read" : " reads");
            var (unit, suffix) = v < 1e6 ? (1e3, "K") : v < 1e9 ? (1e6, "M") : (1e9, "B");
            var x = v / unit;
            return x.ToString(x < 100 ? "0.#" : "#,0", CultureInfo.InvariantCulture) + suffix + " reads";
        }

        // Operator's own figure of a kind (DiagramLayout.Own) for the heaviest buttons and the Heavy Operators panel
        // ("480 ms", "1,234 reads", "0.0123 cost"); null without one
        public static string Own(PlanOperator op, ShareKind kind)
        {
            var v = DiagramLayout.Own(op, kind);
            if (!v.HasValue) return null;
            switch (kind)
            {
                case ShareKind.Duration:
                case ShareKind.Cpu: return Ms(v);
                case ShareKind.Reads: return Figures.Count((long)v.Value) + " reads";
                default: return Figures.Cost(v.Value) + " cost";
            }
        }

        // A row count as a whole number with thousands separators; empty when unknown
        public static string Rows(double rows) =>
            double.IsNaN(rows) || double.IsInfinity(rows) ? "" : DiagramLayout.RoundHalfUp(rows).ToString("#,0", CultureInfo.InvariantCulture);
    }
}
