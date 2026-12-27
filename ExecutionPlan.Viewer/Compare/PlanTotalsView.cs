using DevExpress.Utils;
using ExecutionPlan.Core;
using ExecutionPlan.Core.Compare;
using ExecutionPlan.Render;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace ExecutionPlan.Viewer
{
    // Totals of the two plans over the compare tab's map, a tile a figure: cost, compile time and warnings; for actual
    // plans also duration, CPU, logical reads, UDF time (when either has it), waits and granted memory
    // A tile: icon, A's sum → B's, the difference and its percent of A's, green when B takes less, red when more, grey 0 when
    // they read the same. Filled as far as the change goes, the whole colour at 100 % or more. The figure's name is its tooltip
    // One line when there is room, else two. Tiles share a row at the widest one's width and wrap; the view is as high
    // as its rows
    public sealed class PlanTotalsView : Control, IToolTipControlClient
    {
        #region Fields and setup

        private const int Edge = 6, Gap = 6, Pad = 8, Icon = 32;

        private static readonly Color Back = Color.White, Border = Color.FromArgb(190, 190, 190), Ink = Color.FromArgb(30, 30, 30),
            Dim = Color.FromArgb(120, 120, 120);

        private readonly Font _values = new Font("Segoe UI", 11f), _before = new Font("Segoe UI", 9f), _delta = new Font("Segoe UI", 10f, FontStyle.Bold);
        private readonly Dictionary<string, Image> _icons = new Dictionary<string, Image>();
        private List<Tile> _tiles = new List<Tile>();
        private int _tileWidth;

        private int TileHeight => 2 * Pad + Math.Max(Icon, Math.Max(_before.Height + _values.Height, 2 * _delta.Height));

        // A figure's tile: what it is, its sums written, B's against A's; the widths it needs in one line and in two
        private sealed class Tile
        {
            public string Caption, Icon, A, B, Delta, Percent;
            public int Trend; // -1 less, 1 more, 0 the same
            public double Change; // How far: the difference against A's, 1 for 100 % or more (or A's of 0)
            public int OneLine, TwoLines;
            public string Values => A + " → " + B;
        }

        public PlanTotalsView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Back;
            GridTooltips.Shared.AddClientControl(this);
        }

        #endregion

        #region Tiles

        public PlanComparison Comparison
        {
            set => ShowTiles(value == null ? new List<Tile>() : TilesOf(value));
        }

        // The widths each tile needs; the tiles as wide as the widest needs in two lines
        private void ShowTiles(List<Tile> tiles)
        {
            _tiles = tiles;
            foreach (var t in _tiles)
            {
                t.OneLine = 3 * Pad + Icon + TextWidth(t.Values, _values) + 2 * Pad + TextWidth(t.Delta, _delta) + (t.Percent == null ? 0 : Pad + TextWidth(t.Percent, _delta));
                t.TwoLines = 3 * Pad + Icon + Math.Max(TextWidth(t.A, _before), TextWidth(t.B, _values)) + 2 * Pad + Math.Max(TextWidth(t.Delta, _delta), TextWidth(t.Percent, _delta));
            }
            _tileWidth = _tiles.Select(t => t.TwoLines).DefaultIfEmpty(0).Max();
            Relayout();
            Invalidate();
        }

        private static int TextWidth(string text, Font font) => TextRenderer.MeasureText(text ?? "", font, Size.Empty, TextFormatFlags.NoPadding).Width;

        private static List<Tile> TilesOf(PlanComparison c)
        {
            StatementGroupSummary a = c.A.Totals, b = c.B.Totals;
            Func<double?, string> duration = v => Figures.Duration(v), count = v => v.HasValue ? Figures.Count((long)v.Value) : null,
                cost = v => v.HasValue ? Figures.Cost(v.Value) : null, size = v => v.HasValue ? Figures.Size((long)v.Value) : null;
            var tiles = new List<Tile>
            {
                Of("Estimated cost", Icons.Cost, a.Cost, b.Cost, cost),
                Of("Compile time", Icons.Compile, a.CompileMs, b.CompileMs, duration)
            };
            if (c.ByDuration)
            {
                tiles.Add(Of("Duration", Icons.Duration, a.DurationMs, b.DurationMs, duration));
                tiles.Add(Of("CPU", Icons.Cpu, a.CpuMs, b.CpuMs, duration));
                tiles.Add(Of("Logical reads", Icons.Reads, a.LogicalReads, b.LogicalReads, count));
                if (a.UdfElapsedMs != null || b.UdfElapsedMs != null)
                    tiles.Add(Of("UDF", Icons.Udf, a.UdfElapsedMs, b.UdfElapsedMs, duration));
                tiles.Add(Of("Waits", Icons.Waits, a.WaitMs, b.WaitMs, duration));
            }
            tiles.Add(Of("Warnings", Icons.Warnings, a.WarningCount, b.WarningCount, count));
            if (c.ByDuration)
                tiles.Add(Of("Granted memory", Icons.Granted, a.GrantedMemoryKb, b.GrantedMemoryKb, size));
            return tiles;
        }

        // A figure's tile; the difference is written as the figure is, signed, with its percent of A's. A plan without the figure counts as 0
        private static Tile Of(string caption, string icon, double? a, double? b, Func<double?, string> write)
        {
            a = a ?? 0;
            b = b ?? 0;
            var tile = new Tile { Caption = caption, Icon = icon, A = write(a), B = write(b), Delta = Difference(a, b, write) };
            if (write(a) != write(b))
            {
                var d = b.Value - a.Value;
                tile.Trend = d < 0 ? -1 : 1;
                tile.Change = a.Value > 0 ? Math.Min(1, Math.Abs(d) / a.Value) : 1;
                if (a.Value > 0) tile.Percent = (d > 0 ? "+" : "") + Figures.Percent(d / a.Value * 100);
            }
            return tile;
        }

        // B's figure against A's, written as the figure is and signed ("-43", "+5,016"), "0" when both are written the
        // same; a plan without the figure counts as 0
        private static string Difference(double? a, double? b, Func<double?, string> write)
        {
            a = a ?? 0;
            b = b ?? 0;
            if (write(a) == write(b)) return "0";
            var d = b.Value - a.Value;
            return (d > 0 ? "+" : "") + write(d);
        }

        // The status bar on a compare tab, in DiagramData.StatusFigures' order: each figure B's against A's as its tile shows
        // it, the kind they are compared by; actual figures are left out when compared by estimates, as their tiles are
        public static string[] StatusFigures(PlanComparison c)
        {
            StatementGroupSummary a = c.A.Totals, b = c.B.Totals;
            Func<double?, string> duration = v => Figures.Duration(v), count = v => v.HasValue ? Figures.Count((long)v.Value) : null,
                cost = v => v.HasValue ? Figures.Cost(v.Value) : null;
            string Actual(double? x, double? y, Func<double?, string> write) => c.ByDuration ? Difference(x, y, write) : null;
            return new[]
            {
                Difference(a.Cost, b.Cost, cost),
                c.ByDuration ? "ACTUAL" : "ESTIMATED",
                Difference(a.CompileMs, b.CompileMs, duration),
                Actual(a.DurationMs, b.DurationMs, duration),
                Actual(a.CpuMs, b.CpuMs, duration),
                a.UdfElapsedMs == null && b.UdfElapsedMs == null ? null : Actual(a.UdfElapsedMs, b.UdfElapsedMs, duration),
                Actual(a.WaitMs, b.WaitMs, duration),
                Actual(a.LogicalReads, b.LogicalReads, count),
                Difference(a.StatementCount, b.StatementCount, count),
                a.MissingIndexCount + b.MissingIndexCount > 0 ? Difference(a.MissingIndexCount, b.MissingIndexCount, count) : null,
                Difference(a.WarningCount, b.WarningCount, count)
            };
        }

        #endregion

        #region Tooltip

        bool IToolTipControlClient.ShowToolTips => true;

        ToolTipControlInfo IToolTipControlClient.GetObjectInfo(Point point)
        {
            for (var i = 0; i < _tiles.Count; i++)
                if (TileAt(i).Contains(point)) return new ToolTipControlInfo(_tiles[i], _tiles[i].Caption);
            return null;
        }

        #endregion

        #region Layout

        private int PerRow => Math.Max(1, Math.Min(_tiles.Count, (ClientSize.Width - 2 * Edge + Gap) / (_tileWidth + Gap)));

        // A row's tiles share its width, each as wide as the widest needs at least
        private int TileWidth => Math.Max(_tileWidth, (ClientSize.Width - 2 * Edge - (PerRow - 1) * Gap) / PerRow);

        private Rectangle TileAt(int i) =>
            new Rectangle(Edge + i % PerRow * (TileWidth + Gap), Edge + i / PerRow * (TileHeight + Gap), TileWidth, TileHeight);

        // As high as its rows
        private void Relayout()
        {
            var rows = (_tiles.Count + PerRow - 1) / PerRow;
            Height = rows == 0 ? 0 : Edge + rows * (TileHeight + Gap);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Relayout();
        }

        #endregion

        #region Painting

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Back);
            for (var i = 0; i < _tiles.Count; i++) DrawTile(e.Graphics, TileAt(i), _tiles[i]);
        }

        private void DrawTile(Graphics g, Rectangle r, Tile t)
        {
            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
            if (t.Trend != 0)
                using (var fill = new SolidBrush(Tint((t.Trend < 0 ? Theme.BarReads : Theme.BarDuration).ToColor(), t.Change))) g.FillRectangle(fill, r);
            using (var pen = new Pen(Border)) g.DrawRectangle(pen, r);
            if (!_icons.TryGetValue(t.Icon, out var image)) _icons[t.Icon] = image = StatementAlignmentView.RenderIcon(t.Icon, Icon);
            g.DrawImage(image, new Rectangle(r.X + Pad, r.Y + (r.Height - Icon) / 2, Icon, Icon));
            var colour = t.Trend < 0 ? StatementAlignmentView.Less : t.Trend > 0 ? StatementAlignmentView.More : Dim;
            var text = Rectangle.FromLTRB(r.X + 2 * Pad + Icon, r.Y, r.Right - Pad, r.Bottom);
            if (t.OneLine <= r.Width)
            {
                // A → B; the difference and the percent at the right
                TextRenderer.DrawText(g, t.Values, _values, text, Ink, flags);
                var percent = t.Percent == null ? 0 : TextWidth(t.Percent, _delta) + Pad;
                if (t.Percent != null) TextRenderer.DrawText(g, t.Percent, _delta, text, colour, flags | TextFormatFlags.Right);
                TextRenderer.DrawText(g, t.Delta, _delta, Rectangle.FromLTRB(text.X, text.Y, text.Right - percent, text.Bottom), colour, flags | TextFormatFlags.Right);
            }
            else
            {
                // A over B; the difference over the percent, at the right
                var middle = r.Y + r.Height / 2;
                TextRenderer.DrawText(g, t.A, _before, new Rectangle(text.X, middle - _before.Height, text.Width, _before.Height), Dim, flags | TextFormatFlags.EndEllipsis);
                TextRenderer.DrawText(g, t.B, _values, new Rectangle(text.X, middle, text.Width, _values.Height), Ink, flags | TextFormatFlags.EndEllipsis);
                if (t.Percent == null) TextRenderer.DrawText(g, t.Delta, _delta, text, colour, flags | TextFormatFlags.Right);
                else
                {
                    TextRenderer.DrawText(g, t.Delta, _delta, new Rectangle(text.X, middle - _delta.Height, text.Width, _delta.Height), colour, flags | TextFormatFlags.Right);
                    TextRenderer.DrawText(g, t.Percent, _delta, new Rectangle(text.X, middle, text.Width, _delta.Height), colour, flags | TextFormatFlags.Right);
                }
            }
        }

        // White blended toward the colour as far as share goes (0 to 1)
        private static Color Tint(Color c, double share) =>
            Color.FromArgb(255 - (int)Math.Round((255 - c.R) * share), 255 - (int)Math.Round((255 - c.G) * share), 255 - (int)Math.Round((255 - c.B) * share));

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                GridTooltips.Shared.RemoveClientControl(this);
                _values.Dispose();
                _before.Dispose();
                _delta.Dispose();
                foreach (var image in _icons.Values) image.Dispose();
            }
            base.Dispose(disposing);
        }

        #endregion
    }
}
