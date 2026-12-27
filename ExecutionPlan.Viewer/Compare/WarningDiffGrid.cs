using ExecutionPlan.Core;
using ExecutionPlan.Core.Compare;
using System;
using System.Collections.Generic;
using System.Linq;

namespace ExecutionPlan.Viewer
{
    // Compare tab's Warnings: what became of the pair's warnings and missing indexes (WarningDiff), gone first (green),
    // then new (red), then still there; written as the plan's Warnings tab writes them, in the badge's colour
    // A selected row shows its operator (ItemSelected). Columns are the designer's, a row's values are Fields
    public partial class WarningDiffGrid : RowGridControl
    {
        // The values of a row, in the order of the cells of MakeRow; a column shows the one its FieldName names
        public static readonly IReadOnlyList<GridField> Fields = new[]
        {
            new GridField("Change", typeof(string)),
            new GridField("Statement", typeof(string)),
            new GridField("Node", typeof(int)),
            new GridField("Operator", typeof(string)),
            new GridField("Warning", typeof(string)),
            new GridField("Details", typeof(string)),
        };

        private const int ChangeCell = 0, WarningCell = 4;

        private readonly RowGridEngine<WarningDiff> _rows;

        public WarningDiffGrid()
        {
            InitializeComponent();
            _rows = new RowGridEngine<WarningDiff>(_grid, _view, MakeRow);
            _rows.BindColumns(Fields);
            _rows.Start();
            Attach(_rows);
        }

        // The current row changed to this one by user action
        public event Action<WarningDiff> ItemSelected { add => _rows.ItemSelected += value; remove => _rows.ItemSelected -= value; }

        // The rows of a pair; null clears the grid
        public void LoadDiffs(IReadOnlyList<WarningDiff> diffs) =>
            _rows.SetPreparedRows(diffs?.Select(MakeRow).ToList() ?? new List<GridRow<WarningDiff>>());

        // Row: what became of it, statement (A's when gone, else B's), node and operator ("(plan)" for the plan's own and a missing index), type and text
        private static GridRow<WarningDiff> MakeRow(WarningDiff d)
        {
            var w = d.Warning;
            var row = new GridRow<WarningDiff>
            {
                Item = d,
                Cells = new[]
                {
                    d.Change.ToString(),
                    StatementPair.Name(d.Change == WarningChange.Gone, d.Statement),
                    GridCell.Of(w?.NodeId),
                    w?.Operator ?? "(plan)",
                    w == null ? "MissingIndex" : w.Type,
                    d.Text?.Replace(Environment.NewLine, " ") // One line in a cell
                }
            };
            if (w != null) row.Warned(new[] { w }, WarningCell);
            return d.Change == WarningChange.Gone ? row.Fill(ShareKind.Reads, ChangeCell)
                : d.Change == WarningChange.New ? row.Fill(ShareKind.Duration, ChangeCell) : row;
        }
    }
}
