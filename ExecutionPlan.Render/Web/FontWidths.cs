using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace ExecutionPlan.Render
{
    // The page's fonts for a system without DirectWrite (Linux): its figures of them, kept in FontWidths.txt
    // A text is the sum of its characters: without kerning a node comes out up to 3 px wider
    internal sealed class FontWidths
    {
        private const double UnitsPerEm = 2048;

        // Size of 1 px
        public double Ascent { get; private set; }
        public double Descent { get; private set; }
        public double LineGap { get; private set; }
        public double CapHeight { get; private set; }

        private readonly Dictionary<char, int> _widths = new Dictionary<char, int>();

        private static readonly Lazy<Dictionary<(string, int), FontWidths>> Fonts = new Lazy<Dictionary<(string, int), FontWidths>>(Read);

        public static FontWidths Of(string face, int weight) => Fonts.Value[(face, weight)];

        // Not in the table: half an em, a whole one for the East Asian scripts
        public double Width(string text) => text.Sum(c => _widths.TryGetValue(c, out var w) ? w / UnitsPerEm : c < 0x1100 ? 0.5 : 1);

        private static Dictionary<(string, int), FontWidths> Read()
        {
            var fonts = new Dictionary<(string, int), FontWidths>();
            FontWidths font = null;
            foreach (var line in WebDiagram.Resource("FontWidths.txt").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (line[0] == '#') continue;
                var cells = line.Split('\t');
                if (cells.Length == 2)
                {
                    var c = (char)Number(cells[0]);
                    foreach (var width in cells[1].Split(' ')) font._widths[c++] = Number(width);
                }
                else fonts[(cells[0], Number(cells[1]))] = font = new FontWidths
                {
                    Ascent = Number(cells[2]) / UnitsPerEm,
                    Descent = Number(cells[3]) / UnitsPerEm,
                    LineGap = Number(cells[4]) / UnitsPerEm,
                    CapHeight = Number(cells[5]) / UnitsPerEm
                };
            }
            return fonts;
        }

        private static int Number(string s) => int.Parse(s, CultureInfo.InvariantCulture);
    }
}
