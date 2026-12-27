using ExecutionPlan.Core;
using ExecutionPlan.Core.Diagram;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;

namespace ExecutionPlan.Viewer
{
    // Statements panel's grid: a row per statement in plan order, sorted and filtered by the headers, no grouping; the
    // current row drives the diagram and the detail panels. Values are the statements table's (StatementColumns),
    // warnings are in the Warnings cell's tooltip (GridRow.Warned)
    // Columns are the designer's: most of the Properties panel's figures are hidden at first (the Column Chooser shows
    // them), the ones the grid is about (Batch, STMT, Cost, Statement, times, reads) cannot be hidden
    public partial class StatementGrid : RowGridControl
    {
        // The values of a row: one per column of the statements table, named by StatementColumn.Name
        public static readonly IReadOnlyList<GridField> Fields = StatementColumns.All.Select(c => new GridField(c.Name, c.Type)).ToArray();

        private static readonly int StatementField = StatementColumns.IndexOf(StatementColumns.StatementHeader);
        private static readonly int WarningsField = StatementColumns.IndexOf("Warnings"); // Its warnings told (GridRow.Warned)

        private readonly RowGridEngine<PlanStatement> _rows;

        public StatementGrid()
        {
            InitializeComponent();
            _rows = new RowGridEngine<PlanStatement>(_grid, _view, MakeRow, ToolTipFor, field => field == StatementField);
            _rows.ShowContentTips((st, field) => DiagramData.FigureTip(Fields[field].Name, st.Operators, st.Waits));
            _rows.BindColumns(Fields);
            _rows.Start();
            Attach(_rows);
            ShowSizes(colPlanKb, colGrantedKb, colCompileMemoryKb, colMaxUsedKb, colRequestedKb, colRequiredKb,
                colDesiredKb, colSerialRequiredKb, colSerialDesiredKb, colLastRequestedKb);
            ShowDurations(colCompileMs, colDurationMs, colCpuMs, colWaitMs, colUdfMs, colUdfCpuMs);
            ShowCosts(colSubtreeCost);
            // The figures as bars: a statement's share of the plan's total
            _rows.ShowBars(colSubtreeCost, ShareKind.Cost, BarScale.OfSum);
            _rows.ShowBars(colCompileMs, ShareKind.Compile, BarScale.OfSum);
            _rows.ShowBars(colDurationMs, ShareKind.Duration, BarScale.OfSum);
            _rows.ShowBars(colCpuMs, ShareKind.Cpu, BarScale.OfSum);
            _rows.ShowBars(colWaitMs, ShareKind.Wait, BarScale.OfSum);
            _rows.ShowBars(colLogicalReads, ShareKind.Reads, BarScale.OfSum);
            // The status bar's icons over the columns of its figures
            HeaderIcon(colSubtreeCost, Icons.Cost);
            HeaderIcon(colCompileMs, Icons.Compile);
            HeaderIcon(colDurationMs, Icons.Duration);
            HeaderIcon(colCpuMs, Icons.Cpu);
            HeaderIcon(colWaitMs, Icons.Waits);
            HeaderIcon(colLogicalReads, Icons.Reads);
            HeaderIcon(colUdfMs, Icons.Udf);
            HeaderIcon(colUdfCpuMs, Icons.Udf);
            HeaderIcon(colWarnings, Icons.Warnings);
            HeaderIcon(colMissingIndexes, Icons.MissingIndexes);
            HeaderIcon(colPlanKb, Icons.PlanSize);
            HeaderIcon(colOperators, Icons.Operators);
            // The memory the statement compiled with and its grant's figures: the status bar's granted memory icon
            foreach (var memory in new[] { colGrantedKb, colCompileMemoryKb, colMaxUsedKb, colRequestedKb, colRequiredKb, colDesiredKb, colSerialRequiredKb, colSerialDesiredKb, colLastRequestedKb })
                HeaderIcon(memory, Icons.Granted);
        }

        // The current row changed to this statement by user action
        public event Action<PlanStatement> ItemSelected { add => _rows.ItemSelected += value; remove => _rows.ItemSelected -= value; }

        [Browsable(false)]
        public PlanStatement CurrentItem => _rows.CurrentItem;

        // Makes the first matching statement current (silently); one the filter hides is shown first. False when absent
        public bool SelectItem(Func<PlanStatement, bool> match) => _rows.SelectItem(match);

        // Builds the rows without touching the grid (safe on a worker: PlanView does while the plan loads); hand the result to Load
        public object PrepareRows(IEnumerable<PlanStatement> items) => _rows.PrepareRows(items);

        // Shows a plan's statements and makes the first one the filter shows current (silently). prepared: PrepareRows'
        // result when built on a worker already (PlanView.LoadPlanAsync); null builds them here
        public void LoadPlan(PlanDocument plan, object prepared = null)
        {
            if (prepared != null) _rows.SetPreparedRows(prepared);
            else _rows.SetItems(plan?.Statements);
            if (plan != null && plan.Statements.Count > 0) _rows.SelectFirst(); // The filter stays: a statement it hides is not chosen here
        }

        // Makes the statement's row current (silently). False when it is not in the grid
        public bool SelectStatement(PlanStatement st) => SelectItem(s => ReferenceEquals(s, st));

        // Must not touch the control: the cells only (rows are built on a worker thread)
        private static GridRow<PlanStatement> MakeRow(PlanStatement s)
        {
            var columns = StatementColumns.All;
            var cells = new object[columns.Count];
            for (var i = 0; i < cells.Length; i++) cells[i] = columns[i].Value(s);
            return new GridRow<PlanStatement> { Item = s, Cells = cells }.Warned(s.AllWarnings, WarningsField, fill: false); // Its own and its operators'
        }

        // The whole statement text over the Statement column, coloured as in the statement text panel
        private static string ToolTipFor(PlanStatement st, int field, object value) =>
            field == StatementField
                ? (string.IsNullOrEmpty(st.StatementText) ? null : SyntaxHighlighter.ToTooltipMarkup(st.StatementText))
                : RowGridEngine<PlanStatement>.LongText(value);
    }
}
