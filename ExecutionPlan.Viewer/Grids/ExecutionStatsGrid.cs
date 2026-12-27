using DevExpress.XtraGrid.Columns;
using ExecutionPlan.Core;
using ExecutionPlan.Core.Diagram;
using System;
using System.Collections.Generic;
using System.Linq;

namespace ExecutionPlan.Viewer
{
    // An execution stats tab's list (ExecutionStats): a row per procedure or per query_hash: when it ran and was
    // cached, executions, then elapsed time, CPU, logical reads and writes, each total, average, least, most and last (the figure's icon in the header)
    // Procedures have no Statement and no Plans column (nor in the Column Chooser), and their name's is "Procedure",
    // not "Object". A row selected: ItemSelected. Columns are the designer's, a row's values are Fields
    public partial class ExecutionStatsGrid : RowGridControl
    {
        // Figures of a row (ExecutionStats.Figures), each in five columns (writes in three: no least, no last), named "TotalElapsed" ... "MaxWrites", and their headers' icons
        private static readonly string[] FigureNames = { "Elapsed", "Cpu", "Reads", "Writes" };
        private static readonly string[] FigureIcons = { Icons.Duration, Icons.Cpu, Icons.Reads, Icons.Writes };
        private static readonly ShareKind[] FigureBars = { ShareKind.Duration, ShareKind.Cpu, ShareKind.Reads, ShareKind.Wait };
        private static readonly string[] Aggregates = { "Total", "Avg", "Min", "Max", "Last" };
        private static IEnumerable<string> AggregatesOf(string figure) => figure == "Writes" ? Aggregates.Where(a => a != "Min" && a != "Last") : Aggregates;

        // The values of a row, in the order of the cells of MakeRow; a column shows the one its FieldName names
        public static readonly IReadOnlyList<GridField> Fields = new[]
            {
                new GridField("Database", typeof(string)),
                new GridField("Name", typeof(string)),
                new GridField("Text", typeof(string)),
                new GridField("Plans", typeof(int)),
                new GridField("Executions", typeof(long)),
            }
            .Concat(FigureNames.SelectMany(figure => AggregatesOf(figure).Select(aggregate => new GridField(aggregate + figure, typeof(double)))))
            .Concat(new[]
            {
                new GridField("LastExecution", typeof(DateTime)),
                new GridField("Cached", typeof(DateTime)),
            })
            .ToList();

        private const int TextField = 2;

        private readonly RowGridEngine<ExecutionStats> _rows;
        private StatsKind? _kind; // Of the rows shown

        public ExecutionStatsGrid()
        {
            InitializeComponent();
            _rows = new RowGridEngine<ExecutionStats>(_grid, _view, MakeRow, ToolTipFor, field => field == TextField);
            _rows.BindColumns(Fields);
            // Executions against the list's largest in the cost's colour; a figure in its own (writes the waits'): the
            // total against the list's sum, the average against the largest, a lighter shade
            _rows.ShowBars(colExecutions, ShareKind.Cost, BarScale.OfLargest);
            for (var f = 0; f < FigureNames.Length; f++)
            {
                _rows.ShowBars(_view.Columns.ColumnByFieldName("Total" + FigureNames[f]), FigureBars[f], BarScale.OfSum);
                _rows.ShowBars(_view.Columns.ColumnByFieldName("Avg" + FigureNames[f]), FigureBars[f], BarScale.OfLargest, lighter: true);
            }
            _rows.Start();
            Attach(_rows);
            ShowDurations(colTotalElapsed, colAvgElapsed, colMinElapsed, colMaxElapsed, colLastElapsed, colTotalCpu, colAvgCpu, colMinCpu, colMaxCpu, colLastCpu);
            HeaderIcon(colLastExecution, Icons.LastRun); // As the order by it
            var figures = new HashSet<GridColumn>();
            for (var f = 0; f < FigureNames.Length; f++)
                foreach (var aggregate in AggregatesOf(FigureNames[f]))
                {
                    var column = _view.Columns.ColumnByFieldName(aggregate + FigureNames[f]);
                    HeaderIcon(column, FigureIcons[f]);
                    figures.Add(column);
                }
            // A figure of 0 is left empty (one rounded to 0 is shown); the cell keeps its number, to sort by
            _view.CustomColumnDisplayText += (s, e) => { if (e.Value is double value && value == 0 && figures.Contains(e.Column)) e.DisplayText = ""; };
        }

        // The current row changed to this one by user action
        public event Action<ExecutionStats> ItemSelected { add => _rows.ItemSelected += value; remove => _rows.ItemSelected -= value; }

        public ExecutionStats CurrentItem => _rows.CurrentItem;

        // Rows of a list in its order, procedures or statements; selected becomes current (none: none) without raising ItemSelected
        public void LoadStats(StatsKind kind, IReadOnlyList<ExecutionStats> rows, ExecutionStats selected = null)
        {
            var statements = kind == StatsKind.Statements;
            colName.Caption = statements ? "Object" : "Procedure";
            colText.OptionsColumn.ShowInCustomizationForm = colPlans.OptionsColumn.ShowInCustomizationForm = statements;
            if (!statements) colText.Visible = colPlans.Visible = false;
            else if (_kind != kind)
            {
                colPlans.VisibleIndex = colCached.VisibleIndex + 1;
                colText.VisibleIndex = colName.VisibleIndex + 1;
            }
            _kind = kind;
            _view.ClearSorting(); // The rows come in the order box's order
            _rows.SetPreparedRows(rows.Select(MakeRow).ToList());
            if (selected == null || !_rows.SelectItem(r => r == selected)) _rows.SelectNone();
        }

        // Row: database, name, statement on one line (its first 400 characters, as the Statements grid), plans, figures
        private static GridRow<ExecutionStats> MakeRow(ExecutionStats s) => new GridRow<ExecutionStats>
        {
            Item = s,
            Cells = new object[] { s.Database, s.Name, DiagramData.StatementLine(s.Text, 400), s.Plans, s.Executions }
                .Concat(s.Figures.SelectMany((f, i) => AggregatesOf(FigureNames[i]).Select(aggregate => Value(s, f, aggregate))))
                .Concat(new object[] { s.LastExecution, s.Cached })
                .ToArray()
        };

        private static object Value(ExecutionStats s, StatsFigure f, string aggregate) =>
            aggregate == "Total" ? f.Total : aggregate == "Avg" ? s.Avg(f) : aggregate == "Min" ? f.Min : aggregate == "Max" ? f.Max : f.Last;

        // The whole statement over the Statement column, coloured as in the text panel; a long text in full elsewhere
        private static string ToolTipFor(ExecutionStats s, int field, object value) =>
            field == TextField
                ? (string.IsNullOrEmpty(s.Text) ? null : SyntaxHighlighter.ToTooltipMarkup(s.Text.Trim()))
                : RowGridEngine<ExecutionStats>.LongText(value);
    }
}
