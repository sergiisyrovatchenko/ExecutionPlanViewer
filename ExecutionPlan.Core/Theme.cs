namespace ExecutionPlan.Core
{
    // Colours, fonts and sizes of the viewer in one place; only the Overview's start panel (OverviewPage's designer)
    // and what a single control draws (the compare tab's views, the deadlock graph) have their own. Colours 0xRRGGBB,
    // sizes in px (diagram, 96 dpi) or pt (controls), fonts by family name. Diagram sizes take part in the layout
    // (DiagramLayout measures with them)
    public static class Theme
    {
        #region The diagram

        // Fonts of the diagram
        public static readonly ThemeFont Font = F("Segoe UI"); // Node names, time lines, arrow labels, tooltips
        public static readonly ThemeFont HeaderFont = F("Consolas"); // The statement header above a diagram
        public static readonly ThemeSize NodeSize = Px(11); // Node names and the cost label
        public static readonly ThemeSize SmallSize = Px(10); // Time lines under a node and the row counts on the arrows
        public static readonly ThemeSize HeaderSize = Px(11);
        public static readonly ThemeSize StubSize = Px(16); // The ellipsis in the box of a folded subtree
        public static readonly ThemeSize TipSize = Px(11);
        public static readonly ThemeSize TipHeaderSize = Px(12);
        public static readonly ThemeNumber Semibold = N(600); // The cost label, a skewed row count, the fold glyph

        // The canvas and the nodes
        public static readonly ThemeColor Back = C(0xFFFFFF);
        public static readonly ThemeColor Text = C(0x000000); // Node names, time lines, tooltip values
        public static readonly ThemeColor Frame = C(0x99C2EE); // The frame of the selected operator (soft blue)
        public static readonly ThemeColor HeaderText = C(0x333333);
        public static readonly ThemeColor StatementText = C(0x1F4E9C);
        public static readonly ThemeColor MissingIndex = C(0x0A7A0A);
        public static readonly ThemeColor CostText = C(0x333333);
        public static readonly ThemeColor CpuText = C(0x1F4E9C);
        public static readonly ThemeColor Stub = C(0x7A8794); // The dashed box of a folded subtree
        public static readonly ThemeNumber NotRunOpacity = N(0.4); // An operator that never ran, with its arrow

        // The arrows and their labels
        public static readonly ThemeColor Arrow = C(0x8F8F8F);
        // Arrow with far more rows read than returned or an estimate off (PlanOperator.ArrowDivergence): warm for more, cool for fewer, darker the further off (x10, x100, x1000)
        public static readonly ThemeColor ArrowUnder1 = C(0xF7CB94); // More rows read than returned, or than estimated: x10, x100, x1000
        public static readonly ThemeColor ArrowUnder2 = C(0xF2A57E);
        public static readonly ThemeColor ArrowUnder3 = C(0xE58080);
        public static readonly ThemeColor ArrowOver1 = C(0xBFDAF0); // Fewer rows than estimated: x10, x100, x1000
        public static readonly ThemeColor ArrowOver2 = C(0x93BCE4);
        public static readonly ThemeColor ArrowOver3 = C(0x7592CC);
        public static readonly ThemeNumber ArrowEdgeShade = N(0.8); // A coloured arrow's 1 px border: its own colour, this much of its brightness
        public static readonly ThemeColor RowLabel = C(0x1A1A1A);
        public static readonly ThemeColor RowLabelHalo = C(0xFFFFFF);
        public static readonly ThemeColor RowLabelSub = C(0x5B6B7A); // The data size under an arrow
        public static readonly ThemeColor RowLabelSkew = C(0xB3261E); // Actual rows far from the estimate

        // The fold glyph
        public static readonly ThemeColor ToggleBorder = C(0x8A94A0);
        public static readonly ThemeColor ToggleBack = C(0xFFFFFF);
        public static readonly ThemeColor ToggleText = C(0x333333);
        public static readonly ThemeColor ToggleHoverBack = C(0xE8EEF6);
        public static readonly ThemeColor ToggleHoverBorder = C(0x1F4E9C);

        // The tooltip
        public static readonly ThemeColor TipBack = C(0xFFFFFF);
        public static readonly ThemeColor TipBorder = C(0x000000);
        public static readonly ThemeColor TipDesc = C(0x333333);
        public static readonly ThemeColor TipRule = C(0xB8B8B8);
        public static readonly ThemeColor TipKey = C(0x000000); // The labels of the tooltip's tables: the values' colour (a grey was hard to read)
        public static readonly ThemeColor TipWarn = C(0xC00000);
        public static readonly ThemeColor TipBullet = C(0x9A9A9A); // The bullet before a warning: there, not standing out
        // Value a warning rests on (PlanWarning.Evidence): name and value in red, in the tooltip and the Properties panel
        public static readonly ThemeColor TipMarkText = C(0xB3261E);
        // The scroll bar of a tooltip taller than the screen
        public static readonly ThemeSize TipBarWidth = Px(12);
        // Most the running text (expressions, columns, T-SQL) widens a tooltip: wrapped beyond, a statement's line cut with an ellipsis
        public static readonly ThemeSize TipTextWidth = Px(750);
        public static readonly ThemeColor TipBarTrack = C(0xF1F1F1);
        public static readonly ThemeColor TipBarThumb = C(0xC1C1C1);
        public static readonly ThemeColor TipBarThumbHot = C(0xA8A8A8);
        public static readonly ThemeColor TipBarThumbDrag = C(0x787878);

        // Navigator (corner button of the diagram): frame around what the window shows (no fill: the hotspots show through)
        public static readonly ThemeColor NavigatorFrame = C(0x3386E0);

        // A deadlock's graph: the arrow of a lock held, of one waited for, the victim
        public static readonly ThemeColor DeadlockHold = C(0x6B7785);
        public static readonly ThemeColor DeadlockWait = C(0xD9861A);
        public static readonly ThemeColor DeadlockVictim = C(0xC50F1F);

        #endregion

        #region Text, grids and panels

        // The application's text and its grids
        public static readonly ThemeFont UiFont = F("Segoe UI");
        public static readonly ThemeSize UiSize = Pt(9); // Grids, panels, menus, dialogs
        public static readonly ThemeColor MutedText = C(0x6E6E6E); // Secondary text: the connection dialog, the deadlock graph

        // Shares and figures by ShareKind: the bars of panels, grids and tooltips, the diagram's shades, the tiles
        public static readonly ThemeColor BarCost = C(0xF9E2BB); // The estimated costs: operator, subtree (amber)
        public static readonly ThemeColor BarDuration = C(0xF8C6C5); // Elapsed time (red)
        public static readonly ThemeColor BarCpu = C(0xC2DBF8); // CPU (blue)
        public static readonly ThemeColor BarReads = C(0xCFECC2); // Logical reads (green)
        public static readonly ThemeColor BarThread = C(0xC0ECE7); // A thread's part of the operator (teal)
        public static readonly ThemeColor BarCompile = C(0xB9E4F7); // Compile time (azure)
        public static readonly ThemeColor BarWait = C(0xDCCEF1); // Wait time (lavender)
        public static readonly ThemeColor BarMemory = C(0xEBCDEE); // Memory against the largest figure of the grant (soft purple)
        public static readonly ThemeColor BarStatistics = C(0xFBF0B0); // The Stats grid's modifications, the Reads grid's executions (pastel yellow)
        public static readonly ThemeColor HeavyOperatorsRest = C(0xE6E9ED); // The Heavy Operators tile of the operators left out (no kind's colour)
        public static readonly ThemeColor HeavyOperatorsShare = C(0x333333); // A Heavy Operators tile's share in its middle (80 % black: clear on the pale tiles and the deep)

        #endregion

        #region Code: statement text, XML, the query box

        public static readonly ThemeFont CodeFont = F("Consolas");
        public static readonly ThemeSize CodeSize = Pt(9.75); // The statement text, the missing index scripts
        public static readonly ThemeSize XmlSize = Pt(9.5); // The XML tree
        public static readonly ThemeSize QuerySize = Pt(10); // The query of a server plan tab (the Query panel)
        // The statement text painted for the selected operator
        public static readonly ThemeColor MarkText = C(0xFFF196); // What the selected operator's predicates name
        public static readonly ThemeColor MarkColumn = C(0xFFDAB9); // The columns a lookup fetches
        public static readonly ThemeColor MarkIndexHint = C(0xFFC8C8); // The index a table hint names
        public static readonly ThemeColor GridSelection = C(0xDCDCDC); // The selected row of every grid, focused or not (the browser page's too)
        public static readonly ThemeColor XmlSelection = C(0xCCE8FF);
        public static readonly ThemeColor XmlSelectionInactive = C(0xE6E6E6);
        // SSMS / Visual Studio light: keywords blue, strings dark red, comments green, functions magenta, variables purple, bracketed names black; XML tags dark red, attribute names red, values blue
        public static readonly ThemeColor SyntaxDefault = C(0x000000);
        public static readonly ThemeColor SyntaxKeyword = C(0x0000FF);
        public static readonly ThemeColor SyntaxString = C(0xA31515);
        public static readonly ThemeColor SyntaxComment = C(0x008000);
        public static readonly ThemeColor SyntaxNumber = C(0x000000);
        public static readonly ThemeColor SyntaxFunction = C(0xFF00FF);
        public static readonly ThemeColor SyntaxOperator = C(0x808080);
        public static readonly ThemeColor SyntaxVariable = C(0x800080);
        public static readonly ThemeColor SyntaxIdentifier = C(0x000000);
        public static readonly ThemeColor SyntaxXmlTag = C(0xA31515);
        public static readonly ThemeColor SyntaxXmlDelimiter = C(0x0000FF);
        public static readonly ThemeColor SyntaxXmlAttributeName = C(0xFF0000);
        public static readonly ThemeColor SyntaxXmlAttributeValue = C(0x0000FF);

        #endregion

        #region Helpers

        private static ThemeColor C(int rgb) => new ThemeColor(unchecked((int)0xFF000000) | rgb);
        private static ThemeSize Px(double px) => new ThemeSize(px, false);
        private static ThemeSize Pt(double pt) => new ThemeSize(pt, true);
        private static ThemeNumber N(double value) => new ThemeNumber(value);
        private static ThemeFont F(string name) => new ThemeFont(name);

        #endregion
    }

    // A colour, 0xAARRGGBB (what System.Drawing.Color.FromArgb takes)
    public sealed class ThemeColor
    {
        internal ThemeColor(int argb) { Argb = argb; }
        public int Argb { get; }
        public int Alpha => (Argb >> 24) & 0xFF;
        public int Rgb => Argb & 0xFFFFFF;
    }

    // A size: pixels (the diagram; 96 dpi) or points (the application's controls, which scale them)
    public sealed class ThemeSize
    {
        internal ThemeSize(double value, bool points) { Value = value; IsPoints = points; }
        public double Value { get; }
        public bool IsPoints { get; }
        public float Px => (float)(IsPoints ? Value * 96 / 72 : Value);
        public float Points => (float)(IsPoints ? Value : Value * 72 / 96);
    }

    // A plain number: a weight, an opacity
    public sealed class ThemeNumber
    {
        internal ThemeNumber(double value) { Value = value; }
        public double Value { get; }
    }

    // A font family
    public sealed class ThemeFont
    {
        internal ThemeFont(string name) { Name = name; }
        public string Name { get; }
    }
}
