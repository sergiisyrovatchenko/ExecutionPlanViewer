using ExecutionPlan.Core;
using ExecutionPlan.Core.Diagram;
using ExecutionPlan.Render;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace ExecutionPlan.SSMS
{
    public sealed class StatementGrid : DataGridView
    {
        #region Fields

        private static readonly Font GridFont = Theme.UiFont.ToFont(Theme.UiSize);
        private static readonly Dictionary<ShareKind, (Brush Fill, Pen Outline)> BarPaint = DiagramColors.ShareBars.ToDictionary(
            kv => kv.Key, kv => ((Brush)new SolidBrush(kv.Value), new Pen(DiagramColors.ShareBarOutline(kv.Value))));

        // In the headers, as in the application
        private static readonly Dictionary<string, string> HeaderIcons = new Dictionary<string, string>
        {
            ["SubtreeCost"] = "Cost", ["CompileMs"] = "Compile", ["DurationMs"] = "Duration", ["CpuMs"] = "Cpu",
            ["WaitMs"] = "Waits", ["LogicalReads"] = "Reads", ["UdfMs"] = "Udf"
        };

        private static readonly IComparer<object> CellComparer = Comparer<object>.Create((a, b) =>
            a is IComparable ca && a.GetType() == b?.GetType() ? ca.CompareTo(b) : string.Compare(a?.ToString(), b?.ToString(), StringComparison.OrdinalIgnoreCase));

        private sealed class Row
        {
            public PlanStatement Statement;
            public object[] Cells;
            public double[] Shares;
        }

        private List<Row> _rows = new List<Row>();
        private int _sortColumn = -1;
        private bool _sortDescending;
        private bool _suppressSelection;

        private readonly HashSet<int> _durations = new HashSet<int>();
        private readonly Dictionary<int, ShareKind> _bars = new Dictionary<int, ShareKind>();
        private readonly int _statementColumn;

        private readonly Timer _tipTimer = new Timer { Interval = 500 }; // Before a text's tooltip
        private Point _tipCell;
        private DiagramTooltipWindow _tip;

        public event Action<PlanStatement> StatementSelected;

        #endregion

        #region Setup

        public StatementGrid()
        {
            Dock = DockStyle.Fill;
            VirtualMode = true;
            ReadOnly = true;
            AllowUserToAddRows = false;
            AllowUserToDeleteRows = false;
            AllowUserToResizeRows = false;
            RowHeadersVisible = false;
            SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            MultiSelect = false;
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
            BackgroundColor = SystemColors.Window;
            BorderStyle = BorderStyle.None;
            Font = GridFont;
            RowTemplate.Height = GridFont.Height + 3; // As in the application
            DefaultCellStyle.SelectionForeColor = Color.Black;
            DefaultCellStyle.SelectionBackColor = Color.Gainsboro;
            ShowCellToolTips = false;

            foreach (var (column, width, bar) in StatementGridColumns.All)
            {
                var type = column.Type;
                var col = type == typeof(bool) ? new DataGridViewCheckBoxColumn { ThreeState = true } : (DataGridViewColumn)new DataGridViewTextBoxColumn();
                col.Name = column.Name;
                col.HeaderText = column.Header;
                col.Width = width;
                col.ValueType = type;
                col.SortMode = DataGridViewColumnSortMode.Programmatic;
                if (type == typeof(long)) col.DefaultCellStyle.Format = "#,0";
                if (type != typeof(string) && type != typeof(bool)) col.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
                if (HeaderIcons.ContainsKey(column.Name)) col.HeaderCell.Style.Padding = new Padding(16, 0, 0, 0); // The icon's place
                var index = Columns.Add(col);
                if (column.Name.EndsWith("Ms", StringComparison.Ordinal)) _durations.Add(index);
                if (bar is ShareKind kind) _bars[index] = kind;
            }
            _statementColumn = Columns["Statement"].Index;

            _tipTimer.Tick += OnTipTimerTick;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _tipTimer.Dispose();
                _tip?.Dispose();
            }
            base.Dispose(disposing);
        }

        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public new DataGridViewColumnCollection Columns => base.Columns;

        #endregion

        #region Rows and sorting

        public void Load(PlanDocument plan)
        {
            _rows = (plan?.Statements ?? Enumerable.Empty<PlanStatement>())
                .Select(s => new Row { Statement = s, Cells = StatementGridColumns.All.Select(c => c.Column.Value(s)).ToArray(), Shares = new double[StatementGridColumns.All.Count] }).ToList();
            if (_rows.Count > 1)
                foreach (var bar in _bars.Keys)
                {
                    var whole = _rows.Sum(r => Number(r.Cells[bar]) ?? 0);
                    if (whole > 0)
                        foreach (var r in _rows) r.Shares[bar] = Math.Max(0, Math.Min(1, (Number(r.Cells[bar]) ?? 0) / whole));
                }
            SortRows();
            Reset(null);
            if (plan != null && plan.Statements.Count > 0) SelectStatement(plan.Statements[0]);
        }

        public bool SelectStatement(PlanStatement st)
        {
            var index = _rows.FindIndex(r => ReferenceEquals(r.Statement, st));
            if (index < 0) return false;
            _suppressSelection = true;
            try
            {
                CurrentCell = Rows[index].Cells[0];
                if (!Rows[index].Displayed) FirstDisplayedScrollingRowIndex = Math.Max(0, index - 3);
            }
            catch (InvalidOperationException)
            {
            }
            finally { _suppressSelection = false; }
            return true;
        }

        private PlanStatement CurrentStatement => RowAt(CurrentCellAddress.Y)?.Statement;

        private Row RowAt(int index) => index >= 0 && index < _rows.Count ? _rows[index] : null;

        private void Reset(Row select)
        {
            _suppressSelection = true;
            try
            {
                RowCount = 0;
                RowCount = _rows.Count;
                var index = select != null ? _rows.IndexOf(select) : -1;
                if (index >= 0) CurrentCell = Rows[index].Cells[0];
                else ClearSelection();
                Invalidate();
            }
            finally { _suppressSelection = false; }
        }

        private void SortRows()
        {
            var col = _sortColumn;
            if (col < 0) return;
            var nullsLast = _rows.OrderBy(r => r.Cells[col] == null);
            _rows = (_sortDescending ? nullsLast.ThenByDescending(r => r.Cells[col], CellComparer) : nullsLast.ThenBy(r => r.Cells[col], CellComparer)).ToList();
        }

        private static double? Number(object cell) =>
            cell is IConvertible n && !(cell is string) && !(cell is bool) ? Convert.ToDouble(n, CultureInfo.InvariantCulture) : (double?)null;

        #endregion

        #region Cells

        protected override void OnCellValueNeeded(DataGridViewCellValueEventArgs e)
        {
            base.OnCellValueNeeded(e);
            var r = RowAt(e.RowIndex);
            if (r != null && e.ColumnIndex >= 0 && e.ColumnIndex < r.Cells.Length) e.Value = r.Cells[e.ColumnIndex];
        }

        protected override void OnCellFormatting(DataGridViewCellFormattingEventArgs e)
        {
            base.OnCellFormatting(e);
            if (e.Value == null) return;
            if (_durations.Contains(e.ColumnIndex)) e.Value = Figures.Duration(Convert.ToDouble(e.Value, CultureInfo.InvariantCulture));
            else if (e.Value is double cost) e.Value = Figures.Cost(cost);
            else return;
            e.FormattingApplied = true;
        }

        protected override void OnCellPainting(DataGridViewCellPaintingEventArgs e)
        {
            base.OnCellPainting(e);
            if (e.Handled || e.ColumnIndex < 0) return;
            if (e.RowIndex < 0)
            {
                if (!HeaderIcons.TryGetValue(Columns[e.ColumnIndex].Name, out var icon)) return;
                e.Paint(e.ClipBounds, e.PaintParts);
                e.Graphics.DrawImage(SvgIcon.Picture(icon, 16), e.CellBounds.X + 4, e.CellBounds.Y + (e.CellBounds.Height - 16) / 2, 16, 16);
                e.Handled = true;
                return;
            }
            var r = RowAt(e.RowIndex);
            if (r == null || e.ColumnIndex >= r.Shares.Length || !_bars.TryGetValue(e.ColumnIndex, out var kind) || !BarPaint.TryGetValue(kind, out var paint)) return;
            var cell = new Rectangle(e.CellBounds.X, e.CellBounds.Y, e.CellBounds.Width - 1, e.CellBounds.Height - 1);
            var width = (int)Math.Round((cell.Width - 3) * r.Shares[e.ColumnIndex]);
            if (width <= 0) return;

            e.PaintBackground(e.ClipBounds, (e.State & DataGridViewElementStates.Selected) != 0);
            var bar = new Rectangle(cell.X + 1, cell.Y + 1, width, cell.Height - 3);
            e.Graphics.FillRectangle(paint.Fill, bar);
            e.Graphics.DrawRectangle(paint.Outline, bar);
            e.PaintContent(e.ClipBounds);
            e.Handled = true;
        }

        #endregion

        #region Header clicks and selection

        protected override void OnColumnHeaderMouseClick(DataGridViewCellMouseEventArgs e)
        {
            base.OnColumnHeaderMouseClick(e);
            if (e.Button != MouseButtons.Left || e.ColumnIndex < 0) return;
            var current = CurrentStatement;
            if (_sortColumn == e.ColumnIndex) _sortDescending = !_sortDescending;
            else
            {
                _sortColumn = e.ColumnIndex;
                _sortDescending = Columns[e.ColumnIndex].ValueType != typeof(string);
            }
            SortRows();
            Reset(current != null ? _rows.FirstOrDefault(r => ReferenceEquals(r.Statement, current)) : null);
        }

        protected override void OnSelectionChanged(EventArgs e)
        {
            base.OnSelectionChanged(e);
            if (_suppressSelection) return;
            var st = CurrentStatement;
            if (st != null) StatementSelected?.Invoke(st);
        }

        #endregion

        #region Tooltip

        // A figure's at once, a text cut in its cell after a moment
        protected override void OnCellMouseEnter(DataGridViewCellEventArgs e)
        {
            base.OnCellMouseEnter(e);
            _tipTimer.Stop();
            var st = e.ColumnIndex >= 0 ? RowAt(e.RowIndex)?.Statement : null;
            var figures = st == null ? null : DiagramData.FigureTip(Columns[e.ColumnIndex].Name, st.Operators, st.Waits);
            if (figures != null) { Tip.ShowContent(figures, CellOnScreen(e.ColumnIndex, e.RowIndex), MousePosition, this); return; }
            HideTip();
            if (st == null) return;
            _tipCell = new Point(e.ColumnIndex, e.RowIndex);
            _tipTimer.Start();
        }

        protected override void OnCellMouseLeave(DataGridViewCellEventArgs e)
        {
            base.OnCellMouseLeave(e);
            LeaveTip();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            LeaveTip();
        }

        protected override void OnScroll(ScrollEventArgs e)
        {
            base.OnScroll(e);
            HideTip();
        }

        private void OnTipTimerTick(object sender, EventArgs e)
        {
            _tipTimer.Stop();
            var r = RowAt(_tipCell.Y);
            if (r == null) return;
            var statement = _tipCell.X == _statementColumn;
            var text = statement ? r.Statement.StatementText : r.Cells[_tipCell.X] is string s && s.Length > 40 ? s : null;
            if (!string.IsNullOrEmpty(text)) Tip.ShowText(text, statement, CellOnScreen(_tipCell.X, _tipCell.Y), MousePosition, this);
        }

        private Rectangle CellOnScreen(int column, int row) => RectangleToScreen(GetCellDisplayRectangle(column, row, true));

        // The plan's tooltip window, beside the cell; stays while the pointer is over either
        private DiagramTooltipWindow Tip
        {
            get
            {
                if (_tip == null || _tip.IsDisposed) // Disposed with its owner
                {
                    _tip = new DiagramTooltipWindow();
                    _tip.ClickedInside += HideTip;
                    _tip.MouseLeft += LeaveTip;
                }
                return _tip;
            }
        }

        // Another cell shows its own or hides it (OnCellMouseEnter)
        private void LeaveTip()
        {
            _tipTimer.Stop();
            if (_tip == null || _tip.Bounds.Contains(MousePosition)) return;
            var at = PointToClient(MousePosition);
            if (!ClientRectangle.Contains(at) || HitTest(at.X, at.Y).Type != DataGridViewHitTestType.Cell) HideTip();
        }

        private void HideTip()
        {
            _tipTimer.Stop();
            if (_tip?.Visible == true) _tip.Hide();
        }

        #endregion
    }
}
