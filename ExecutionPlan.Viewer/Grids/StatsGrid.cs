using ExecutionPlan.Core;
using System;
using System.Collections.Generic;

namespace ExecutionPlan.Viewer
{
    // "Stats" grid: statistics the optimizer loaded (QueryPlan/OptimizerStatsUsage), a row each with modifications
    // since the last update, sampling and update time, by object and name. In use: an operator works on the index of
    // that name (others were only loaded), a click shows the heaviest of them
    // Bars: modifications against the most modified (yellow), sampling of 100 % (the reads' green). Columns are the
    // designer's, a row's values are Fields
    public partial class StatsGrid : RowGridControl, IStatementGrid
    {
        // The values of a row, in the order of the cells of MakeRow; a column shows the one its FieldName names
        public static readonly IReadOnlyList<GridField> Fields = new[]
        {
            new GridField("Database", typeof(string)),
            new GridField("Schema", typeof(string)),
            new GridField("Object", typeof(string)),
            new GridField("Statistics", typeof(string)),
            new GridField("InUse", typeof(bool)),
            new GridField("Modifications", typeof(long)),
            new GridField("SamplingPercent", typeof(double)),
            new GridField("LastUpdate", typeof(DateTime)),
        };

        private readonly RowGridEngine<StatisticsInfo> _rows;

        public StatsGrid()
        {
            InitializeComponent();
            _rows = new RowGridEngine<StatisticsInfo>(_grid, _view, MakeRow);
            _rows.BindColumns(Fields);
            _rows.ShowBars(colModifications, ShareKind.Statistics, BarScale.OfLargest);
            _rows.ShowBars(colSamplingPercent, ShareKind.Reads, BarScale.Percent);
            _rows.Start();
            Attach(_rows);
        }

        // The current row changed to this statistics object by user action
        public event Action<StatisticsInfo> ItemSelected { add => _rows.ItemSelected += value; remove => _rows.ItemSelected -= value; }

        // Shows the statistics of one statement (or nothing for null)
        public void LoadStatement(PlanStatement st)
        {
            _statement = st;
            _rows.SetItems(st?.StatisticsUsed);
        }

        // The statement whose statistics are shown
        private PlanStatement _statement;

        private GridRow<StatisticsInfo> MakeRow(StatisticsInfo s) => new GridRow<StatisticsInfo>
        {
            Item = s,
            Cells = new object[]
            {
                s.Database,
                s.Schema,
                s.Table,
                s.Statistics,
                _statement?.HasOperatorOnIndexOf(s) == true,
                GridCell.Of(s.ModificationCount),
                GridCell.Of(s.SamplingPercent),
                GridCell.Of(s.LastUpdate)
            }
        };
    }
}
