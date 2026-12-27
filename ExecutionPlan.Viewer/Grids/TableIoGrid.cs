using ExecutionPlan.Core;
using System;
using System.Collections.Generic;
using System.Linq;

namespace ExecutionPlan.Viewer
{
    // "Reads" grid: a row per operator, index or table (Grouping) with rows read and written and the reads
    // (TableAccess), the biggest readers first; zero physical, read-ahead, LOB reads and lookups show empty. Lookups
    // are the executions of the Key / RID Lookups, not their count
    // Residual I/O (rows read far beyond those returned) fills those two cells soft red, operators' warnings the
    // Operator cell (GridRow.Warned). Bars: reads and executions, the share of the statement's
    // An estimated plan shows estimated rows, rows read, rows written and executions (reads are unknown), captioned
    // "Est. rows". Columns are the designer's, a row's values are Fields
    public partial class TableIoGrid : RowGridControl, IStatementGrid
    {
        // The values of a row, in the order of the cells of MakeRow; a column shows the one its FieldName names
        public static readonly IReadOnlyList<GridField> Fields = new[]
        {
            new GridField("Database", typeof(string)),
            new GridField("Schema", typeof(string)),
            new GridField("Object", typeof(string)),
            new GridField("Index", typeof(string)),
            new GridField("Operator", typeof(string)),
            new GridField("ActualRows", typeof(double)),
            new GridField("RowsRead", typeof(double)),
            new GridField("RowsWritten", typeof(double)),
            new GridField("Executions", typeof(double)),
            new GridField("LogicalReads", typeof(long)),
            new GridField("PhysicalReads", typeof(long)),
            new GridField("ReadAheads", typeof(long)),
            new GridField("LobReads", typeof(long)),
            new GridField("Lookups", typeof(double)),
        };

        private readonly RowGridEngine<TableAccess> _rows;

        public TableIoGrid()
        {
            InitializeComponent();
            _rows = new RowGridEngine<TableAccess>(_grid, _view, MakeRow, ToolTipFor);
            _rows.BindColumns(Fields);
            _rows.ShowBars(colLogicalReads, ShareKind.Reads, BarScale.OfSum);
            _rows.ShowBars(colExecutions, ShareKind.Statistics, BarScale.OfSum);
            HeaderIcon(colLogicalReads, Icons.Reads);
            _rows.Start();
            Attach(_rows);
        }

        // The current row changed to this table by user action
        public event Action<TableAccess> ItemSelected { add => _rows.ItemSelected += value; remove => _rows.ItemSelected -= value; }

        // Makes the first matching table current (silently); a row the filter hides is shown first. False when absent
        private bool SelectItem(Func<TableAccess, bool> match) => _rows.SelectItem(match);

        // Shows the tables of one statement (or nothing for null)
        public void LoadStatement(PlanStatement st)
        {
            _statement = st;
            colActualRows.Caption = st == null || st.IsActual ? "Actual rows" : "Est. rows";
            _rows.SetItems(st?.TableAccesses(_grouping));
        }

        // What a row stands for: an operator (the default), an index or a table. The window's choice, not kept
        public TableGrouping Grouping
        {
            get => _grouping;
            set
            {
                if (_grouping == value) return;
                _grouping = value;
                LoadStatement(_statement);
            }
        }

        private PlanStatement _statement;
        private TableGrouping _grouping;

        // Makes the operator's row current (silently). False when it has none (a join, a compute scalar): the selection stays
        public bool SelectOperator(PlanStatement st, int nodeId) =>
            SelectItem(a => a.Operators.Any(o => o.NodeId == nodeId && ReferenceEquals(o.Statement, st)));

        private GridRow<TableAccess> MakeRow(TableAccess a)
        {
            var actual = _statement == null || _statement.IsActual;
            var row = new GridRow<TableAccess>
            {
                Item = a,
                Cells = new[]
                {
                    a.Database,
                    a.Schema,
                    a.Table,
                    a.Index,
                    a.Operation,
                    GridCell.Of(actual ? (double?)a.ActualRows : (double?)a.EstimateRows),
                    GridCell.Of(actual ? (double?)a.ActualRowsRead : a.EstimateRowsRead),
                    GridCell.Of(actual ? (double?)a.ActualRowsWritten : a.EstimateRowsWritten),
                    GridCell.Of(actual ? (double?)a.ActualExecutions : (double?)a.EstimateExecutions),
                    GridCell.Of(a.ActualLogicalReads),
                    GridCell.Of(a.ActualPhysicalReads),
                    GridCell.Of(a.ActualReadAheads),
                    GridCell.Of(a.ActualLobLogicalReads),
                    a.LookupExecutions
                },
            };
            // Residual I/O: rows read against rows returned, in the duration's soft red; the operators' warnings in the Operator cell (GridRow.Warned)
            if (a.Operators.Any(o => o.Warnings.Any(w => w.Type == "ResidualIO"))) row.Fill(ShareKind.Duration, ActualRowsField, RowsReadField);
            return row.Warned(a.Operators.SelectMany(o => o.Warnings), OperatorField);
        }

        private static readonly int OperatorField = GridField.IndexOf(Fields, "Operator"),
            ActualRowsField = GridField.IndexOf(Fields, "ActualRows"), RowsReadField = GridField.IndexOf(Fields, "RowsRead");

        // Over the Operator column of a row with several operators: each, one per line with its reads
        private static string ToolTipFor(TableAccess a, int field, object value) =>
            field == OperatorField && a.Operators.Count > 1
                ? string.Join(Environment.NewLine, a.Operators.Select(o => "node " + o.NodeId + "  " + o.DisplayName
                    + (o.ActualLogicalReads.HasValue ? "  reads " + Figures.Count(o.ActualLogicalReads) : "")))
                : RowGridEngine<TableAccess>.LongText(value);
    }
}
