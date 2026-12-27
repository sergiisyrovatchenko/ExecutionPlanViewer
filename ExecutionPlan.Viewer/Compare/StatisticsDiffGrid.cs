using ExecutionPlan.Core;
using ExecutionPlan.Core.Compare;
using System;
using System.Collections.Generic;
using System.Linq;

namespace ExecutionPlan.Viewer
{
    // Compare tab's Stats: statistics the optimizer loaded for the pair, A's figures beside B's (StatisticsDiff). In
    // use: an operator of the side works on the index of that name. Gone first (soft red), then new (green), changed
    // (yellow, B's differing figures too), the same
    // A selected row shows the heaviest operator on its index (ItemSelected). Columns are the designer's, a row's
    // values are Fields
    public partial class StatisticsDiffGrid : RowGridControl
    {
        // The values of a row, in the order of the cells of MakeRow; a column shows the one its FieldName names
        public static readonly IReadOnlyList<GridField> Fields = new[]
        {
            new GridField("Change", typeof(string)),
            new GridField("Schema", typeof(string)),
            new GridField("Object", typeof(string)),
            new GridField("Statistics", typeof(string)),
            new GridField("SamplingPercentA", typeof(double)),
            new GridField("SamplingPercentB", typeof(double)),
            new GridField("InUseA", typeof(bool)),
            new GridField("InUseB", typeof(bool)),
            new GridField("ModificationsA", typeof(long)),
            new GridField("ModificationsB", typeof(long)),
            new GridField("LastUpdateA", typeof(DateTime)),
            new GridField("LastUpdateB", typeof(DateTime)),
        };

        private const int ChangeCell = 0, SamplingB = 5, ModificationsB = 9, LastUpdateB = 11;

        private readonly RowGridEngine<StatisticsDiff> _rows;

        public StatisticsDiffGrid()
        {
            InitializeComponent();
            _rows = new RowGridEngine<StatisticsDiff>(_grid, _view, MakeRow);
            _rows.BindColumns(Fields);
            _rows.Start();
            Attach(_rows);
        }

        // The current row changed to this one by user action
        public event Action<StatisticsDiff> ItemSelected { add => _rows.ItemSelected += value; remove => _rows.ItemSelected -= value; }

        // The rows of a pair; null clears the grid
        public void LoadDiffs(IReadOnlyList<StatisticsDiff> diffs) =>
            _rows.SetPreparedRows(diffs?.Select(MakeRow).ToList() ?? new List<GridRow<StatisticsDiff>>());

        // Row: what became of it, object and name, then each figure A's and B's (empty on the side that did not load it, but In use)
        private static GridRow<StatisticsDiff> MakeRow(StatisticsDiff d)
        {
            var s = d.B ?? d.A;
            var row = new GridRow<StatisticsDiff>
            {
                Item = d,
                Cells = new[]
                {
                    d.Change.ToString(),
                    s.Schema,
                    d.Table,
                    s.Statistics,
                    GridCell.Of(d.A?.SamplingPercent),
                    GridCell.Of(d.B?.SamplingPercent),
                    d.OperatorA != null,
                    d.OperatorB != null,
                    GridCell.Of(d.A?.ModificationCount),
                    GridCell.Of(d.B?.ModificationCount),
                    GridCell.Of(d.A?.LastUpdate),
                    GridCell.Of(d.B?.LastUpdate)
                }
            };
            switch (d.Change)
            {
                case StatisticsChange.Gone: return row.Fill(ShareKind.Duration, ChangeCell);
                case StatisticsChange.New: return row.Fill(ShareKind.Reads, ChangeCell);
                case StatisticsChange.Changed:
                    return row.Fill(ShareKind.Statistics, new[]
                    {
                        ChangeCell,
                        d.SamplingChanged ? SamplingB : -1,
                        d.ModificationsChanged ? ModificationsB : -1,
                        d.LastUpdateChanged ? LastUpdateB : -1
                    }.Where(c => c >= 0).ToArray());
                default: return row;
            }
        }
    }
}
