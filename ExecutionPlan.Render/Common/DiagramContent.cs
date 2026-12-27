using ExecutionPlan.Core;
using ExecutionPlan.Core.Diagram;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace ExecutionPlan.Render
{
    // A block per statement: its header and its diagram built on a worker thread
    public sealed class DiagramContent
    {
        public const double Padding = 8, HeaderTop = 1, HeaderBottom = 7, HeaderLeft = 4, HeaderLine = 13, BlockGap = 10;
        public const double FigureLine = 18, FigureBelow = 6, FigureIcon = 16, FigureGap = 14, FigureIconGap = 6;

        public sealed class Block
        {
            public PlanStatement Statement;
            public StatementLayout Layout;

            // The first header line -> none in an estimated plan
            public IReadOnlyList<StatementFigure> Figures;
            public double FiguresHeight => Figures.Count > 0 ? FigureLine + FigureBelow : 0;

            // Under it: the statement text and the missing indexes
            public List<KeyValuePair<string, Color>> Header = new List<KeyValuePair<string, Color>>();

            public double HeaderWidth;
            public double Top, CanvasTop, Bottom;

            // NodeIds of the folded operators
            public HashSet<int> Collapsed = new HashSet<int>();

            // NodeIds hidden by "Compact plan"; none inside a folded subtree
            public HashSet<int> Hidden = new HashSet<int>();
        }

        public readonly List<Block> Blocks = new List<Block>();
        public double Width, Height;
        public bool IsActual;
        public string ArrowMode = DiagramArrowMode.ActualRows;

        private static string Collapse(string s) => Regex.Replace(s ?? "", @"\s+", " ").Trim();

        // Large statement starts folded, as after "Collapse all"
        public static DiagramContent Build(IEnumerable<PlanStatement> statements, DiagramTextMeasurer measurer, string arrowMode = null)
        {
            var c = new DiagramContent { ArrowMode = DiagramArrowMode.Normalize(arrowMode) };
            var list = statements as IReadOnlyList<PlanStatement> ?? new List<PlanStatement>(statements);
            var blocks = new Block[list.Count];
            Block Laid(PlanStatement st, DiagramTextMeasurer m)
            {
                var b = BlockOf(st, m);
                b.Layout = DiagramLayout.Layout(st, m, b.Collapsed, c.ArrowMode);
                return b;
            }
            foreach (var st in list) c.IsActual = st.Plan.IsActual; // Lazy: computed before the threads below need it
            var operators = 0;
            foreach (var st in list) operators += st.Operators.Count;
            if (list.Count < 2 || operators < ParallelFrom)
                for (var i = 0; i < list.Count; i++) blocks[i] = Laid(list[i], measurer);
            else
            {
                // Each thread has its own measurer
                using (var measurers = new ThreadLocal<DiagramTextMeasurer>(() => new DiagramTextMeasurer(), true))
                {
                    try { Parallel.For(0, list.Count, i => blocks[i] = Laid(list[i], measurers.Value)); }
                    finally { foreach (var m in measurers.Values) m.Dispose(); }
                }
            }
            c.Blocks.AddRange(blocks);
            c.Restack();
            return c;
        }

        // Operators in total with fewer the threads cost more than they save
        private const int ParallelFrom = 2000;

        // Block not laid out yet -> header and the first folds
        internal static Block BlockOf(PlanStatement st, DiagramTextMeasurer measurer)
        {
            var b = new Block { Statement = st };
            if (st.Operators.Count > DiagramLayout.AutoFoldOperators) b.Collapsed = DiagramLayout.JoinSkeleton(st);
            b.Figures = DiagramData.StatementFigures(st);
            var figures = HeaderLeft;
            foreach (var f in b.Figures) figures += (figures > HeaderLeft ? FigureGap : 0) + FigureIcon + FigureIconGap + measurer.Width(f.Text, DiagramFonts.Header);
            b.HeaderWidth = figures;
            // Statement on one line
            b.Header.Add(new KeyValuePair<string, Color>(Collapse(DiagramData.StatementLine(st.StatementText, 200)), DiagramColors.StatementText));
            foreach (var mi in st.MissingIndexes) b.Header.Add(new KeyValuePair<string, Color>(Collapse(mi.HeaderLine), DiagramColors.MissingIndex));
            for (var i = 0; i < b.Header.Count; i++)
                b.HeaderWidth = Math.Max(b.HeaderWidth, HeaderLeft + measurer.Width(b.Header[i].Key, DiagramFonts.Header));
            return b;
        }

        // Places the blocks one under another; after any layout change
        public void Restack()
        {
            double y = Padding, width = 0;
            foreach (var b in Blocks)
            {
                b.Top = y;
                b.CanvasTop = y + HeaderTop + b.FiguresHeight + b.Header.Count * (HeaderLine + 1) + HeaderBottom;
                b.Bottom = b.CanvasTop + b.Layout.Height;
                width = Math.Max(width, Math.Max(b.HeaderWidth, b.Layout.Width));
                y = b.Bottom + BlockGap;
            }
            Width = Padding + width + Padding;
            Height = Blocks.Count == 0 ? 0 : y - BlockGap + Padding;
        }

        // The caller restacks -> fold takes in the operators hidden on its arrow, so it unfolds whole
        public void Relayout(Block b, DiagramTextMeasurer measurer)
        {
            b.Layout = DiagramLayout.Layout(b.Statement, measurer, b.Collapsed, ArrowMode, b.Layout, b.Hidden);
            var passing = b.Layout.Arrows.Where(a => a.Hidden != null && a.Child.IsStub).ToList();
            if (passing.Count > 0)
            {
                foreach (var a in passing)
                {
                    b.Collapsed.Remove(a.Child.Operator.NodeId);
                    b.Collapsed.Add(a.Hidden[0].Operator.NodeId);
                }
                b.Layout = DiagramLayout.Layout(b.Statement, measurer, b.Collapsed, ArrowMode, b.Layout, b.Hidden);
            }
            if (b.Hidden.Count > 0) b.Hidden.IntersectWith(b.Layout.Arrows.Where(a => a.Hidden != null).SelectMany(a => a.Hidden).Select(n => n.Operator.NodeId));
        }
    }
}
