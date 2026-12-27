using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;

namespace ExecutionPlan.Render
{
    #region Fonts and text

    // A DirectWrite font: the browser's engine, so the text looks as on the page
    public sealed class DWriteFont : IDisposable
    {
        internal IntPtr Format; // IDWriteTextFormat

        // Instead of Format where there is no DirectWrite: such a font measures, it does not draw
        private readonly FontWidths _widths;
        private readonly float _px;

        public DWriteFont(string face, float px, int weight)
        {
            if (!DWrite.Installed)
            {
                _widths = FontWidths.Of(face, weight);
                _px = px;
                Ascent = (float)(_widths.Ascent * px);
                Descent = (float)(_widths.Descent * px);
                LineGap = (float)(_widths.LineGap * px);
                CapHeight = (float)(_widths.CapHeight * px);
                return;
            }
            Format = DWrite.CreateTextFormat(face, weight, px);
            DWrite.SetWordWrapping(Format, DWrite.NoWrap);

            // Line box as in CSS line-height: normal, from the font itself
            if (DWrite.FontMetrics(face, weight, out var metrics) && metrics.DesignUnitsPerEm > 0)
            {
                float em = metrics.DesignUnitsPerEm;
                Ascent = metrics.Ascent * px / em;
                Descent = metrics.Descent * px / em;
                LineGap = metrics.LineGap * px / em;
                CapHeight = metrics.CapHeight * px / em;
            }
            else { Ascent = px * 0.9f; Descent = px * 0.25f; LineGap = 0; CapHeight = px * 0.7f; }
        }

        // Pixels above the baseline, below it and between lines
        public float Ascent { get; }
        public float Descent { get; }
        public float LineGap { get; }

        // The height of capitals and digits
        public float CapHeight { get; }

        // The width of one line in pixels, fractional
        internal float Width(string text)
        {
            if (_widths != null) return (float)(_widths.Width(text) * _px);
            var layout = DWrite.CreateTextLayout(text, Format, float.MaxValue, float.MaxValue);
            try { return DWrite.Metrics(layout).WidthIncludingTrailingWhitespace; }
            finally { Com.Release(ref layout); }
        }

        public void Dispose()
        {
            Com.Release(ref Format);
            GC.SuppressFinalize(this);
        }

        ~DWriteFont() { Com.Release(ref Format); }
    }

    // DirectWrite text: measured on any thread, drawn into a Graphics through Direct2D
    public static class DWriteText
    {
        // The width of one line in pixels, fractional
        public static float Width(string text, DWriteFont font) => string.IsNullOrEmpty(text) ? 0 : font.Width(text);

        // How many lines the text wraps into
        public static int WrappedLines(string text, DWriteFont font, float width)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            var layout = DWrite.CreateTextLayout(text, font.Format, Math.Max(1, width), float.MaxValue);
            try
            {
                DWrite.SetWordWrapping(layout, DWrite.EmergencyBreak);
                return (int)DWrite.Metrics(layout).LineCount;
            }
            finally { Com.Release(ref layout); }
        }

        // The texts of one pass, drawn in one Direct2D session; positions in device pixels
        public sealed class Batch : IDisposable
        {
            // Binary fraction -> exact positions
            private const float HaloOffset = 1.25f;

            private static float Grid(float v) => (float)(Math.Round(v * 64.0) / 64);

            private struct Item
            {
                public string Text;
                public DWriteFont Font;
                public Color Colour;
                public float X, Baseline, Wrap, LineHeight;
                public bool Halo;
                public IReadOnlyList<ColourRun> Runs;
            }

            // A part of a text in its own colour -> code token
            public struct ColourRun
            {
                public int Start, Length;
                public Color Colour;
            }

            private readonly List<Item> _items = new List<Item>();

            // Kept between frames: the target, its brushes and the one-line layouts (shaping is the costly part)
            private IntPtr _rt;
            private readonly Dictionary<int, IntPtr> _brushes = new Dictionary<int, IntPtr>();
            // A kept layout and its width, to skip a text left of the area
            private struct Kept
            {
                public IntPtr Layout;
                public float Width;
            }

            private readonly Dictionary<(string, DWriteFont), Kept> _layouts = new Dictionary<(string, DWriteFont), Kept>();
            private const int LayoutLimit = 4096;

            // Called when there are too many layouts or before their fonts are disposed
            public void ForgetLayouts()
            {
                foreach (var l in _layouts.Values) { var x = l.Layout; Com.Release(ref x); }
                _layouts.Clear();
            }

            private void ForgetTarget()
            {
                foreach (var b in _brushes.Values) { var x = b; Com.Release(ref x); }
                _brushes.Clear();
                Com.Release(ref _rt);
            }

            public void Dispose()
            {
                ForgetLayouts();
                ForgetTarget();
            }

            private Kept LayoutOf(string text, DWriteFont font)
            {
                if (_layouts.TryGetValue((text, font), out var kept)) return kept;
                if (_layouts.Count >= LayoutLimit) ForgetLayouts();
                kept.Layout = DWrite.CreateTextLayout(text, font.Format, float.MaxValue, float.MaxValue);
                kept.Width = DWrite.Metrics(kept.Layout).WidthIncludingTrailingWhitespace;
                _layouts[(text, font)] = kept;
                return kept;
            }

            // The width of one line, from the layout kept for drawing
            public float Width(string text, DWriteFont font) => string.IsNullOrEmpty(text) ? 0 : LayoutOf(text, font).Width;

            // One line by its left edge and baseline
            public void Add(string text, DWriteFont font, Color colour, float x, float baseline, bool halo = false)
            {
                if (!string.IsNullOrEmpty(text)) _items.Add(new Item { Text = text, Font = font, Colour = colour, X = x, Baseline = baseline, Halo = halo });
            }

            // A wrapped text by its first baseline; the runs, if any, in their own colours
            public void AddWrapped(string text, DWriteFont font, Color colour, float x, float baseline, float width, float lineHeight, IReadOnlyList<ColourRun> runs)
            {
                if (!string.IsNullOrEmpty(text))
                    _items.Add(new Item { Text = text, Font = font, Colour = colour, X = x, Baseline = baseline, Wrap = Math.Max(1, width), LineHeight = lineHeight, Runs = runs });
            }

            // Draws the queued texts into the area and empties the queue
            // The target is a line larger than the area: a glyph cut by its edge would look different
            public void Flush(Graphics g, Rectangle area, Rectangle bounds)
            {
                if (_items.Count == 0 || area.Width <= 0 || area.Height <= 0) { _items.Clear(); return; }
                var margin = 0;
                foreach (var it in _items) margin = Math.Max(margin, (int)Math.Ceiling(it.Font.Ascent + it.Font.Descent + it.Font.LineGap + HaloOffset) + 2);
                var bound = Rectangle.Intersect(Rectangle.Inflate(area, margin, margin), bounds);
                if (bound.Width <= 0 || bound.Height <= 0) bound = area;
                var hdc = g.GetHdc();
                try
                {
                    // Windows may ask for a new target (a remote desktop session connected, a display driver restarted): the
                    // texts are drawn once more, on that one. Left to OnPaint, the error put WinForms' red cross in place of
                    // the diagram until it was closed
                    try { Draw(hdc, area, bound); }
                    catch (COMException ex) when (ex.HResult == D2D.RecreateTarget) { Draw(hdc, area, bound); }
                }
                finally
                {
                    g.ReleaseHdc(hdc);
                    _items.Clear();
                }
            }

            private void Draw(IntPtr hdc, Rectangle area, Rectangle bound)
            {
                var drawn = false;
                try
                {
                    if (_rt == IntPtr.Zero)
                    {
                        _rt = D2D.CreateDCRenderTarget();
                        D2D.SetTextAntialiasMode(_rt, D2D.ClearType);
                    }
                    var rt = _rt;
                    D2D.BindDC(rt, hdc, bound);
                    D2D.BeginDraw(rt);
                    D2D.SetTransform(rt, -bound.Left, -bound.Top);
                    D2D.PushClip(rt, area);
                    IntPtr BrushOf(Color c)
                    {
                        var key = c.ToArgb();
                        if (!_brushes.TryGetValue(key, out var b)) _brushes[key] = b = D2D.CreateSolidColorBrush(rt, c);
                        return b;
                    }
                    try
                    {
                        foreach (var it in _items)
                        {
                            // Only one-line texts in one colour are kept
                            var kept = it.Wrap <= 0 && it.Runs == null;
                            IntPtr layout;
                            if (kept)
                            {
                                // Skip a line outside the area, halo and ClearType included
                                var reach = (it.Halo ? HaloOffset : 0) + 2;
                                if (it.Baseline - it.Font.Ascent - reach > area.Bottom || it.Baseline + it.Font.Descent + reach < area.Top || it.X - reach > area.Right) continue;
                                var k = LayoutOf(it.Text, it.Font);
                                if (it.X + k.Width + reach < area.Left) continue;
                                layout = k.Layout;
                            }
                            else layout = DWrite.CreateTextLayout(it.Text, it.Font.Format, it.Wrap > 0 ? it.Wrap : float.MaxValue, float.MaxValue);
                            try
                            {
                                // 1/64 px steps are exact in float: the same subpixel position anywhere on screen
                                var lineBaseline = Grid(it.Font.Ascent + (it.LineHeight - it.Font.Ascent - it.Font.Descent) / 2);
                                if (it.Wrap > 0)
                                {
                                    DWrite.SetWordWrapping(layout, DWrite.EmergencyBreak);
                                    DWrite.SetLineSpacing(layout, it.LineHeight, lineBaseline);
                                }
                                // Layout is placed by its top, not by the baseline
                                var top = it.Wrap > 0 ? it.Baseline - lineBaseline : it.Baseline - Grid(it.Font.Ascent + it.Font.LineGap / 2);
                                if (it.Halo)
                                {
                                    // Halo: copies of the text around it
                                    var white = BrushOf(DiagramColors.RowLabelHalo);
                                    for (var dx = -1; dx <= 1; dx++)
                                        for (var dy = -1; dy <= 1; dy++)
                                            if (dx != 0 || dy != 0)
                                                D2D.DrawTextLayout(rt, it.X + dx * HaloOffset, top + dy * HaloOffset, layout, white);
                                }
                                if (it.Runs != null)
                                    foreach (var r in it.Runs) DWrite.SetDrawingEffect(layout, BrushOf(r.Colour), r.Start, r.Length);
                                D2D.DrawTextLayout(rt, it.X, top, layout, BrushOf(it.Colour));
                            }
                            finally { if (!kept) Com.Release(ref layout); }
                        }
                    }
                    finally
                    {
                        D2D.PopClip(rt);
                        D2D.EndDraw(rt);
                    }
                    drawn = true;
                }
                finally
                {
                    if (!drawn) ForgetTarget(); // Failed target is made anew next time
                }
            }
        }
    }

    #endregion

    #region DirectWrite and Direct2D through COM

    // Plain pointers have no apartment, so all threads share one factory
    internal static class Com
    {
        // Cache per delegate type: two methods may share one address but not the signature
        private static class Delegates<T> where T : class
        {
            public static readonly ConcurrentDictionary<IntPtr, T> ByAddress = new ConcurrentDictionary<IntPtr, T>();
        }

        // Slot: the method's index in the COM vtable, IUnknown takes 0..2
        public static T Method<T>(IntPtr obj, int slot) where T : class
        {
            var fn = Marshal.ReadIntPtr(Marshal.ReadIntPtr(obj), slot * IntPtr.Size);
            return Delegates<T>.ByAddress.GetOrAdd(fn, p => (T)(object)Marshal.GetDelegateForFunctionPointer(p, typeof(T)));
        }

        public static void Check(int hr)
        {
            if (hr < 0) Marshal.ThrowExceptionForHR(hr);
        }

        public static void Release(ref IntPtr obj)
        {
            if (obj == IntPtr.Zero) return;
            Marshal.Release(obj);
            obj = IntPtr.Zero;
        }
    }

    // The DirectWrite calls of the diagram (dwrite.h)
    internal static class DWrite
    {
        public const int NoWrap = 1, EmergencyBreak = 2; // DWRITE_WORD_WRAPPING
        private const int Normal = 5, Upright = 0; // DWRITE_FONT_STRETCH_NORMAL, DWRITE_FONT_STYLE_NORMAL

        [StructLayout(LayoutKind.Sequential)]
        public struct FontMetricsData // DWRITE_FONT_METRICS
        {
            public ushort DesignUnitsPerEm, Ascent, Descent;
            public short LineGap;
            public ushort CapHeight, XHeight;
            public short UnderlinePosition;
            public ushort UnderlineThickness;
            public short StrikethroughPosition;
            public ushort StrikethroughThickness;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct TextRange { public uint Start, Length; } // DWRITE_TEXT_RANGE

        [StructLayout(LayoutKind.Sequential)]
        public struct TextMetrics // DWRITE_TEXT_METRICS
        {
            public float Left, Top, Width, WidthIncludingTrailingWhitespace, Height, LayoutWidth, LayoutHeight;
            public uint MaxBidiReorderingDepth, LineCount;
        }

        [DllImport("dwrite.dll")]
        private static extern int DWriteCreateFactory(int factoryType, ref Guid iid, out IntPtr factory);

        private static readonly Lazy<IntPtr> FactoryLazy = new Lazy<IntPtr>(() =>
        {
            var iid = new Guid("b859ee5a-d838-4b5b-a2e8-1adc7d93db48"); // IDWriteFactory
            Com.Check(DWriteCreateFactory(0 /* shared */, ref iid, out var f));
            return f; // Lives as long as the process
        });

        private static IntPtr Factory => FactoryLazy.Value;

        // False on Linux
        public static bool Installed => InstalledLazy.Value;

        private static readonly Lazy<bool> InstalledLazy = new Lazy<bool>(() =>
        {
            try { return Factory != IntPtr.Zero; }
            catch (DllNotFoundException) { return false; }
        });

        // IDWriteFactory
        private delegate int GetSystemFontCollectionFn(IntPtr self, out IntPtr collection, int checkForUpdates);
        private delegate int CreateTextFormatFn(IntPtr self, [MarshalAs(UnmanagedType.LPWStr)] string family, IntPtr collection, int weight, int style, int stretch, float size, [MarshalAs(UnmanagedType.LPWStr)] string locale, out IntPtr format);
        private delegate int CreateTextLayoutFn(IntPtr self, [MarshalAs(UnmanagedType.LPWStr)] string text, int length, IntPtr format, float maxWidth, float maxHeight, out IntPtr layout);
        // IDWriteFontCollection, IDWriteFontFamily, IDWriteFont
        private delegate int FindFamilyNameFn(IntPtr self, [MarshalAs(UnmanagedType.LPWStr)] string name, out int index, out int exists);
        private delegate int GetFontFamilyFn(IntPtr self, int index, out IntPtr family);
        private delegate int GetFirstMatchingFontFn(IntPtr self, int weight, int stretch, int style, out IntPtr font);
        private delegate void GetMetricsFn(IntPtr self, out FontMetricsData metrics);
        // IDWriteTextFormat (inherited by IDWriteTextLayout), IDWriteTextLayout
        private delegate int SetWordWrappingFn(IntPtr self, int wrapping);
        private delegate int SetLineSpacingFn(IntPtr self, int method, float lineSpacing, float baseline);
        private delegate int GetTextMetricsFn(IntPtr self, out TextMetrics metrics);
        private delegate int SetDrawingEffectFn(IntPtr self, IntPtr effect, TextRange range);

        // Direct2D takes the drawing effect as the range's brush
        public static void SetDrawingEffect(IntPtr layout, IntPtr brush, int start, int length) =>
            Com.Check(Com.Method<SetDrawingEffectFn>(layout, 38)(layout, brush, new TextRange { Start = (uint)start, Length = (uint)length }));

        public static IntPtr CreateTextFormat(string face, int weight, float px)
        {
            Com.Check(Com.Method<CreateTextFormatFn>(Factory, 15)(Factory, face, IntPtr.Zero, weight, Upright, Normal, px, "", out var format));
            return format;
        }

        public static IntPtr CreateTextLayout(string text, IntPtr format, float maxWidth, float maxHeight)
        {
            Com.Check(Com.Method<CreateTextLayoutFn>(Factory, 18)(Factory, text, text.Length, format, maxWidth, maxHeight, out var layout));
            return layout;
        }

        public static void SetWordWrapping(IntPtr formatOrLayout, int wrapping) => Com.Check(Com.Method<SetWordWrappingFn>(formatOrLayout, 5)(formatOrLayout, wrapping));

        // DWRITE_LINE_SPACING_METHOD_UNIFORM: the line height and the baseline in it
        public static void SetLineSpacing(IntPtr layout, float lineSpacing, float baseline) => Com.Check(Com.Method<SetLineSpacingFn>(layout, 10)(layout, 1, lineSpacing, baseline));

        public static TextMetrics Metrics(IntPtr layout)
        {
            Com.Check(Com.Method<GetTextMetricsFn>(layout, 60)(layout, out var metrics));
            return metrics;
        }

        // False when the face is not installed
        public static bool FontMetrics(string face, int weight, out FontMetricsData metrics)
        {
            metrics = default(FontMetricsData);
            IntPtr collection = IntPtr.Zero, family = IntPtr.Zero, font = IntPtr.Zero;
            try
            {
                Com.Check(Com.Method<GetSystemFontCollectionFn>(Factory, 3)(Factory, out collection, 0));
                Com.Check(Com.Method<FindFamilyNameFn>(collection, 5)(collection, face, out var index, out var exists));
                if (exists == 0) return false;
                Com.Check(Com.Method<GetFontFamilyFn>(collection, 4)(collection, index, out family));
                Com.Check(Com.Method<GetFirstMatchingFontFn>(family, 7)(family, weight, Normal, Upright, out font));
                Com.Method<GetMetricsFn>(font, 11)(font, out metrics);
                return true;
            }
            finally
            {
                Com.Release(ref font);
                Com.Release(ref family);
                Com.Release(ref collection);
            }
        }
    }

    // The Direct2D calls of the diagram (d2d1.h)
    internal static class D2D
    {
        public const int ClearType = 1; // D2D1_TEXT_ANTIALIAS_MODE_CLEARTYPE
        public const int RecreateTarget = unchecked((int)0x8899000C); // D2DERR_RECREATE_TARGET

        [StructLayout(LayoutKind.Sequential)]
        private struct RenderTargetProperties // D2D1_RENDER_TARGET_PROPERTIES
        {
            public int Type, Format, AlphaMode;
            public float DpiX, DpiY;
            public int Usage, MinLevel;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Rect { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        private struct RectF { public float Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        private struct ColorF { public float R, G, B, A; }

        [StructLayout(LayoutKind.Sequential)]
        private struct Point2F { public float X, Y; }

        [StructLayout(LayoutKind.Sequential)]
        private struct Matrix3x2F { public float M11, M12, M21, M22, Dx, Dy; }

        [DllImport("d2d1.dll")]
        private static extern int D2D1CreateFactory(int factoryType, ref Guid iid, IntPtr options, out IntPtr factory);

        private static readonly Lazy<IntPtr> FactoryLazy = new Lazy<IntPtr>(() =>
        {
            var iid = new Guid("06152247-6f50-465a-9245-118bfd3b6007"); // ID2D1Factory
            Com.Check(D2D1CreateFactory(1 /* multi-threaded */, ref iid, IntPtr.Zero, out var f));
            return f; // Lives as long as the process
        });

        // ID2D1Factory
        private delegate int CreateDCRenderTargetFn(IntPtr self, ref RenderTargetProperties props, out IntPtr target);
        // ID2D1RenderTarget, ID2D1DCRenderTarget
        private delegate int CreateSolidColorBrushFn(IntPtr self, ref ColorF colour, IntPtr brushProperties, out IntPtr brush);
        private delegate void DrawTextLayoutFn(IntPtr self, Point2F origin, IntPtr layout, IntPtr brush, int options);
        private delegate void SetTransformFn(IntPtr self, ref Matrix3x2F transform);
        private delegate void PushAxisAlignedClipFn(IntPtr self, ref RectF clip, int antialiasMode);
        private delegate void PopAxisAlignedClipFn(IntPtr self);
        private delegate void SetTextAntialiasModeFn(IntPtr self, int mode);
        private delegate void BeginDrawFn(IntPtr self);
        private delegate int EndDrawFn(IntPtr self, IntPtr tag1, IntPtr tag2);
        private delegate int BindDCFn(IntPtr self, IntPtr hdc, ref Rect rect);
        // Software: no GPU driver, less memory; 96 dpi: the caller works in device pixels
        public static IntPtr CreateDCRenderTarget()
        {
            var factory = FactoryLazy.Value;
            var props = new RenderTargetProperties { Type = 1 /* software */, Format = 87 /* DXGI_FORMAT_B8G8R8A8_UNORM */, AlphaMode = 3 /* ignore */, DpiX = 96, DpiY = 96, Usage = 2 /* GDI compatible */, MinLevel = 0 };
            Com.Check(Com.Method<CreateDCRenderTargetFn>(factory, 16)(factory, ref props, out var target));
            return target;
        }

        public static void BindDC(IntPtr rt, IntPtr hdc, Rectangle area)
        {
            var rect = new Rect { Left = area.Left, Top = area.Top, Right = area.Right, Bottom = area.Bottom };
            Com.Check(Com.Method<BindDCFn>(rt, 57)(rt, hdc, ref rect));
        }

        public static IntPtr CreateSolidColorBrush(IntPtr rt, Color c)
        {
            var colour = new ColorF { R = c.R / 255f, G = c.G / 255f, B = c.B / 255f, A = c.A / 255f };
            Com.Check(Com.Method<CreateSolidColorBrushFn>(rt, 8)(rt, ref colour, IntPtr.Zero, out var brush));
            return brush;
        }

        public static void SetTextAntialiasMode(IntPtr rt, int mode) => Com.Method<SetTextAntialiasModeFn>(rt, 34)(rt, mode);

        public static void SetTransform(IntPtr rt, float dx, float dy)
        {
            var m = new Matrix3x2F { M11 = 1, M22 = 1, Dx = dx, Dy = dy };
            Com.Method<SetTransformFn>(rt, 30)(rt, ref m);
        }

        // Clips to whole pixels until PopClip
        public static void PushClip(IntPtr rt, Rectangle r)
        {
            var clip = new RectF { Left = r.Left, Top = r.Top, Right = r.Right, Bottom = r.Bottom };
            Com.Method<PushAxisAlignedClipFn>(rt, 45)(rt, ref clip, 1 /* D2D1_ANTIALIAS_MODE_ALIASED */);
        }

        public static void PopClip(IntPtr rt) => Com.Method<PopAxisAlignedClipFn>(rt, 46)(rt);

        public static void BeginDraw(IntPtr rt) => Com.Method<BeginDrawFn>(rt, 48)(rt);

        public static void EndDraw(IntPtr rt) => Com.Check(Com.Method<EndDrawFn>(rt, 49)(rt, IntPtr.Zero, IntPtr.Zero));

        public static void DrawTextLayout(IntPtr rt, float x, float y, IntPtr layout, IntPtr brush) =>
            Com.Method<DrawTextLayoutFn>(rt, 28)(rt, new Point2F { X = x, Y = y }, layout, brush, 0 /* D2D1_DRAW_TEXT_OPTIONS_NONE */);
    }

    #endregion
}
