using ExecutionPlan.Core;
using System;
using System.Collections.Generic;
using System.Linq;

namespace ExecutionPlan.Viewer
{
    // "Warnings" grid: the statement's own warnings, then its operators', in plan order. An operator's one selected
    // shows the operator in the diagram (PlanPanels). Columns are the designer's, a row's values are Fields
    public partial class WarningsGrid : RowGridControl, IStatementGrid
    {
        // The values of a row, in the order of the cells of MakeRow; a column shows the one its FieldName names
        public static readonly IReadOnlyList<GridField> Fields = new[]
        {
            new GridField("Node", typeof(int)),
            new GridField("Operator", typeof(string)),
            new GridField("Warning", typeof(string)),
            new GridField("Details", typeof(string)),
        };

        private readonly RowGridEngine<PlanWarning> _rows;

        public WarningsGrid()
        {
            InitializeComponent();
            _rows = new RowGridEngine<PlanWarning>(_grid, _view, MakeRow);
            _rows.BindColumns(Fields);
            _rows.Start();
            Attach(_rows);
        }

        // The current row changed to this warning by user action
        public event Action<PlanWarning> ItemSelected { add => _rows.ItemSelected += value; remove => _rows.ItemSelected -= value; }

        [System.ComponentModel.Browsable(false)]
        public PlanWarning CurrentItem => _rows.CurrentItem;

        // Warnings of a statement: its own, then each operator's with the operator; null clears the grid
        public void LoadStatement(PlanStatement st)
        {
            var rows = new List<GridRow<PlanWarning>>();
            if (st != null)
            {
                rows.AddRange(st.Warnings.Select(MakeRow));
                foreach (var op in st.Operators) rows.AddRange(op.Warnings.Select(MakeRow));
            }
            _rows.SetPreparedRows(rows);
        }

        // Makes the operator's first warning (the topmost shown) current, silently; one of its warnings already current stays, an operator without any leaves the selection
        public void SelectOperator(PlanStatement st, int nodeId)
        {
            if (CurrentItem is PlanWarning current && current.NodeId == nodeId && ReferenceEquals(current.Statement, st)) return;
            _rows.SelectItem(w => w.NodeId == nodeId && ReferenceEquals(w.Statement, st));
        }

        // A warning: its node and operator ("(plan)" for the plan's own), its type and text
        private static GridRow<PlanWarning> MakeRow(PlanWarning w)
        {
            return new GridRow<PlanWarning>
            {
                Item = w,
                Cells = new[]
                {
                    GridCell.Of(w.NodeId),
                    w.Operator ?? "(plan)",
                    w.Type,
                    (string.IsNullOrEmpty(w.Message) ? w.Details : w.Message)?.Replace(Environment.NewLine, " ") // One line in a cell
                }
            };
        }
    }
}
