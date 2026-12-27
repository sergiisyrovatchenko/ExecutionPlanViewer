using System;
using System.Collections.Concurrent;
using ExecutionPlan.Core;

namespace ExecutionPlan.Render
{
    // A font for DirectWrite; size in pixels at 100 %
    public sealed class FontSpec
    {
        internal FontSpec(string face, float px, int weight = 400) { Face = face; Px = px; Weight = weight; }

        public string Face { get; }
        public float Px { get; }
        public int Weight { get; }

        // Measured widths, kept for the whole process: texts repeat from plan to plan
        internal readonly ConcurrentDictionary<string, double> Widths = new ConcurrentDictionary<string, double>(StringComparer.Ordinal);

        // Widths.Count takes every lock
        internal int WidthCount;
    }

    // The theme's fonts, sized in pixels as on the page
    public static class DiagramFonts
    {
        public static readonly FontSpec
            Node = new FontSpec(Theme.Font.Name, Theme.NodeSize.Px),
            NodeBold = new FontSpec(Theme.Font.Name, Theme.NodeSize.Px, (int)Theme.Semibold.Value), // Cost label
            Small = new FontSpec(Theme.Font.Name, Theme.SmallSize.Px),
            SmallBold = new FontSpec(Theme.Font.Name, Theme.SmallSize.Px, (int)Theme.Semibold.Value), // Skewed row count
            Header = new FontSpec(Theme.HeaderFont.Name, Theme.HeaderSize.Px),
            Ellipsis = new FontSpec(Theme.Font.Name, Theme.StubSize.Px); // "..." in a stub's box
    }
}
