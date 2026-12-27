using System;
using System.Collections.Generic;
using System.Threading;
using ExecutionPlan.Core.Diagram;

namespace ExecutionPlan.Render
{
    // Text widths by DirectWrite, the same as on the page; one measurer per thread
    public sealed class DiagramTextMeasurer : ITextMeasurer, IDisposable
    {
        // Texts per font; past it the table starts over, or it would grow without end
        private const int MaxShared = 200000;

        public double Width(string text, DiagramFont font) => Width(text, font == DiagramFont.Node ? DiagramFonts.Node : DiagramFonts.Small);

        public double Width(string text, FontSpec font)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            if (font.Widths.TryGetValue(text, out var w)) return w;
            w = DWriteText.Width(text, FontOf(font));
            if (font.Widths.TryAdd(text, w) && Interlocked.Increment(ref font.WidthCount) > MaxShared) { font.Widths.Clear(); font.WidthCount = 0; }
            return w;
        }

        private readonly Dictionary<FontSpec, DWriteFont> _dw = new Dictionary<FontSpec, DWriteFont>();

        // The DirectWrite font at 100 %
        private DWriteFont FontOf(FontSpec font)
        {
            if (!_dw.TryGetValue(font, out var f)) _dw[font] = f = new DWriteFont(font.Face, font.Px, font.Weight);
            return f;
        }

        public void Dispose()
        {
            foreach (var f in _dw.Values) f.Dispose();
        }
    }
}
