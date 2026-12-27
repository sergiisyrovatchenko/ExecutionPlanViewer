using ExecutionPlan.Core;
using System;
using System.Collections.Generic;

namespace ExecutionPlan.Viewer
{
    // "Waits" grid: WaitStats of an actual plan's statement (the server lists its top waits), a row per type with time,
    // count, average and share of the total (the bar), the longest first. A double-click opens the wait's page in
    // SQLskills' library (HelpUrl). Columns are the designer's, a row's values are Fields
    public partial class WaitsGrid : RowGridControl, IStatementGrid
    {
        // The values of a row, in the order of the cells of MakeRow; a column shows the one its FieldName names
        public static readonly IReadOnlyList<GridField> Fields = new[]
        {
            new GridField("WaitType", typeof(string)),
            new GridField("WaitMs", typeof(long)),
            new GridField("SharePercent", typeof(double)),
            new GridField("Count", typeof(long)),
            new GridField("AvgMs", typeof(double)),
        };

        private readonly RowGridEngine<PlanWait> _rows;
        private long _total;

        public WaitsGrid()
        {
            InitializeComponent();
            _rows = new RowGridEngine<PlanWait>(_grid, _view, MakeRow);
            _rows.BindColumns(Fields);
            _rows.ShowBars(colWaitMs, ShareKind.Wait, BarScale.OfSum);
            _rows.Start();
            Attach(_rows);
            ShowDurations(colWaitMs, colAvgMs);
            _rows.ItemActivated += w => Program.OpenLink(this, HelpUrl(w.WaitType));
        }

        // The wait type's page in SQLskills' wait library, which a double-click on its row opens
        public static string HelpUrl(string waitType) =>
            "https://www.sqlskills.com/help/waits/" + Uri.EscapeDataString(waitType.ToLowerInvariant()) + "/";

        // Shows the waits of one statement (or nothing for null / an estimated plan)
        public void LoadStatement(PlanStatement st)
        {
            _total = st?.TotalWaitMs ?? 0;
            _rows.SetItems(st?.Waits);
        }

        private GridRow<PlanWait> MakeRow(PlanWait w) => new GridRow<PlanWait>
        {
            Item = w,
            Cells = new[]
            {
                w.WaitType,
                w.WaitTimeMs,
                _total > 0 ? Figures.RoundPercent(w.WaitTimeMs * 100.0 / _total) : 0.0,
                w.WaitCount,
                w.WaitCount > 0 ? (object)Math.Round((double)w.WaitTimeMs / w.WaitCount, 2) : null
            }
        };
    }
}
