using ExecutionPlan.Core;
using ExecutionPlan.Render;
using System;
using System.Drawing;

namespace ExecutionPlan.Viewer
{
    // Bar under a value as long as its share, in the colour of what it is a share of (Properties panel, RowGridEngine.ShowBars): the heavy ones stand out at a glance
    internal static class ShareBar
    {
        // Whether a share of this kind has a bar
        public static bool Has(ShareKind kind) => DiagramColors.ShareBars.ContainsKey(kind);

        // Cell's background, then the bar (1 px from every edge at 100%, an outline a fifth darker); the caller draws the value over it. lighter: halfway to white
        public static void Draw(Graphics g, Rectangle cell, Color back, double percent, ShareKind kind, bool lighter = false)
        {
            using (var brush = new SolidBrush(back.IsEmpty ? SystemColors.Window : back)) g.FillRectangle(brush, cell);
            if (!DiagramColors.ShareBars.TryGetValue(kind, out var colour)) return;
            if (lighter) colour = Color.FromArgb((colour.R + 255) / 2, (colour.G + 255) / 2, (colour.B + 255) / 2);
            var width = (int)Math.Round((cell.Width - 3) * Math.Max(0, Math.Min(100, percent)) / 100);
            if (width <= 0) return;
            var bar = new Rectangle(cell.X + 1, cell.Y + 1, width, cell.Height - 3); // The outline adds a pixel right and below
            using (var fill = new SolidBrush(colour)) g.FillRectangle(fill, bar);
            using (var pen = new Pen(DiagramColors.ShareBarOutline(colour))) g.DrawRectangle(pen, bar);
        }
    }
}
