using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using ExecutionPlan.Core;

namespace ExecutionPlan.Render
{
    // Theme values as System.Drawing objects
    public static class ThemeDrawing
    {
        public static Color ToColor(this ThemeColor color) => Color.FromArgb(color.Argb);

        // In points: WinForms scales them with the monitor
        public static Font ToFont(this ThemeFont font, ThemeSize size, FontStyle style = FontStyle.Regular) => new Font(font.Name, size.Points, style);

        // The radius is cut to fit; a given path is reused
        public static GraphicsPath RoundedRect(RectangleF r, float radius, GraphicsPath path = null)
        {
            if (path == null) path = new GraphicsPath(); else path.Reset();
            var d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            if (d <= 0) { path.AddRectangle(r); return path; }
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
