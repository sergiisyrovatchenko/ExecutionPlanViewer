using ExecutionPlan.Core;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;

namespace ExecutionPlan.Viewer
{
    // "Operators" grid of one statement, by duration (an estimated plan's: by operator cost), with the Statements
    // grid's icons and bars and an operator's warnings in its Operator cell (GridRow.Warned). Columns are the designer's, a row's values are Fields
    public partial class OperatorGrid : RowGridControl, IStatementGrid
    {
        // The values of a row, in the order of the cells of MakeRow; a column shows the one its FieldName names
        public static readonly IReadOnlyList<GridField> Fields = new[]
        {
            new GridField("Node", typeof(int)),
            new GridField("Operator", typeof(string)),
            new GridField("OperatorCost", typeof(double)),
            new GridField("SubtreeCost", typeof(double)),
            new GridField("EstCpu", typeof(double)),
            new GridField("EstIo", typeof(double)),
            new GridField("EstRows", typeof(double)),
            new GridField("ActualRows", typeof(long)),
            new GridField("RowsRead", typeof(long)),
            new GridField("Executions", typeof(long)),
            new GridField("LogicalReads", typeof(long)),
            new GridField("CpuMs", typeof(long)),
            new GridField("DurationMs", typeof(long)),
            new GridField("Parallel", typeof(bool)),
            new GridField("Mode", typeof(string)),
            // Object element split into its parts, each read, sorted and filtered on its own (a cursor worktable has an index and no table: its name is under Index only)
            new GridField("Database", typeof(string)),
            new GridField("Schema", typeof(string)),
            new GridField("Object", typeof(string)),
            new GridField("Alias", typeof(string)),
            new GridField("Index", typeof(string)),
            new GridField("SeekPredicate", typeof(string)),
            new GridField("Predicate", typeof(string)),
            // Memory granted and used (a sort, a hash, ...), summed over the threads as in the Grants grid
            new GridField("InputKb", typeof(long)),
            new GridField("OutputKb", typeof(long)),
            new GridField("UsedKb", typeof(long)),
            new GridField("Warnings", typeof(string)),
        };

        private readonly RowGridEngine<PlanOperator> _rows;

        public OperatorGrid()
        {
            InitializeComponent();
            _rows = new RowGridEngine<PlanOperator>(_grid, _view, MakeRow);
            _rows.BindColumns(Fields);
            // The figures as bars: an operator's share of the statement's (its own, the operators' add up)
            _rows.ShowBars(colDurationMs, ShareKind.Duration, BarScale.OfSum);
            _rows.ShowBars(colCpuMs, ShareKind.Cpu, BarScale.OfSum);
            _rows.ShowBars(colLogicalReads, ShareKind.Reads, BarScale.OfSum);
            // Costs against the sum of the operators' own (PlanOperator.CostPercent, SubtreeCostPercent)
            _rows.ShowBars(colOperatorCost, ShareKind.Cost, BarScale.OfSum);
            _rows.ShowBars(colSubtreeCost, ShareKind.Cost, BarScale.OfSum, colOperatorCost);
            _rows.Start();
            Attach(_rows);
            ShowDurations(colCpuMs, colDurationMs);
            ShowCosts(colOperatorCost, colSubtreeCost, colEstCpu, colEstIo);
            ShowSizes(colInputKb, colOutputKb, colUsedKb);
            // The Statements grid's icons over the columns of the same figures
            HeaderIcon(colDurationMs, Icons.Duration);
            HeaderIcon(colCpuMs, Icons.Cpu);
            HeaderIcon(colLogicalReads, Icons.Reads);
            HeaderIcon(colSubtreeCost, Icons.Cost);
            HeaderIcon(colOperatorCost, Icons.Cost);
            HeaderIcon(colEstCpu, Icons.Cost);
            HeaderIcon(colEstIo, Icons.Cost);
            foreach (var memory in new[] { colInputKb, colOutputKb, colUsedKb }) HeaderIcon(memory, Icons.Granted);
            HeaderIcon(colWarnings, Icons.Warnings);
            // The diagram's parallelism badge, no caption
            colParallel.ImageOptions.Image = Render.DiagramPictures.OverlayOf(Core.Diagram.DiagramIcons.Overlay.Parallelism, (int)Math.Round(16 * DeviceDpi / 96.0));
        }

        // The current row changed to this operator by user action
        public event Action<PlanOperator> ItemSelected { add => _rows.ItemSelected += value; remove => _rows.ItemSelected -= value; }

        [Browsable(false)]
        public PlanOperator CurrentItem => _rows.CurrentItem;

        // Makes the first matching operator current (silently); one the filter hides is shown first. False when absent
        public bool SelectItem(Func<PlanOperator, bool> match) => _rows.SelectItem(match);

        // Shows the operators of one statement (or nothing for null)
        public void LoadStatement(PlanStatement st)
        {
            // Default sort follows the plan: duration, or operator cost when there is none (an estimated plan); the user's sort stays
            var sort = _view.SortInfo;
            var by = st == null || st.IsActual ? colDurationMs : colOperatorCost;
            if (sort.Count == 1 && sort[0].SortOrder == DevExpress.Data.ColumnSortOrder.Descending
                && (sort[0].Column == colDurationMs || sort[0].Column == colOperatorCost) && sort[0].Column != by)
                _rows.SortDescending(by);
            _rows.SetItems(st?.Operators);
        }

        // Makes the operator's row current (silently). False when it is not in the grid
        public bool SelectOperator(PlanStatement st, int nodeId) =>
            SelectItem(o => ReferenceEquals(o.Statement, st) && o.NodeId == nodeId);

        // Must not touch the control: the cells only (rows may be built on a worker thread)
        private static GridRow<PlanOperator> MakeRow(PlanOperator op)
        {
            var o = op.Object;
            return new GridRow<PlanOperator>
            {
                Item = op,
                Cells = new[]
                {
                    op.NodeId,
                    op.DisplayName,
                    op.OperatorCost,
                    op.SubtreeCost,
                    op.EstimateCpu, // One execution's, as the Properties panel shows them
                    op.EstimateIo,
                    op.EstimateRowsTotal,
                    GridCell.Of(op.ActualRows),
                    GridCell.Of(op.ActualRowsRead),
                    GridCell.Of(op.ActualExecutions),
                    GridCell.Of(op.ActualLogicalReads),
                    GridCell.Of(op.CpuStepMs), // The operator's own share, not the cumulative figure of the diagram
                    GridCell.Of(op.ElapsedStepMs),
                    op.Parallel,
                    op.ExecutionMode,
                    o?.Database,
                    o?.Schema,
                    o?.Table,
                    o?.Alias,
                    o?.Index,
                    op.SeekPredicate,
                    op.Predicate,
                    GridCell.Of(op.Counter(ThreadCounter.InputMemoryGrant)),
                    GridCell.Of(op.Counter(ThreadCounter.OutputMemoryGrant)),
                    GridCell.Of(op.Counter(ThreadCounter.UsedMemoryGrant)),
                    string.Join("; ", op.Warnings.Select(w => w.Type))
                },
            }.Warned(op.Warnings, OperatorField);
        }

        private static readonly int OperatorField = GridField.IndexOf(Fields, "Operator");
    }
}
