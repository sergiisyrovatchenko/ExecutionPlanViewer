using ExecutionPlan.Core;
using ExecutionPlan.Core.Diagram;
using ExecutionPlan.Core.Text;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace ExecutionPlan.Render
{
    // An item of the page's right-click menu
    public sealed class WebMenuItem
    {
        internal WebMenuItem(string command, string caption, string icon, bool beginGroup = false, string shortcut = null)
        {
            Command = command; Caption = caption; Icon = icon; BeginGroup = beginGroup; Shortcut = shortcut;
        }

        public string Command { get; }
        public string Caption { get; }
        public string Icon { get; }
        public bool BeginGroup { get; }
        public string Shortcut { get; }
    }

    // The diagram as one self-contained HTML file
    // Texts and sizes are computed here, Web\diagram.js lays the nodes out as DiagramLayout does
    public sealed class WebDiagram
    {
        #region Menus and options

        // Menu commands
        public const string Percentages = "percent:", Arrows = "arrows:", CumulativeCosts = "cumulativeCosts", Heaviest = "heaviest:",
            CompactPlan = "compactPlan", CollapseJoins = "collapseJoins", ExpandAll = "expandAll";

        // How many operators "Heaviest by ..." goes through, as in the application
        public const int HeavySteps = 15;

        // The application's diagram menu without the zoom and All statements (MainFormTests compare them)
        // Folds have no shortcut: Ctrl+1 .. Ctrl+8 switch the browser's tabs
        public static readonly IReadOnlyList<WebMenuItem> ContextMenu = new[]
        {
            new WebMenuItem(Percentages + DiagramCostMode.Duration, "Percentages by Duration", "Duration"),
            new WebMenuItem(Percentages + DiagramCostMode.Cpu, "Percentages by CPU", "Cpu"),
            new WebMenuItem(Percentages + DiagramCostMode.Io, "Percentages by I/O", "Reads"),
            new WebMenuItem(Percentages + DiagramCostMode.Cost, "Percentages by Estimated Cost", "Cost"),
            new WebMenuItem(Arrows + DiagramArrowMode.ActualRows, "Based on Actual Rows", "ArrowActualRows", true),
            new WebMenuItem(Arrows + DiagramArrowMode.EstimatedRows, "Based on Estimated Rows", "ArrowEstimatedRows"),
            new WebMenuItem(CumulativeCosts, "Show Cumulative Costs", "CumulativeCosts", true),
            new WebMenuItem(Heaviest + "duration", "Heaviest by &Duration", "HeaviestDuration", true, "Alt+1"),
            new WebMenuItem(Heaviest + "cpu", "Heaviest by CP&U", "HeaviestCpu", false, "Alt+2"),
            new WebMenuItem(Heaviest + "reads", "Heaviest by &I/O", "HeaviestReads", false, "Alt+3"),
            new WebMenuItem(Heaviest + "cost", "Heaviest by Es&timated Cost", "HeaviestCost", false, "Alt+4"),
            new WebMenuItem(CompactPlan, "Compact &plan", "CompactPlan", true),
            new WebMenuItem(ExpandAll, "&Expand all", "ExpandAll"),
            new WebMenuItem(CollapseJoins, "&Collapse all", "CollapseJoins"),
        };

        public string Title { get; set; }
        public string CostMode { get; set; } = DiagramCostMode.Cost;
        public string ArrowMode { get; set; } = DiagramArrowMode.ActualRows;
        // Percentages include the inputs
        public bool ShowCumulativeCosts { get; set; }
        // The grid above the diagram
        public bool StatementsGrid { get; set; } = true;

        #endregion

        #region Writing the page

        // The whole page as a string; Write needs less memory
        public string Html(IReadOnlyList<PlanStatement> statements)
        {
            using (var html = new StringWriter(CultureInfo.InvariantCulture))
            {
                Write(html, statements);
                return html.ToString();
            }
        }

        // Data and tooltips are gzipped in base64: 20 MB make a 6.5 MB page, read three times as fast
        public void Write(TextWriter output, IReadOnlyList<PlanStatement> statements)
        {
            if (output == null) throw new ArgumentNullException(nameof(output));
            if (statements == null) throw new ArgumentNullException(nameof(statements));
            var data = new StringBuilder(1 << 16);
            var w = new JsonWriter(data);
            var tips = new TipList(w);
            using (var measurer = new DiagramTextMeasurer()) WriteData(w, tips, statements, measurer);
            // One pass: a marker inside an inserted text stays as it is
            var page = Resource("diagram.html");
            var at = 0;
            foreach (var (marker, text, packed) in new[] { ("/*TITLE*/", new StringBuilder(System.Net.WebUtility.HtmlEncode(Title ?? "Execution plan")), false), ("/*DATA*/", data, true), ("/*SCRIPT*/", new StringBuilder(Resource("diagram.js")), false), ("/*TIPS*/", tips.Close(), true) })
            {
                var i = page.IndexOf(marker, at, StringComparison.Ordinal);
                output.Write(page.Substring(at, i - at));
                if (packed) WritePacked(output, text); else Copy(text, output);
                at = i + marker.Length;
            }
            output.Write(page.Substring(at));
        }

        private static void Copy(StringBuilder text, TextWriter output)
        {
            var buffer = new char[1 << 15];
            for (var from = 0; from < text.Length; from += buffer.Length)
            {
                var n = Math.Min(buffer.Length, text.Length - from);
                text.CopyTo(from, buffer, 0, n);
                output.Write(buffer, 0, n);
            }
        }

        // Gzip in base64; the fastest level packs a large plan to a fifth in ~25 ms
        private static void WritePacked(TextWriter output, StringBuilder text)
        {
            using (var packed = new MemoryStream())
            {
                using (var gzip = new GZipStream(packed, CompressionLevel.Fastest, leaveOpen: true))
                using (var utf8 = new StreamWriter(gzip, new UTF8Encoding(false), 1 << 16))
                    Copy(text, utf8);
                var bytes = packed.GetBuffer();
                var chars = new char[1 << 16]; // Multiple of 4: base64 makes 4 chars of 3 bytes
                for (var from = 0; from < packed.Length; from += chars.Length / 4 * 3)
                {
                    var n = (int)Math.Min(chars.Length / 4 * 3, packed.Length - from);
                    output.Write(chars, 0, Convert.ToBase64CharArray(bytes, from, n, chars, 0));
                }
            }
        }

        internal static string Resource(string file)
        {
            using (var stream = typeof(WebDiagram).Assembly.GetManifestResourceStream("ExecutionPlan.Render.Web." + file))
            {
                if (stream == null) throw new FileNotFoundException("Embedded resource Web\\" + file + " is missing from " + typeof(WebDiagram).Assembly.GetName().Name);
                using (var reader = new StreamReader(stream, Encoding.UTF8)) return reader.ReadToEnd();
            }
        }

        private static string Svg(string name) => "data:image/svg+xml;base64," + Convert.ToBase64String(Encoding.UTF8.GetBytes(SvgIcon.Source(name)));

        #endregion

        #region Plan data

        private void WriteData(JsonWriter w, TipList tips, IReadOnlyList<PlanStatement> statements, DiagramTextMeasurer measurer)
        {
            var actual = statements.Count > 0 && statements[0].Plan.IsActual;
            var icons = new SortedSet<string>(StringComparer.Ordinal);
            var figureKinds = new HashSet<StatementFigureKind>();
            var critical = DiagramLayout.HeatWeights(statements);

            w.BeginObject();
            w.Prop("actual", actual);
            w.Prop("costMode", DiagramCostMode.Normalize(CostMode));
            w.Prop("arrowMode", DiagramArrowMode.Normalize(ArrowMode));
            w.Prop("cumulative", ShowCumulativeCosts);
            WriteTheme(w);

            w.Array("statements", statements, st =>
            {
                var block = DiagramContent.BlockOf(st, measurer);
                WriteStatement(w, st, block, critical[st], ArrowMode, measurer, icons, tips);
                foreach (var f in block.Figures) figureKinds.Add(f.Kind);
            });
            if (StatementsGrid) WriteGrid(w, tips, statements);

            w.Key("heaviest");
            w.BeginObject();
            foreach (var kind in DiagramLayout.HeatKinds)
                w.Array(KindName(kind), DiagramLayout.Heaviest(statements, kind).Take(HeavySteps), op => w.Array(new[] { op.Statement.Index, op.NodeId }, w.Value));
            w.EndObject();

            // Pictures: operators, badges, header figures, menu
            w.Key("icons");
            w.BeginObject();
            foreach (var key in icons) w.Prop(key, DataUri(DiagramIcons.IconImage(key)));
            w.EndObject();
            w.Array("overlays", Enum.GetValues(typeof(DiagramIcons.Overlay)).Cast<DiagramIcons.Overlay>(), o => w.Value(DataUri(DiagramIcons.OverlayImage(o))));
            w.Key("figureIcons");
            w.BeginObject();
            foreach (var kind in figureKinds) w.Prop(kind.ToString(), Svg(kind.ToString()));
            w.EndObject();
            w.Array("menu", ContextMenu, item =>
            {
                w.BeginObject();
                w.Prop("command", item.Command);
                w.Prop("caption", item.Caption);
                w.Prop("icon", Svg(item.Icon));
                w.Prop("group", item.BeginGroup);
                w.Prop("shortcut", item.Shortcut);
                w.EndObject();
            });

            w.WriteLabels("labels");
            w.EndObject();
        }

        #endregion

        #region Theme and fonts

        // CSS colours, fonts with their metrics, sizes
        private static void WriteTheme(JsonWriter w)
        {
            w.Key("theme");
            w.BeginObject();
            void Colour(string key, Color c) => w.Prop(key, Css(c));
            Colour("back", DiagramColors.Back); Colour("text", DiagramColors.Text); Colour("frame", DiagramColors.Frame);
            Colour("header", DiagramColors.Header);
            Colour("statement", DiagramColors.StatementText); Colour("missing", DiagramColors.MissingIndex);
            Colour("costText", DiagramColors.CostText); Colour("cpu", DiagramColors.Cpu); Colour("stub", DiagramColors.Stub);
            Colour("arrow", DiagramColors.Arrow); Colour("rowLabel", DiagramColors.RowLabel); Colour("halo", DiagramColors.RowLabelHalo);
            Colour("rowLabelSub", DiagramColors.RowLabelSub); Colour("skew", DiagramColors.RowLabelSkew);
            Colour("toggleBorder", DiagramColors.ToggleBorder); Colour("toggleBack", DiagramColors.ToggleBack); Colour("toggleText", DiagramColors.ToggleText);
            Colour("toggleHoverBack", DiagramColors.ToggleHoverBack); Colour("toggleHoverBorder", DiagramColors.ToggleHoverBorder);
            Colour("tipBack", DiagramColors.TipBack); Colour("tipBorder", DiagramColors.TipBorder); Colour("tipDesc", DiagramColors.TipDesc);
            Colour("tipRule", DiagramColors.TipRule); Colour("tipKey", DiagramColors.TipKey); Colour("tipWarn", DiagramColors.TipWarn);
            Colour("tipMark", Theme.TipMarkText.ToColor()); Colour("tipBullet", Theme.TipBullet.ToColor());
            Colour("barTrack", Theme.TipBarTrack.ToColor()); Colour("barThumb", Theme.TipBarThumb.ToColor());
            Colour("barThumbHot", Theme.TipBarThumbHot.ToColor()); Colour("barThumbDrag", Theme.TipBarThumbDrag.ToColor());
            w.Prop("tipBarWidth", Theme.TipBarWidth.Px);
            w.Prop("tipTextWidth", Theme.TipTextWidth.Px);
            // Statements grid
            w.Prop("uiFont", Theme.UiFont.Name);
            Colour("gridSelection", Theme.GridSelection.ToColor());
            w.Prop("uiPx", Theme.UiSize.Px);
            w.Prop("notRun", DiagramColors.NotRunOpacity, 4);
            w.Array("divergence", DiagramColors.ArrowDivergence, c => w.Value(Css(c)));
            w.Array("divergenceEdge", DiagramColors.ArrowDivergenceEdge, c => w.Value(Css(c)));
            // As [r, g, b]: the page blends them with the background
            w.Key("bars");
            w.BeginObject();
            foreach (var kv in DiagramColors.ShareBars) w.Array(KindName(kv.Key), new int[] { kv.Value.R, kv.Value.G, kv.Value.B }, w.Value);
            w.EndObject();
            // By token kind
            w.Array("sql", DiagramColors.Sql, c => w.Value(Css(c)));

            // Metrics per pixel of size; the width of FontSample tells a substituted font
            w.Prop("fontSample", FontSample);
            w.Key("fonts");
            w.BeginObject();
            void Font(string key, FontSpec font) => FontOf(w, key, font.Face, font.Weight, font.Px);
            Font("node", DiagramFonts.Node); Font("nodeBold", DiagramFonts.NodeBold); Font("small", DiagramFonts.Small); Font("smallBold", DiagramFonts.SmallBold);
            Font("header", DiagramFonts.Header); Font("ellipsis", DiagramFonts.Ellipsis);
            FontOf(w, "tip", Theme.Font.Name, 400, Theme.TipSize.Px);
            FontOf(w, "tipBold", Theme.Font.Name, 700, Theme.TipSize.Px);
            FontOf(w, "tipHeader", Theme.Font.Name, 700, Theme.TipHeaderSize.Px);
            FontOf(w, "tipCode", Theme.CodeFont.Name, 400, Theme.TipSize.Px);
            w.EndObject();
            w.EndObject();
        }

        // Typical text of a diagram
        private const string FontSample = "Clustered Index Seek (Clustered) [dbo].[Orders] 1,234,567 of 890 (12.5%) 0.123s";

        private static void FontOf(JsonWriter w, string key, string face, int weight, float px)
        {
            using (var dw = new DWriteFont(face, 100, weight))
            {
                w.Key(key);
                w.BeginObject();
                w.Prop("face", face);
                w.Prop("generic", face == Theme.CodeFont.Name ? "monospace" : "sans-serif"); // Fallback font
                w.Prop("weight", weight);
                w.Prop("px", px);
                w.Prop("ascent", dw.Ascent / 100.0, 6);
                w.Prop("descent", dw.Descent / 100.0, 6);
                w.Prop("lineGap", dw.LineGap / 100.0, 6);
                w.Prop("cap", dw.CapHeight / 100.0, 6);
                w.Prop("sample", DWriteText.Width(FontSample, dw) / 100.0, 6);
                w.EndObject();
            }
        }

        #endregion

        #region Statements, nodes and arrows

        // With the size of its first layout: the page lays a statement out only when it shows it
        private static void WriteStatement(JsonWriter w, PlanStatement st, DiagramContent.Block block, double[] heat, string arrowMode, DiagramTextMeasurer measurer, SortedSet<string> icons, TipList tips)
        {
            var stmt = DiagramLayout.NodesOf(st, measurer, out var nodes, out var stubs);
            var index = new Dictionary<PlanOperator, int>();
            foreach (var op in st.Operators) if (!index.ContainsKey(op)) index[op] = index.Count;
            var actual = st.Plan.IsActual;

            w.BeginObject();
            w.Prop("index", st.Index);
            // [kind, text], + the tooltip's line
            w.Array("figures", block.Figures, f =>
            {
                w.BeginArray();
                w.Value(f.Kind.ToString());
                w.Value(f.Text);
                if (tips.Figure(st, DiagramData.ColumnOf(f.Kind)) is int tip) w.Value(tip);
                w.EndArray();
            });
            w.Array("header", block.Header, h => w.Array(new[] { h.Key, Css(h.Value) }, w.Value));
            w.Prop("headerWidth", block.HeaderWidth);
            w.Prop("cost", Figures.Cost(st.SubtreeCost));
            w.Key("node");
            WriteNode(w, stmt, icons, tips, index);

            w.Array("ops", index.Keys, op =>
            {
                w.BeginObject();
                w.Prop("id", op.NodeId);
                w.Prop("parent", op.Parent != null && index.TryGetValue(op.Parent, out var p) ? p : -1);
                w.Array("children", op.Children.Where(index.ContainsKey), c => w.Value(index[c]));
                w.Key("node");
                WriteNode(w, nodes[op], icons, tips, index);
                if (stubs.TryGetValue(op, out var stub)) { w.Key("stub"); WriteNode(w, stub, icons, tips, index); }
                // [actual rows, estimated rows]; one in an estimated plan
                w.Key("arrow");
                w.BeginArray();
                WriteArrow(w, DiagramLayout.ArrowOf(op, false), measurer);
                if (actual) WriteArrow(w, DiagramLayout.ArrowOf(op, true), measurer);
                w.EndArray();
                w.EndObject();
            });
            w.Array("roots", st.Operators.Where(op => op.Parent == null), op => w.Value(index[op]));
            Ids(w, "folded", block.Collapsed);
            Ids(w, "joinSkeleton", DiagramLayout.JoinSkeleton(st));
            Ids(w, "criticalSkeleton", DiagramLayout.CriticalSkeleton(st, heat));
            Ids(w, "compact", DiagramLayout.CompactHidden(st));
            var start = DiagramLayout.Layout(st, measurer, block.Collapsed, arrowMode);
            w.Array("size", new[] { start.Width, start.Height }, size => w.Value(size));
            w.EndObject();
        }

        private static void Ids(JsonWriter w, string key, IEnumerable<int> ids) => w.Array(key, ids.OrderBy(i => i), w.Value);

        // The page indexes them in this order
        private static readonly string[] Modes = { DiagramCostMode.Cost, DiagramCostMode.Duration, DiagramCostMode.Cpu, DiagramCostMode.Io };

        // Full doubles were a fifth of a large plan's data
        // Cut, not rounded: a part stays on its side of ShareMinPct and FrameFrom
        private const int ShadeDecimals = 4;
        private static double? Shade(double? part) => part.HasValue ? Math.Floor(part.Value * 10000) / 10000 : (double?)null;

        private static void WriteNode(JsonWriter w, DiagramNode n, SortedSet<string> icons, TipList tips, Dictionary<PlanOperator, int> index)
        {
            w.BeginObject();
            w.Prop("width", n.Width);
            w.Prop("height", n.Height);
            w.Prop("wide", n.Wide);
            w.Prop("statLines", n.StatLines);
            w.Prop("toggle", n.HasToggle);
            w.Prop("stub", n.IsStub);
            if (!n.IsStub) { w.Prop("icon", n.IconKey ?? ""); icons.Add(n.IconKey ?? ""); }
            w.Prop("label", n.Label);
            w.Prop("label2", n.Label2);
            w.Prop("alias", n.Alias);
            w.Prop("reads", n.ReadsText);
            w.Prop("readsBeside", n.ReadsBeside);
            if (n.Beside > 0) w.Prop("beside", n.Beside);
            w.Prop("readsShade", Shade(n.ReadsShade), ShadeDecimals);
            w.Prop("duration", n.DurationText);
            w.Prop("durationShade", Shade(n.DurationShade), ShadeDecimals);
            w.Prop("cpu", n.CpuText);
            w.Prop("cpuShade", Shade(n.CpuShade), ShadeDecimals);
            if (n.Badge.HasValue) w.Prop("badge", (int)n.Badge.Value);
            w.Prop("parallel", n.Parallel);
            w.Prop("batch", n.Batch);
            w.Prop("notRun", n.NotRun);
            if (!n.IsStatement)
            {
                // Percentage and its colour depth by mode
                w.Array("share", Modes.Select(n.SharePct), pct => w.Value(pct.HasValue ? Figures.Percent(pct.Value) : "–"));
                w.Array("shade", Modes, m => w.Value(Shade(n.ShareShade(m)), ShadeDecimals));
                // Same with the inputs (Show Cumulative Costs)
                w.Array("total", Modes.Select(n.TotalPct), pct => w.Value(pct.HasValue ? Figures.Percent(pct.Value) : "–"));
                w.Array("totalShade", Modes, m => w.Value(Shade(n.TotalShade(m)), ShadeDecimals));
            }
            // Line number in #tips
            w.Prop("tip", tips.Add(n, index));
            w.EndObject();
        }

        private static void WriteArrow(JsonWriter w, DiagramArrow a, DiagramTextMeasurer m)
        {
            double Width(string s) => string.IsNullOrEmpty(s) ? 0 : m.Width(s, DiagramFont.Small);
            w.BeginObject();
            w.Prop("weight", a.Weight);
            w.Prop("rows", a.RowsText);
            w.Prop("rowsWidth", Width(a.RowsText));
            w.Prop("size", a.DataSizeText);
            w.Prop("sizeWidth", Width(a.DataSizeText));
            w.Prop("read", a.ReadText);
            w.Prop("readWidth", Width(a.ReadText));
            w.Prop("skew", a.Skew);
            if (a.Divergence != 0) w.Prop("divergence", a.Divergence);
            w.Prop("notRun", a.NotRun);
            w.EndObject();
        }

        #endregion

        #region Statements grid

        // A row per statement, cell texts and bars: the statement's share of the column's sum
        private static void WriteGrid(JsonWriter w, TipList tips, IReadOnlyList<PlanStatement> statements)
        {
            if (statements.Count == 0) return;
            var columns = StatementGridColumns.All;
            var cells = statements.Select(s => columns.Select(c => c.Column.Value(s)).ToArray()).ToList();
            // No bars for a single row: nothing to compare with
            var sums = columns.Select((c, k) => statements.Count > 1 && c.Bar != null ? cells.Sum(r => Number(r[k]) ?? 0) : 0).ToArray();

            w.Key("grid");
            w.BeginObject();
            w.Array("columns", columns, c =>
            {
                w.BeginObject();
                w.Prop("caption", c.Column.Header);
                w.Prop("width", c.Width);
                w.Prop("right", c.Column.Type != typeof(string) && c.Column.Type != typeof(bool));
                w.Prop("centre", c.Column.Type == typeof(bool));
                w.Prop("statement", c.Column.Name == "Statement");
                if (c.Bar is ShareKind kind && DiagramColors.ShareBars.TryGetValue(kind, out var colour))
                {
                    w.Prop("bar", Css(colour));
                    w.Prop("barEdge", Css(DiagramColors.ShareBarOutline(colour)));
                }
                w.EndObject();
            });
            w.Key("rows");
            w.BeginArray();
            for (var r = 0; r < statements.Count; r++)
            {
                var st = statements[r];
                w.BeginObject();
                if (!string.IsNullOrEmpty(st.StatementText)) { w.Key("sql"); WriteSql(w, st.StatementText); }
                w.Key("cells");
                w.BeginArray();
                for (var k = 0; k < columns.Count; k++) w.Value(CellText(columns[k].Column, cells[r][k]));
                w.EndArray();
                w.Key("bars");
                w.BeginArray();
                for (var k = 0; k < columns.Count; k++) w.Value(sums[k] > 0 ? Math.Max(0, Math.Min(100, (Number(cells[r][k]) ?? 0) / sums[k] * 100)) : 0, 2);
                w.EndArray();
                w.Array("tips", columns, c => { if (tips.Figure(st, c.Column.Name) is int tip) w.Value(tip); else w.Null(); });
                w.EndObject();
            }
            w.EndArray();
            w.EndObject();
        }

        #endregion

        #region Statement text and values

        // Lines of the statement in the grid's tooltip, then "..."
        private const int SqlTipLines = 75;

        private static void WriteSql(JsonWriter w, string text)
        {
            var sb = new StringBuilder(text.Length + 16);
            int column = 0, lines = 1;
            foreach (var ch in text)
            {
                if (ch == '\r') continue;
                if (ch == '\n')
                {
                    if (++lines > SqlTipLines) { sb.Append('\n').Append('…'); break; }
                    sb.Append(ch); column = 0; continue;
                }
                if (ch == '\t') { var spaces = 4 - column % 4; sb.Append(' ', spaces); column += spaces; continue; }
                sb.Append(ch); column++;
            }
            WriteColoured(w, sb.ToString());
        }

        // [text, start, length, kind, ...]
        private static void WriteColoured(JsonWriter w, string sql)
        {
            w.BeginArray();
            w.Value(sql);
            SqlSyntax.ScanSql(sql, (start, length, kind) =>
            {
                if (kind == TokenKind.Default) return;
                w.Value(start); w.Value(length); w.Value((int)kind);
            });
            w.EndArray();
        }

        private static double? Number(object cell) =>
            cell is IConvertible n && !(cell is string) && !(cell is bool) ? Convert.ToDouble(n, CultureInfo.InvariantCulture) : (double?)null;

        // As the application's grid writes it
        private static string CellText(StatementColumn column, object value)
        {
            var c = CultureInfo.InvariantCulture;
            switch (value)
            {
                case null: return "";
                case string s: return s;
                case bool b: return b ? "Yes" : "No";
            }
            var name = column.Name;
            if (name.EndsWith("Ms", StringComparison.Ordinal)) return Figures.Duration(Convert.ToDouble(value, c));
            if (name == "SubtreeCost") return Figures.Cost(Convert.ToDouble(value, c));
            if (value is long l) return l.ToString("#,0", c);
            return Convert.ToString(value, c);
        }

        #endregion

        #region Tooltips

        // One JSON per line in #tips, parsed only when shown; JsonWriter escapes line breaks, so splitting is safe
        // Not an array of strings: every quote would be escaped again (~1.5 MB)
        private sealed class TipList
        {
            private readonly JsonWriter _labels;
            private readonly StringBuilder _text = new StringBuilder(1 << 16);
            private int _count;

            public TipList(JsonWriter labels) { _labels = labels; }

            // Returns the tooltip's line number
            public int Add(DiagramNode n, Dictionary<PlanOperator, int> index)
            {
                return Add(w => WriteTooltip(w, n.Tooltip, n, index));
            }

            // Of a statement's figure (DiagramData.FigureTip), one for its header and its grid's cell; null for none
            public int? Figure(PlanStatement st, string column)
            {
                if (_figures.TryGetValue((st, column), out var line)) return line;
                var tip = DiagramData.FigureTip(column, st.Operators, st.Waits);
                return _figures[(st, column)] = tip == null ? (int?)null : Add(w => WriteTooltip(w, tip, null, null));
            }

            private readonly Dictionary<(PlanStatement, string), int?> _figures = new Dictionary<(PlanStatement, string), int?>();

            private int Add(Action<JsonWriter> write)
            {
                if (_count > 0) _text.Append('\n');
                write(new JsonWriter(_text, _labels));
                return _count++;
            }

            public StringBuilder Close() => _text;
        }

        // Repeating texts are labels: warnings alone were a third of all tooltips
        // A stub's operators are indices, the page writes their lines: stubs were half of all tooltips
        // n: null for a figure's
        private static void WriteTooltip(JsonWriter w, DiagramTooltip tip, DiagramNode n, Dictionary<PlanOperator, int> index)
        {
            var warnings = n?.Warnings;
            w.BeginObject();
            w.Prop("header", tip.Header);
            if (tip.Description != null) { w.Key("description"); w.Label(tip.Description); }
            w.Key("props");
            WritePairs(w, tip, tip.Props);
            w.Array("sections", tip.Sections, s =>
            {
                w.BeginObject();
                w.Prop("title", s.Title);
                if (s.Pairs != null) { w.Key("pairs"); WritePairs(w, tip, s.Pairs); }
                else if (n?.IsStub == true)
                {
                    w.Array("fold", n.Costliest, o => w.Value(index[o]));
                    w.Prop("more", n.FoldedCount - n.Costliest.Count);
                }
                else
                {
                    w.Prop("code", s.Code);
                    // As labels: only 4,500 of a large plan's 55,000 lines differ
                    w.Array("lines", s.Lines, l => { if (s.Code) w.Label(l, t => WriteColoured(t, l)); else w.Label(l); });
                }
                w.EndObject();
            });
            w.Prop("warningsAt", Math.Min(tip.WarningsAt, tip.Sections.Count));
            if (warnings != null && warnings.Count > 0)
            {
                // [label, count, start, length, ...]; the ranges are the marked figures
                w.Array("warnings", warnings.GroupBy(x => x, StringComparer.Ordinal), g =>
                {
                    w.BeginArray();
                    w.Label(g.Key);
                    w.Value(g.Count());
                    foreach (var f in tip.MarkedFigures(g.Key)) { w.Value(f.Key); w.Value(f.Value); }
                    w.EndArray();
                });
            }
            w.EndObject();
        }

        // A row: [label, value], + marked, + share, kind, percent
        private static void WritePairs(JsonWriter w, DiagramTooltip tip, IReadOnlyList<KeyValuePair<string, string>> pairs)
        {
            var table = pairs as TooltipPairs;
            w.BeginObject();
            w.Key("rows");
            w.BeginArray();
            for (var i = 0; i < pairs.Count; i++)
            {
                var p = pairs[i];
                w.BeginArray();
                w.Label(p.Key);
                var flag = Figures.Flag(p.Value);
                if (flag.HasValue) w.Value(flag.Value); else w.Value(p.Value ?? "");
                var marked = tip.Marked.Contains(p.Key) && !string.IsNullOrEmpty(p.Value);
                var share = default(KeyValuePair<double, ShareKind>);
                var shared = table != null && table.Shares.TryGetValue(i, out share);
                if (marked || shared) w.Value(marked ? 1 : 0);
                if (shared)
                {
                    w.Value(share.Key, 4);
                    w.Value(KindName(share.Value));
                    w.Value(share.Value == ShareKind.Memory ? "" : Figures.Percent(share.Key));
                }
                w.EndArray();
            }
            w.EndArray();
            if (table != null)
            {
                if (table.Breaks.Count > 0) w.Array("breaks", table.Breaks, w.Value);
                if (table.FocusFrom >= 0) { w.Prop("focusFrom", table.FocusFrom); w.Prop("focusTo", table.FocusTo); }
            }
            w.EndObject();
        }

        #endregion

        #region Helpers

        private static string KindName(ShareKind kind) => kind.ToString().ToLowerInvariant();

        private static string Css(Color c) => c.A == 255 ? "#" + (c.ToArgb() & 0xFFFFFF).ToString("x6") : "rgba(" + c.R + "," + c.G + "," + c.B + "," + (c.A / 255.0).ToString("0.###", CultureInfo.InvariantCulture) + ")";

        private static string DataUri(byte[] png) => "data:image/png;base64," + Convert.ToBase64String(png);

        #endregion
    }
}
