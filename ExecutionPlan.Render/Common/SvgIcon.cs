using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace ExecutionPlan.Render
{
    // The common icons, embedded SVGs: the page takes them as they are, the native diagram and the SSMS extension draw them with GDI+
    // Only filled paths of absolute M, L, H, V, C, Z; another path command throws
    public static class SvgIcon
    {
        private static readonly Dictionary<KeyValuePair<string, int>, Image> Pictures = new Dictionary<KeyValuePair<string, int>, Image>();

        // The icon's SVG text
        internal static string Source(string name)
        {
            var resource = "ExecutionPlan.Render.Icons." + name + ".svg";
            using (var stream = typeof(SvgIcon).Assembly.GetManifestResourceStream(resource))
            {
                if (stream == null) throw new FileNotFoundException("Embedded resource " + resource + " is missing from " + typeof(SvgIcon).Assembly.GetName().Name);
                using (var reader = new StreamReader(stream, Encoding.UTF8)) return reader.ReadToEnd();
            }
        }

        // Drawn once per size, for a host to keep: never disposed
        public static Image Picture(string name, int px)
        {
            var key = new KeyValuePair<string, int>(name, px);
            lock (Pictures)
            {
                if (!Pictures.TryGetValue(key, out var picture)) Pictures[key] = picture = Draw(Source(name), px);
                return picture;
            }
        }

        private static Image Draw(string svg, int px)
        {
            var root = XDocument.Parse(svg).Root;
            XNamespace ns = root.Name.Namespace;
            var box = ((string)root.Attribute("viewBox") ?? "0 0 16 16").Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries).Select(Number).ToArray();
            var classes = new Dictionary<string, Color>(); // .Name{fill:#rrggbb;}
            foreach (var style in root.Descendants(ns + "style"))
                foreach (Match m in Regex.Matches(style.Value, @"\.([\w-]+)\s*\{\s*fill\s*:\s*([^;}]+)"))
                    classes[m.Groups[1].Value] = Colour(m.Groups[2].Value.Trim());

            var bitmap = new Bitmap(px, px, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(bitmap))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.ScaleTransform((float)(px / box[2]), (float)(px / box[3]));
                g.TranslateTransform((float)-box[0], (float)-box[1]);
                g.SetClip(new RectangleF((float)box[0], (float)box[1], (float)box[2], (float)box[3]));
                foreach (var path in root.Descendants(ns + "path"))
                {
                    var cls = (string)path.Attribute("class");
                    var fill = (string)path.Attribute("fill");
                    Color colour;
                    if (cls != null && classes.TryGetValue(cls, out var c)) colour = c;
                    else if (fill != null && fill != "none") colour = Colour(fill);
                    else continue;
                    using (var shape = Shape((string)path.Attribute("d")))
                    using (var brush = new SolidBrush(colour))
                        g.FillPath(brush, shape);
                }
            }
            return bitmap;
        }

        // Winding is SVG's default fill rule, nonzero
        private static GraphicsPath Shape(string d)
        {
            var path = new GraphicsPath(FillMode.Winding);
            var tokens = Regex.Matches(d ?? "", @"[A-Za-z]|[-+]?(?:\d+\.?\d*|\.\d+)(?:[eE][-+]?\d+)?").Cast<Match>().Select(m => m.Value).ToList();
            var i = 0;
            char command = ' ';
            PointF current = PointF.Empty, start = PointF.Empty;
            float Next() => (float)Number(tokens[i++]);
            while (i < tokens.Count)
            {
                if (char.IsLetter(tokens[i][0])) command = tokens[i++][0];
                switch (command)
                {
                    case 'M':
                        path.StartFigure();
                        current = start = new PointF(Next(), Next());
                        command = 'L'; // Pairs after a move are lines
                        break;
                    case 'L': { var p = new PointF(Next(), Next()); path.AddLine(current, p); current = p; break; }
                    case 'H': { var p = new PointF(Next(), current.Y); path.AddLine(current, p); current = p; break; }
                    case 'V': { var p = new PointF(current.X, Next()); path.AddLine(current, p); current = p; break; }
                    case 'C':
                    {
                        var c1 = new PointF(Next(), Next());
                        var c2 = new PointF(Next(), Next());
                        var p = new PointF(Next(), Next());
                        path.AddBezier(current, c1, c2, p);
                        current = p;
                        break;
                    }
                    case 'Z': case 'z':
                        path.CloseFigure();
                        current = start;
                        command = ' ';
                        break;
                    default:
                        throw new FormatException("SVG path command '" + command + "' is not drawn by SvgIcon (only absolute M, L, H, V, C, Z)");
                }
            }
            return path;
        }

        private static double Number(string s) => double.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);

        private static Color Colour(string s) =>
            s.StartsWith("#", StringComparison.Ordinal) ? Color.FromArgb(255, Color.FromArgb(int.Parse(s.Substring(1), NumberStyles.HexNumber))) : Color.FromName(s);
    }
}
