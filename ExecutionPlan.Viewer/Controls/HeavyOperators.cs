using DevExpress.TreeMap;
using DevExpress.XtraTreeMap;
using ExecutionPlan.Core;
using ExecutionPlan.Core.Diagram;
using ExecutionPlan.Render;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace ExecutionPlan.Viewer
{
    // "Heavy Operators" panel: operators the diagram shows as one tree map per figure of the plan (TreeMapTiles.Groups), the
    // heaviest first; a figure without data is not shown. A tile is sized by its share and coloured as the diagram colours it
    // (DiagramView.Tint), with icon, name, figure and share where they fit; beyond TreeMapTiles.MaxTiles they are one tile
    // A click selects the operator in the plan and every tree map; one selected elsewhere comes up selected here
    // A figure can be hidden (ShowGroup), the others take its room; a plan of one figure shows it whatever is hidden
    public sealed class HeavyOperators : UserControl
    {
        #region Fields and setup

        // The tile of the operators left out: a neutral grey, no colour of the diagram
        private static readonly Color RestColour = Theme.HeavyOperatorsRest.ToColor();
        // The share in a tile's middle: dark grey, clear on the pale tiles and the deep alike
        private static readonly Color ShareColour = Theme.HeavyOperatorsShare.ToColor();
        // Gap between icon and text. The icon is as tall as the two lines, drawn only where as much room again is left for the text
        private const int IconGap = 4;
        private const int Pad = 3;

        private readonly TableLayoutPanel _layout = new TableLayoutPanel();
        private readonly Label _placeholder = new Label { Dock = DockStyle.Fill, Text = "No data", TextAlign = ContentAlignment.MiddleCenter, ForeColor = SystemColors.GrayText };
        private readonly List<Map> _maps = new List<Map>();
        // The statements shown (null: none), and the figures hidden (their DiagramCostMode)
        private IReadOnlyList<PlanStatement> _statements;
        private readonly HashSet<string> _hidden = new HashSet<string>();
        // The groups the layout shows (their modes), null until the first layout
        private string _layoutKey;
        // The operator selected (in the plan, a grid or a tile): its statement and node id; null for none
        private PlanStatement _selectedStatement;
        private int? _selectedNode;
        // The tooltip of the operator under the mouse (the plan's own tooltip window), and the tile it shows
        private DiagramTooltipWindow _tip;
        private TreeMapTile _tipTile;
        // Where the mouse was clicked (on the screen): no tooltip until it moves from there, it would cover the operator the plan went to
        private Point? _clickedAt;
        // The bold of the panel's font: the tiles' names (the figures are in the panel's font)
        private Font _bold;
        private Font Bold => _bold ?? (_bold = new Font(Font, FontStyle.Bold));
        // The tile's share in its middle: half as large again as the panel's font
        private Font _large;
        private Font Large => _large ?? (_large = new Font(Font.FontFamily, Font.Size * 1.5F, Font.Style, Font.Unit));

        // A tile clicked: its operator and its tree map's kind. The host selects it in the plan (flashed in the kind's colour) and the other panels
        public event Action<PlanOperator, ShareKind> ItemSelected;

        public HeavyOperators()
        {
            _layout.Dock = DockStyle.Fill;
            _layout.Margin = Padding.Empty;
            _layout.Padding = Padding.Empty;
            Controls.Add(_layout);
        }

        #endregion

        #region Groups and tiles

        // One figure: its tree map and the items it shows, by tile. No caption: its colour tells which figure it is
        private sealed class Map
        {
            public TreeMapGroup Group;
            public TreeMapControl Chart;
            public readonly List<TreeMapCustomItem> Items = new List<TreeMapCustomItem>();
            // Items' bounds as last painted (by index of Items), for the mouse: null until the first paint
            public Rectangle[] Bounds;
        }

        // Shows the operators of the diagram's statements (null or none clears). The tree maps are filled here, so a panel not on screen costs nothing
        public void LoadStatements(IReadOnlyList<PlanStatement> statements)
        {
            _statements = statements;
            Reload();
        }

        // Whether a figure's tree map is shown (not hidden by ShowGroup)
        public bool Shows(string mode) => !_hidden.Contains(mode);

        // Shows or hides a figure's tree map (a DiagramCostMode): the panel is laid out again, the others in its room
        public void ShowGroup(string mode, bool shown)
        {
            if (!(shown ? _hidden.Remove(mode) : _hidden.Add(mode))) return;
            Reload();
        }

        private void Reload()
        {
            HideTip();
            var statements = _statements;
            var shown = new List<KeyValuePair<TreeMapGroup, List<TreeMapTile>>>();
            var groups = statements != null && statements.Count > 0 ? TreeMapTiles.Groups(statements[0]) : new TreeMapGroup[0];
            foreach (var group in groups)
            {
                if (groups.Count > 1 && _hidden.Contains(group.Mode)) continue;
                var tiles = TreeMapTiles.Build(statements, group.Mode);
                if (tiles.Count > 0) shown.Add(new KeyValuePair<TreeMapGroup, List<TreeMapTile>>(group, tiles));
            }
            Arrange(shown.Select(x => x.Key).ToList());
            for (var i = 0; i < _maps.Count; i++) Fill(_maps[i], shown[i].Value);
            Repaint();
        }

        // Operator selected in the plan or a grid, by statement and node id (null: none, the statement's node has no tile). Shown at once, or when the tree maps are filled
        public void SelectOperator(PlanStatement st, int? nodeId)
        {
            _selectedStatement = st;
            _selectedNode = nodeId;
            Repaint();
        }

        // Layout of the groups shown: a tree map each, rebuilt only when the groups change; none shows the placeholder
        private void Arrange(IReadOnlyList<TreeMapGroup> groups)
        {
            var key = string.Join(",", groups.Select(g => g.Mode));
            if (key == _layoutKey) return;
            _layoutKey = key;
            _layout.SuspendLayout();
            _layout.Controls.Clear();
            foreach (var map in _maps) map.Chart.Dispose();
            _maps.Clear();
            _layout.ColumnStyles.Clear();
            _layout.RowStyles.Clear();
            if (groups.Count == 0)
            {
                _layout.ColumnCount = 1;
                _layout.RowCount = 1;
                _layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
                _layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
                _layout.Controls.Add(_placeholder, 0, 0);
            }
            else
            {
                _layout.ColumnCount = groups.Count;
                _layout.RowCount = 1;
                _layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
                for (var i = 0; i < groups.Count; i++)
                {
                    _layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F / groups.Count));
                    var map = NewMap(groups[i]);
                    _maps.Add(map);
                    _layout.Controls.Add(map.Chart, i, 0);
                }
            }
            _layout.ResumeLayout(true);
        }

        private Map NewMap(TreeMapGroup group)
        {
            var map = new Map { Group = group };
            map.Chart = new TreeMapControl
            {
                Dock = DockStyle.Fill,
                // The selection is the panel's own (see PaintTiles): the tree map's would not carry the operator
                SelectionMode = ElementSelectionMode.None,
                // The tooltip is the plan's, not the tree map's (see OnTileHover)
                ShowToolTips = false,
                Colorizer = new TileColorizer(group.Kind),
            };
            map.Chart.BorderOptions.Visible = false; // The tiles' own lines part them; no frame around the map
            map.Chart.Paint += (s, e) => PaintTiles(map, e.Graphics);
            map.Chart.MouseDown += (s, e) => OnTileClick(map, e);
            map.Chart.MouseMove += (s, e) => OnTileHover(map, e);
            map.Chart.MouseLeave += (s, e) => HideTip();
            return map;
        }

        // Tiles of a tree map: one item each, its operator in the tag (for TileColorizer). No label: PaintTiles draws the text
        private static void Fill(Map map, IEnumerable<TreeMapTile> tiles)
        {
            var storage = new TreeMapItemStorage();
            map.Items.Clear();
            map.Bounds = null;
            foreach (var tile in tiles)
            {
                var item = new TreeMapCustomItem { Label = string.Empty, Value = tile.Share, Tag = tile };
                storage.Items.Add(item);
                map.Items.Add(item);
            }
            map.Chart.DataAdapter = storage;
        }

        // The tile's selected state: the operator selected in the plan or a grid
        private bool IsSelected(TreeMapTile tile) =>
            tile.Operator != null && _selectedNode == tile.Operator.NodeId && ReferenceEquals(_selectedStatement, tile.Operator.Statement);

        private void Repaint()
        {
            foreach (var map in _maps) map.Chart.Invalidate();
        }

        #endregion

        #region Mouse and tooltip

        // Left click on a tile: its operator goes to the host, unless already selected or the tile of those left out
        private void OnTileClick(Map map, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            HideTip();
            _clickedAt = map.Chart.PointToScreen(e.Location);
            var op = (ItemAt(map, e.Location)?.Tag as TreeMapTile)?.Operator;
            if (op == null) return;
            if (ReferenceEquals(op.Statement, _selectedStatement) && op.NodeId == _selectedNode) return;
            ItemSelected?.Invoke(op, map.Group.Kind);
        }

        // The operator's tooltip, the plan's own, beside the tile under the mouse. Windows sends a move without one when a
        // window goes from under the mouse (the tooltip a click hides), and a hand trembles: neither brings it back
        private void OnTileHover(Map map, MouseEventArgs e)
        {
            if (_clickedAt is Point at)
            {
                var now = map.Chart.PointToScreen(e.Location);
                var slack = SystemInformation.DragSize;
                if (Math.Abs(now.X - at.X) <= slack.Width && Math.Abs(now.Y - at.Y) <= slack.Height) return;
                _clickedAt = null;
            }
            var item = ItemAt(map, e.Location);
            var tile = item?.Tag as TreeMapTile;
            if (tile?.Operator == null) { HideTip(); return; }
            if (ReferenceEquals(tile, _tipTile) && _tip != null && _tip.Visible) return;
            if (_tip == null || _tip.IsDisposed) // (again once disposed: it goes with its owner, a floating panel's form closed or docked back)
            {
                _tip = new DiagramTooltipWindow();
                // The mouse off the tooltip and off the panel (the tree maps come and go with the statement's figures)
                _tip.MouseLeft += () => { if (!ClientRectangle.Contains(PointToClient(MousePosition))) HideTip(); };
            }
            _tipTile = tile;
            _tip.ShowFor(tile.Operator, map.Chart.RectangleToScreen(map.Chart.GetItemBounds(item)), MousePosition, FindForm());
        }

        private void HideTip()
        {
            _tipTile = null;
            if (_tip != null && _tip.Visible) _tip.Hide();
        }

        // Item under a point (null: none), by the bounds the last paint kept: the tree map's own lookup is slow for every move of the mouse
        private static TreeMapCustomItem ItemAt(Map map, Point point)
        {
            var bounds = map.Bounds;
            for (var i = 0; i < map.Items.Count; i++)
                if ((bounds != null ? bounds[i] : map.Chart.GetItemBounds(map.Items[i])).Contains(point)) return map.Items[i];
            return null;
        }

        #endregion

        #region Painting

        // Tiles' icon and text, and the selected tile's frame. Icon where there is room, name level with it, figure
        // under the name; the tile of those left out shows its count
        private void PaintTiles(Map map, Graphics g)
        {
            var bounds = new Rectangle[map.Items.Count];
            for (var i = 0; i < bounds.Length; i++) bounds[i] = map.Chart.GetItemBounds(map.Items[i]);
            map.Bounds = bounds;
            for (var i = 0; i < bounds.Length; i++)
            {
                var tile = map.Items[i].Tag as TreeMapTile;
                if (tile == null) continue;
                var box = bounds[i];
                if (box.Width <= 2 * Pad || box.Height <= 2 * Pad) continue;
                DrawTile(g, box, tile, Bold, Font, Large);
                // The frame of the selected operator, the diagram's
                if (IsSelected(tile)) g.DrawRectangle(SelectPen, box.X + 1, box.Y + 1, box.Width - 3, box.Height - 3);
            }
        }

        private static readonly Pen SelectPen = new Pen(DiagramColors.Frame, 3F);

        private static void DrawTile(Graphics g, Rectangle box, TreeMapTile tile, Font name, Font figure, Font share)
        {
            DrawShare(g, box, tile, share, name.Height + figure.Height);
            var left = box.Left + Pad;
            var top = box.Top + Pad;
            var right = box.Right - Pad;
            var bottom = box.Bottom - Pad;
            var flags = TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
            // No text where a few letters would not fit (an ellipsis says nothing; the tooltip names the operator)
            if (bottom - top < name.Height || right - left < 2 * name.Height) return;
            var iconSize = name.Height + figure.Height; // The name and the figure beside it
            if (tile.Operator != null && bottom - top >= iconSize && right - left >= 2 * iconSize + IconGap)
            {
                var icon = DiagramPictures.IconOf(tile.Operator, iconSize);
                if (icon != null)
                {
                    g.DrawImage(icon, left, top, iconSize, iconSize);
                    left += iconSize + IconGap;
                }
            }
            TextRenderer.DrawText(g, tile.Label, name, new Rectangle(left, top, right - left, name.Height), DiagramColors.Text, flags);
            var figureTop = top + name.Height;
            if (tile.Figure != null && bottom - figureTop >= figure.Height)
                TextRenderer.DrawText(g, tile.Figure, figure, new Rectangle(left, figureTop, right - left, figure.Height), DiagramColors.Text, flags);
        }

        // Tile's share of its tree map, in its middle: only where it fits whole, clear of the name and figure at the top (header high)
        private static void DrawShare(Graphics g, Rectangle box, TreeMapTile tile, Font font, int header)
        {
            var middle = box.Top + box.Height / 2;
            if (middle - font.Height / 2 < box.Top + Pad + header + Pad) return;
            var text = Figures.Percent(tile.Share);
            const TextFormatFlags flags = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
            var size = TextRenderer.MeasureText(g, text, font, Size.Empty, flags);
            if (size.Width > box.Width - 2 * Pad) return;
            TextRenderer.DrawText(g, text, font, new Rectangle(box.Left + (box.Width - size.Width) / 2, middle - size.Height / 2, size.Width, size.Height), ShareColour, flags);
        }

        // Colour of each tile as the diagram colours its share: the kind's bar colour, as deep as the part of the
        // heaviest (DiagramView.Tint). Not the theme's palette: it would paint every tile in its own colours
        private sealed class TileColorizer : ITreeMapColorizer
        {
            private readonly ShareKind _kind;

            public TileColorizer(ShareKind kind) { _kind = kind; }

            public Color GetItemColor(ITreeMapItem item, TreeMapItemGroupInfo group)
            {
                var tile = (item as TreeMapCustomItem)?.Tag as TreeMapTile;
                if (tile == null) return DiagramColors.Back;
                if (tile.Operator == null) return RestColour;
                return DiagramView.Tint(_kind, tile.Part) ?? DiagramColors.Back;
            }

            // The colours never change while the tile lives: nothing to announce
#pragma warning disable 67
            public event ColorizerChangedEventHandler ColorizerChanged;
#pragma warning restore 67
        }

        #endregion

        #region Font and disposal

        // A new font of the panel: a new bold and large too
        protected override void OnFontChanged(EventArgs e)
        {
            var old = _bold;
            var oldLarge = _large;
            _bold = null;
            _large = null;
            old?.Dispose();
            oldLarge?.Dispose();
            base.OnFontChanged(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { _tip?.Dispose(); _bold?.Dispose(); _large?.Dispose(); }
            base.Dispose(disposing);
        }

        #endregion
    }
}
