using ExecutionPlan.Core;
using ExecutionPlan.Render;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using System.Windows.Forms.VisualStyles;

namespace ExecutionPlan.Viewer
{
    // Plan XML as one collapsible, coloured tree, each line owner-drawn, children made lazily. Opens DefaultLevels deep; a double-click or * unfolds a branch, Ctrl+C copies the element with its children
    public sealed partial class XmlTreePanel : UserControl
    {
        #region Fields and setup

        // Levels open by default (ShowPlanXML / BatchSequence / Batch / Statements / Stmt* / QueryPlan): every statement and its plan node in view
        private const int DefaultLevels = 6;
        // More statements than this stay closed, a level less: thousands of them opened took seconds
        private const int OpenStatementsMax = 200;
        private int _levels = DefaultLevels;
        private static readonly Color SelectionBack = Theme.XmlSelection.ToColor();
        private static readonly Color SelectionBackInactive = Theme.XmlSelectionInactive.ToColor();

        private XmlTree _root;
        // QueryPlan elements in document order by PlanStatement.Index, for navigation by position; the Dispatcher of a statement without one
        private List<XmlTree.Element> _statements = new List<XmlTree.Element>();
        // Tree's font as DrawTokens selects it into the device context: made again when it changes (another DPI), freed with the panel
        private IntPtr _gdiFont;
        // Many nodes are being folded or unfolded (Fold): the extent is measured once at the end, not on every node
        private bool _folding;
        // The tree is as LoadXml left it (_levels open, nothing else) but for the branch the last selection opened: the next
        // one folds back that alone, not every statement
        private bool _atDefaultLevels;
        private TreeNode _openedBranch;

        public XmlTreePanel()
        {
            InitializeComponent();
            _tree.Font = Theme.CodeFont.ToFont(Theme.XmlSize);
            _gdiFont = _tree.Font.ToHfont();
            _tree.FontChanged += (s, e) => { DeleteObject(_gdiFont); _gdiFont = _tree.Font.ToHfont(); };
            Disposed += (s, e) => DeleteObject(_gdiFont);
            // Horizontal extent follows whatever is on screen: expand / collapse, vertical scrolling, resizing
            _tree.ViewChanged += UpdateHorizontalExtent;
            _tree.HorizontalWheel += delta => { if (_hbar.Visible) _hbar.Value = Math.Max(_hbar.Minimum, Math.Min(_hbar.Maximum - _hbar.LargeChange + 1, _hbar.Value - Math.Sign(delta) * 3 * _hbar.SmallChange)); };
        }

        #endregion

        #region Designer events

        private void OnTreeBeforeExpand(object sender, TreeViewCancelEventArgs e) => Materialize(e.Node);
        private void OnTreeExtentChanged(object sender, EventArgs e) => UpdateHorizontalExtent();
        private void OnTreeExpandedOrCollapsed(object sender, TreeViewEventArgs e)
        {
            if (_folding) return;
            _atDefaultLevels = false; // The user opened or closed a node
            UpdateHorizontalExtent();
        }
        private void OnHorizontalScroll(object sender, EventArgs e) { _tree.HorizontalOffset = HorizontalOffset; _tree.Invalidate(); }

        private void OnTreeKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Multiply && _tree.SelectedNode != null) { ExpandBranch(_tree.SelectedNode); e.Handled = true; }
            if (e.Control && e.KeyCode == Keys.C) { CopySelected(); e.Handled = true; }
        }

        // A double-click toggles the whole branch, not just one level
        private void OnTreeNodeDoubleClick(object sender, TreeNodeMouseClickEventArgs e)
        {
            if (e.Node.IsExpanded && e.Node.Nodes.Count > 0) return;
            ExpandBranch(e.Node);
        }

        #endregion

        #region Horizontal scrolling (ours, see WideTreeView)

        private int HorizontalOffset => _hbar.Visible ? _hbar.Value : 0;

        // Measures the rows on screen and sizes the bar to the widest; hides the bar when everything fits
        private void UpdateHorizontalExtent()
        {
            if (!_tree.IsHandleCreated || _tree.Nodes.Count == 0) { HideBar(); return; }
            var widest = 0;
            var node = _tree.TopNode;
            for (var i = 0; node != null && i <= _tree.VisibleCount + 1; i++, node = node.NextVisibleNode)
            {
                if (node.Tag != null)
                {
                    var w = node.Bounds.Left + TextRenderer.MeasureText(node.Text, _tree.Font, new Size(int.MaxValue, _tree.ItemHeight), MeasureFlags).Width + 12;
                    if (w > widest) widest = w;
                }
            }
            var client = _tree.ClientSize.Width;
            if (widest <= client) { HideBar(); return; }
            _hbar.Maximum = widest;
            _hbar.LargeChange = Math.Max(1, client);
            if (_hbar.Value > _hbar.Maximum - _hbar.LargeChange + 1) _hbar.Value = Math.Max(0, _hbar.Maximum - _hbar.LargeChange + 1);
            if (!_hbar.Visible) { _hbar.Visible = true; _tree.HorizontalOffset = HorizontalOffset; _tree.Invalidate(); }
        }

        private void HideBar()
        {
            if (!_hbar.Visible) return;
            _hbar.Visible = false;
            _hbar.Value = 0;
            _tree.HorizontalOffset = 0;
            _tree.Invalidate();
        }

        private const TextFormatFlags MeasureFlags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine;
        // TextRenderer ignores the Graphics clip unless told to keep it (PreserveGraphicsClipping): a token partly out of the row must be cut at its edge
        private const TextFormatFlags DrawFlags = MeasureFlags | TextFormatFlags.PreserveGraphicsClipping;

        #endregion

        #region Loading

        // State set on a TreeView without a handle is lost when the handle is created (WinForms re-realizes the nodes): it gets one before any node is touched
        private void EnsureHandle()
        {
            if (!_tree.IsHandleCreated) { var h = _tree.Handle; GC.KeepAlive(h); }
        }

        private static bool IsPlanless(XmlTree.Element dispatcher) =>
            dispatcher.Parent.Value.Attribute("StatementId") != null && dispatcher.Parent.Value.Elements().All(e => e.LocalName != "QueryPlan");

        // Shows an already parsed element tree; nothing is copied or re-parsed
        public void LoadXml(XmlTree root)
        {
            EnsureHandle();
            _root = root;
            // In the parser's order: a statement without a QueryPlan comes at its end tag
            _statements = root == null ? new List<XmlTree.Element>() : root.Root.Descendants("QueryPlan")
                .Concat(root.Root.Descendants("Dispatcher").Where(IsPlanless))
                .OrderBy(e => e.LocalName == "Dispatcher" ? e.Parent.Value.SubtreeEnd - 1 : e.Index).ToList();
            _levels = _statements.Count > OpenStatementsMax ? DefaultLevels - 1 : DefaultLevels;
            _openedBranch = null;
            Fold(() =>
            {
                _tree.Nodes.Clear();
                if (root == null) return;
                var rootNode = MakeNode(root.Root);
                _tree.Nodes.Add(rootNode);
                ApplyLevel(rootNode, 1, _levels);
                _tree.SelectedNode = rootNode;
            });
            _atDefaultLevels = root != null;
            UpdateHorizontalExtent();
        }

        // Folds or unfolds many nodes at once: one repaint at the end and no measuring on the way (each node opened
        // measured every row on screen: an operator's 540 properties took 470 ms); the caller measures once after
        private void Fold(Action change)
        {
            _tree.BeginUpdate();
            _folding = true;
            try { change(); }
            finally
            {
                _folding = false;
                _tree.EndUpdate();
            }
        }

        #endregion

        #region Drawing

        // Draws a whole row (OwnerDrawAll), lines, +/- glyph and text, shifted left by the horizontal offset, so the
        // tree scrolls as one. Native geometry is kept: the glyph where the native hit test expects it (WideTreeView),
        // the text at the label's left edge
        private void OnDrawNode(object sender, DrawTreeNodeEventArgs e)
        {
            var row = e.Bounds; // The whole row, client width
            // The native tree also asks for rows it only measures: opening an operator's 450 nodes, 400 calls came with
            // an empty row and 380 below the client area, 50 were on screen
            if (row.Height <= 0 || row.Width <= 0 || row.Bottom <= 0 || row.Top >= _tree.ClientSize.Height) return;
            var g = e.Graphics;
            var node = e.Node;
            var offset = HorizontalOffset;
            var labelLeft = node.Bounds.Left - offset; // The native label rectangle: its width is from at most 260 characters, so only its left edge is used
            var selected = (e.State & TreeNodeStates.Selected) != 0;
            var focused = (e.State & TreeNodeStates.Focused) != 0 || _tree.Focused;

            var clip = g.Clip;
            g.SetClip(row);
            using (var back = new SolidBrush(_tree.BackColor)) g.FillRectangle(back, row);

            // Tree lines: one vertical line per ancestor that has a following sibling, then the node's own elbow
            var indent = _tree.Indent;
            var midY = row.Top + row.Height / 2;
            var cx = GlyphCenterX(node.Level) - offset;
            using (var pen = new Pen(SystemColors.GrayText) { DashStyle = DashStyle.Dot })
            {
                for (var a = node.Parent; a != null; a = a.Parent)
                    if (a.NextNode != null)
                    {
                        var ax = GlyphCenterX(a.Level) - offset;
                        g.DrawLine(pen, ax, row.Top, ax, row.Bottom);
                    }
                var top = node.Parent != null || node.PrevNode != null ? row.Top : midY;
                var bottom = node.NextNode != null ? row.Bottom : midY;
                g.DrawLine(pen, cx, top, cx, bottom);
                g.DrawLine(pen, cx, midY, labelLeft - 1, midY);
            }
            if (node.Nodes.Count > 0) DrawGlyph(g, cx, midY, node.IsExpanded);

            var start = labelLeft + 1;
            if (node.Tag == null) // The "..." placeholder of a branch not materialized yet
            {
                TextRenderer.DrawText(g, node.Text, _tree.Font, new Rectangle(start, row.Top, row.Right - start, row.Height), SystemColors.GrayText, DrawFlags);
                g.Clip = clip;
                return;
            }

            var textRect = Rectangle.Empty;
            if (selected)
            {
                textRect = new Rectangle(start - 1, row.Top, TextRenderer.MeasureText(node.Text, _tree.Font, new Size(int.MaxValue, row.Height), MeasureFlags).Width + 4, row.Height);
                using (var back = new SolidBrush(focused ? SelectionBack : SelectionBackInactive)) g.FillRectangle(back, textRect);
            }
            DrawTokens(g, node.Text, start, row);

            if (selected && focused)
                ControlPaint.DrawFocusRectangle(g, Rectangle.Intersect(textRect, row));
            g.Clip = clip;
        }

        // Line's tokens in their colours from x on, through one device context: TextRenderer took and returned it (with
        // the clip) for every token, two milliseconds a row (48 rows, 700 tokens: 49 ms; this way 5 ms). Tokens out to
        // the left are only measured; drawing stops at the row's right edge
        private void DrawTokens(Graphics g, string text, int x, Rectangle row)
        {
            var dc = g.GetHdc();
            var saved = SaveDC(dc);
            try
            {
                IntersectClipRect(dc, row.Left, row.Top, row.Right, row.Bottom);
                SelectObject(dc, _gdiFont);
                SetBkMode(dc, TRANSPARENT);
                foreach (var token in SyntaxHighlighter.TokenizeXml(text))
                {
                    GetTextExtentPoint32W(dc, token.Text, token.Text.Length, out var size);
                    if (x + size.Width >= row.Left)
                    {
                        SetTextColor(dc, ColorTranslator.ToWin32(token.Color));
                        TextOutW(dc, x, row.Top + (row.Height - size.Height) / 2, token.Text, token.Text.Length);
                    }
                    x += size.Width;
                    if (x > row.Right) break;
                }
            }
            finally
            {
                RestoreDC(dc, saved);
                g.ReleaseHdc(dc);
            }
        }

        private const int TRANSPARENT = 1;
        [DllImport("gdi32.dll")] private static extern int SaveDC(IntPtr dc);
        [DllImport("gdi32.dll")] private static extern bool RestoreDC(IntPtr dc, int saved);
        [DllImport("gdi32.dll")] private static extern int IntersectClipRect(IntPtr dc, int left, int top, int right, int bottom);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] private static extern int SetBkMode(IntPtr dc, int mode);
        [DllImport("gdi32.dll")] private static extern int SetTextColor(IntPtr dc, int colour);
        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] private static extern bool GetTextExtentPoint32W(IntPtr dc, string text, int length, out Size size);
        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] private static extern bool TextOutW(IntPtr dc, int x, int y, string text, int length);

        // Centre of the +/- glyph column at level in the unscrolled layout (root lines are shown: level 0 has its own)
        private int GlyphCenterX(int level) => level * _tree.Indent + _tree.Indent / 2;

        private static VisualStyleRenderer _glyphOpened, _glyphClosed;

        // The themed +/- glyph (the same part the native tree view draws), a classic box when there is no theme
        private static void DrawGlyph(Graphics g, int cx, int cy, bool expanded)
        {
            if (VisualStyleRenderer.IsSupported)
            {
                try
                {
                    var renderer = expanded
                        ? (_glyphOpened ?? (_glyphOpened = new VisualStyleRenderer(VisualStyleElement.TreeView.Glyph.Opened)))
                        : (_glyphClosed ?? (_glyphClosed = new VisualStyleRenderer(VisualStyleElement.TreeView.Glyph.Closed)));
                    var size = renderer.GetPartSize(g, ThemeSizeType.True);
                    if (size.Width > 0 && size.Height > 0)
                    {
                        renderer.DrawBackground(g, new Rectangle(cx - size.Width / 2, cy - size.Height / 2, size.Width, size.Height));
                        return;
                    }
                }
                catch (ArgumentException) { } // The theme has no such part: classic box below
            }
            var box = new Rectangle(cx - 4, cy - 4, 8, 8);
            g.FillRectangle(SystemBrushes.Window, box);
            g.DrawRectangle(SystemPens.GrayText, box);
            g.DrawLine(SystemPens.WindowText, box.Left + 2, cy, box.Right - 2, cy);
            if (!expanded) g.DrawLine(SystemPens.WindowText, cx, box.Top + 2, cx, box.Bottom - 2);
        }

        #endregion

        #region Tree building (lazy)

        private static TreeNode MakeNode(XmlTree.Element el)
        {
            var node = new TreeNode(Describe(el)) { Tag = el };
            if (el.HasElements) node.Nodes.Add(new TreeNode("...") { Tag = null }); // Placeholder, replaced on expand
            return node;
        }

        private static bool IsPlaceholder(TreeNode n) => n.Nodes.Count == 1 && n.Nodes[0].Tag == null && n.Nodes[0].Text == @"...";

        private static void Materialize(TreeNode n)
        {
            if (!IsPlaceholder(n)) return;
            var el = (XmlTree.Element)n.Tag;
            n.Nodes.Clear();
            foreach (var child in el.Elements()) n.Nodes.Add(MakeNode(child));
        }

        // Element's line, complete: every attribute with its whole value, the whole text of a leaf (this tab is the
        // plan one to one). Line breaks become spaces, as a node is one line; namespace declarations are left out, they say nothing of the plan
        private static string Describe(XmlTree.Element el)
        {
            var sb = new StringBuilder();
            sb.Append('<').Append(el.LocalName);
            for (var i = 0; i < el.AttributeCount; i++)
            {
                if (el.IsNamespaceDeclaration(i)) continue;
                sb.Append(' ').Append(el.AttributeLocalName(i)).Append("=\"").Append(OneLine(el.AttributeValue(i))).Append('"');
            }
            var hasText = !el.HasElements && !string.IsNullOrWhiteSpace(el.Text);
            if (!el.HasElements && !hasText)
            {
                sb.Append("/>");
                return sb.ToString();
            }
            sb.Append('>');
            if (hasText) sb.Append(OneLine(el.Text.Trim())).Append("</").Append(el.LocalName).Append('>');
            return sb.ToString();
        }

        private static string OneLine(string value) =>
            value.IndexOf('\n') < 0 && value.IndexOf('\r') < 0 ? value : value.Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ');

        #endregion

        #region Selection

        // True when a document is loaded
        public bool HasDocument => _root != null;

        // The element of the selected tree node (null for none or the placeholder)
        public XmlTree.Element? SelectedElement => _tree.SelectedNode?.Tag as XmlTree.Element?;

        // Navigates by position, as the model may have been parsed without the document: the statement with the
        // PlanStatement.Index, in it the RelOp with nodeId, or its Stmt* element when null
        public bool SelectPlanNode(int statementIndex, int? nodeId)
        {
            if (_root == null || statementIndex < 0 || statementIndex >= _statements.Count) return false;
            var qp = _statements[statementIndex];
            var target = qp;
            if (nodeId.HasValue)
            {
                var id = nodeId.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
                foreach (var relOp in qp.Descendants("RelOp"))
                    if (relOp.Attribute("NodeId") == id) { target = relOp; break; }
            }
            else
            {
                for (var a = qp.Parent; a != null; a = a.Value.Parent)
                    if (a.Value.Attribute("StatementId") != null) { target = a.Value; break; }
            }
            return SelectElement(target);
        }

        // Shows one element (a statement's Stmt*, an operator's RelOp): the tree goes back to its default levels, the
        // path is opened, the element selected and unfolded except nested RelOps, so it shows all of its own properties
        // and nothing of other operators. False when it is not in the tree
        public bool SelectElement(XmlTree.Element el)
        {
            if (_root == null || !ReferenceEquals(el.Tree, _root) || _tree.Nodes.Count == 0) return false;
            EnsureHandle();
            var chain = new List<XmlTree.Element>();
            for (XmlTree.Element? e = el; e != null; e = e.Value.Parent) chain.Add(e.Value);
            chain.Reverse();

            var node = _tree.Nodes[0];
            var found = true;
            Fold(() =>
            {
                if (!_atDefaultLevels) ApplyLevel(node, 1, _levels); // The user opened or closed nodes
                else if (_openedBranch != null) ApplyLevel(_openedBranch, _openedBranch.Level + 1, _levels);
                _atDefaultLevels = true;
                _openedBranch = null;
                for (var i = 1; i < chain.Count && found; i++)
                {
                    Materialize(node);
                    node.Expand();
                    TreeNode next = null;
                    foreach (TreeNode c in node.Nodes)
                        if (c.Tag is XmlTree.Element t && t == chain[i]) { next = c; break; }
                    if (next == null) found = false;
                    else node = next;
                    if (node.Level < _levels) _openedBranch = node; // From here down the default is closed
                }
                if (found) ExpandOwn(node);
            });
            if (!found) return false;

            _tree.SelectedNode = node;
            node.EnsureVisible();
            UpdateHorizontalExtent();
            if (_hbar.Visible) _hbar.Value = 0; // The selected line starts at its indent, in view
            return true;
        }

        // Unfolds an element and everything inside it, but leaves nested RelOp elements (the operators below it) closed
        private static void ExpandOwn(TreeNode n)
        {
            Materialize(n);
            if (n.Nodes.Count == 0) return;
            n.Expand();
            foreach (TreeNode c in n.Nodes)
                if (c.Tag is XmlTree.Element child && child.LocalName != "RelOp") ExpandOwn(c);
        }

        #endregion

        #region Expand / collapse

        private void ExpandBranch(TreeNode n)
        {
            if (n == null || n.Tag == null) return;
            _atDefaultLevels = false;
            Fold(() => ExpandBranchCore(n));
            UpdateHorizontalExtent();
        }

        // Nodes a branch opens at most: the root of a 24 MB plan opened whole was 194,000 nodes, 79 s and 275 MB
        private const int BranchNodesMax = 10000;

        // Level by level, not recursive: a branch of a plan a thousand operators deep is twice as many elements deep.
        // What stays closed past BranchNodesMax is the deepest part, a double-click away
        private static void ExpandBranchCore(TreeNode n)
        {
            var pending = new Queue<TreeNode>();
            pending.Enqueue(n);
            var opened = 0;
            while (pending.Count > 0)
            {
                var node = pending.Dequeue();
                if (!(node.Tag is XmlTree.Element el) || !el.HasElements) continue;
                opened += IsPlaceholder(node) ? el.Elements().Count() : node.Nodes.Count;
                if (opened > BranchNodesMax && node != n) break;
                Materialize(node);
                node.Expand();
                foreach (TreeNode c in node.Nodes) pending.Enqueue(c);
            }
        }

        // Shows exactly that many levels: root is level 1
        private static void ApplyLevel(TreeNode n, int level, int levels)
        {
            if (level < levels)
            {
                Materialize(n);
                if (n.Nodes.Count > 0) n.Expand();
                foreach (TreeNode c in n.Nodes) ApplyLevel(c, level + 1, levels);
            }
            else
            {
                n.Collapse();
            }
        }

        #endregion

        #region Clipboard

        private void CopySelected()
        {
            if (!(_tree.SelectedNode?.Tag is XmlTree.Element el)) return;
            try { Clipboard.SetText(el.ToXml()); }
            catch (System.Runtime.InteropServices.ExternalException) { }
        }

        #endregion
    }

    // The native tree measures a label from at most 260 characters, so its scroll bar never reaches the end of a long
    // StatementText. It is switched off (TVS_NOHSCROLL) and the panel scrolls the rows itself (bar below, Shift + wheel)
    // Every row is drawn in full shifted by HorizontalOffset; mouse messages are shifted back, so the native hit test
    // sees its unscrolled layout
    public sealed class WideTreeView : TreeView
    {
        private const int TVS_NOHSCROLL = 0x8000, WM_VSCROLL = 0x0115, WM_MOUSEWHEEL = 0x020A, WM_KEYDOWN = 0x0100, MK_SHIFT = 0x0004;
        private const int WM_MOUSEMOVE = 0x0200, WM_RBUTTONDBLCLK = 0x0206; // WM_MOUSEMOVE .. WM_RBUTTONDBLCLK: every button message carries client x, y in lParam
        public event Action ViewChanged;
        public event Action<int> HorizontalWheel;
        // How far the rows are scrolled to the left, in pixels (0 when the bar is hidden)
        public int HorizontalOffset;

        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.Style |= TVS_NOHSCROLL; return cp; }
        }

        // The native tree paints straight to the screen, and every horizontal step repaints it all: the text flickered.
        // TVS_EX_DOUBLEBUFFER makes it paint into a buffer
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            NativeControl.Send(this, TVM_SETEXTENDEDSTYLE, (IntPtr)TVS_EX_DOUBLEBUFFER, (IntPtr)TVS_EX_DOUBLEBUFFER);
        }

        private const int TVM_SETEXTENDEDSTYLE = 0x1100 + 44, TVS_EX_DOUBLEBUFFER = 0x0004;

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_MOUSEWHEEL && (unchecked((int)(long)m.WParam) & MK_SHIFT) != 0)
            {
                HorizontalWheel?.Invoke(unchecked((short)(((long)m.WParam >> 16) & 0xFFFF)));
                return; // Shift + wheel: horizontal, ours
            }
            if (m.Msg >= WM_MOUSEMOVE && m.Msg <= WM_RBUTTONDBLCLK && HorizontalOffset != 0)
            {
                var x = Math.Min(short.MaxValue, unchecked((short)(long)m.LParam) + HorizontalOffset);
                var y = unchecked((short)((long)m.LParam >> 16));
                m.LParam = (IntPtr)((y << 16) | (x & 0xFFFF));
            }
            base.WndProc(ref m);
            if (m.Msg == WM_VSCROLL || m.Msg == WM_MOUSEWHEEL || m.Msg == WM_KEYDOWN) ViewChanged?.Invoke();
        }
    }
}
