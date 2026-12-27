using ExecutionPlan.Core;
using System;
using System.Collections.Generic;
using System.Linq;

namespace ExecutionPlan.Viewer
{
    // "Grants" grid: operators of an actual plan the server reported a memory grant for
    // (RunTimeCountersPerThread/@InputMemoryGrant, @OutputMemoryGrant, @UsedMemoryGrant: a sort, a hash), summed over
    // the threads, the most used first; warnings (a spill) in the Operator cell. Columns are the designer's, a row's values are Fields
    public partial class MemoryGrantsGrid : RowGridControl, IStatementGrid
    {
        // The values of a row, in the order of the cells of MakeRow; a column shows the one its FieldName names
        public static readonly IReadOnlyList<GridField> Fields = new[]
        {
            new GridField("Node", typeof(int)),
            new GridField("Operator", typeof(string)),
            new GridField("InputKb", typeof(long)),
            new GridField("OutputKb", typeof(long)),
            new GridField("UsedKb", typeof(long)),
        };

        private readonly RowGridEngine<PlanOperator> _rows;

        public MemoryGrantsGrid()
        {
            InitializeComponent();
            _rows = new RowGridEngine<PlanOperator>(_grid, _view, MakeRow);
            _rows.BindColumns(Fields);
            _rows.Start();
            Attach(_rows);
            ShowSizes(colInputKb, colOutputKb, colUsedKb);
            foreach (var memory in new[] { colInputKb, colOutputKb, colUsedKb }) HeaderIcon(memory, Icons.Granted);
        }

        // The current row changed to this operator by user action
        public event Action<PlanOperator> ItemSelected { add => _rows.ItemSelected += value; remove => _rows.ItemSelected -= value; }

        // Shows the operators of one statement with a memory grant (or nothing for null / an estimated plan)
        public void LoadStatement(PlanStatement st) => _rows.SetItems(st?.Operators.Where(HasGrant).ToList());

        // Makes the operator's row current (silently). False when it is not in the grid
        public bool SelectOperator(PlanStatement st, int nodeId) =>
            _rows.SelectItem(o => ReferenceEquals(o.Statement, st) && o.NodeId == nodeId);

        private static bool HasGrant(PlanOperator op) =>
            op.Counter(ThreadCounter.InputMemoryGrant).HasValue || op.Counter(ThreadCounter.OutputMemoryGrant).HasValue || op.Counter(ThreadCounter.UsedMemoryGrant).HasValue;

        // Must not touch the control: the cells only (rows may be built on a worker thread)
        private static GridRow<PlanOperator> MakeRow(PlanOperator op) => new GridRow<PlanOperator>
        {
            Item = op,
            Cells = new[]
            {
                op.NodeId,
                op.DisplayName,
                GridCell.Of(op.Counter(ThreadCounter.InputMemoryGrant)),
                GridCell.Of(op.Counter(ThreadCounter.OutputMemoryGrant)),
                GridCell.Of(op.Counter(ThreadCounter.UsedMemoryGrant)),
            },
        }.Warned(op.Warnings, OperatorField);

        private static readonly int OperatorField = GridField.IndexOf(Fields, "Operator");
    }
}
