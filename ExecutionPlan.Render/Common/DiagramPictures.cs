using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using ExecutionPlan.Core;
using ExecutionPlan.Core.Diagram;

namespace ExecutionPlan.Render
{
    // Operator icons and badges for the whole process, decoded once and resampled to the size needed
    public static class DiagramPictures
    {
        private static readonly Dictionary<string, Image> Icons = new Dictionary<string, Image>(StringComparer.Ordinal);
        private static readonly Dictionary<DiagramIcons.Overlay, Image> Overlays = new Dictionary<DiagramIcons.Overlay, Image>();

        // By the node's IconKey
        internal static Image IconOf(string key)
        {
            key = key ?? "";
            lock (Icons)
            {
                if (!Icons.TryGetValue(key, out var img)) Icons[key] = img = Load(DiagramIcons.IconImage(key));
                return img;
            }
        }

        // For a host to keep: made once per size, never disposed
        public static Image IconOf(PlanOperator op, int px) => KeptAt(IconOf(OperatorCatalog.IconKey(op)), px);

        private static readonly Dictionary<(Image, int), Image> Kept = new Dictionary<(Image, int), Image>();

        private static Image KeptAt(Image img, int px)
        {
            if (px <= 0 || img.Width == px && img.Height == px) return img;
            lock (Kept)
            {
                if (!Kept.TryGetValue((img, px), out var kept)) Kept[(img, px)] = kept = Resample(img, new Size(px, px), false);
                return kept;
            }
        }

        internal static Image OverlayOf(DiagramIcons.Overlay overlay)
        {
            lock (Overlays)
            {
                if (!Overlays.TryGetValue(overlay, out var img)) Overlays[overlay] = img = Load(DiagramIcons.OverlayImage(overlay));
                return img;
            }
        }

        // For a host to keep, as IconOf
        public static Image OverlayOf(DiagramIcons.Overlay overlay, int px) => KeptAt(OverlayOf(overlay), px);

        // Copied to a Bitmap: an Image from a stream needs the stream kept open
        private static Image Load(byte[] png)
        {
            using (var ms = new MemoryStream(png)) using (var img = Image.FromStream(ms)) return new Bitmap(img);
        }

        // Not for keeping: past the limit they are disposed by hand, as the GC does not see GDI+ memory
        // One round later: another thread may still be drawing one
        internal static Image ScaledIcon(Image img, Size size, bool faded = false)
        {
            if (size.Width <= 0 || size.Height <= 0 || (!faded && img.Width == size.Width && img.Height == size.Height)) return img;
            var key = (img, size, faded);
            lock (Scaled)
            {
                if (Scaled.TryGetValue(key, out var done)) return done;
                var bytes = 4L * size.Width * size.Height;
                if (_scaledBytes + bytes > ScaledLimitBytes)
                {
                    foreach (var old in Retired) old.Dispose();
                    Retired.Clear();
                    Retired.AddRange(Scaled.Values);
                    Scaled.Clear();
                    _scaledBytes = 0;
                }
                _scaledBytes += bytes;
                return Scaled[key] = Resample(img, size, faded);
            }
        }

        // Fading is baked in, so drawing needs no ImageAttributes
        private static Image Resample(Image img, Size size, bool faded)
        {
            var bmp = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(bmp))
            using (var attrs = new ImageAttributes())
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.CompositingQuality = CompositingQuality.HighQuality;
                attrs.SetWrapMode(WrapMode.TileFlipXY); // No grey seam at the edges
                if (faded) attrs.SetColorMatrix(new ColorMatrix { Matrix33 = DiagramColors.NotRunOpacity });
                g.DrawImage(img, new Rectangle(0, 0, size.Width, size.Height), 0, 0, img.Width, img.Height, GraphicsUnit.Pixel, attrs);
            }
            return bmp;
        }

        private static readonly Dictionary<(Image, Size, bool), Image> Scaled = new Dictionary<(Image, Size, bool), Image>();
        private static readonly List<Image> Retired = new List<Image>(); // Disposed at the next overflow
        private const long ScaledLimitBytes = 16L * 1024 * 1024; // ~1800 icons at 100 % zoom, ~70 at 500 %, on a 150 % screen
        private static long _scaledBytes;
    }
}
