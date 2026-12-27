using ExecutionPlan.Core;
using ExecutionPlan.Core.Deadlocks;
using ExecutionPlan.Render;
using System;
using System.Collections.Generic;
using System.Linq;

namespace ExecutionPlan.Viewer
{
    // Sessions of a deadlock: a row each with what it holds and waits for, or grouped by lock with a row per owner and
    // waiter (ByLock). Columns are the designer's, a row's values are Fields
    public partial class DeadlockGrid : RowGridControl
    {
        // The values of a row, in the order of the cells of MakeRow
        public static readonly IReadOnlyList<GridField> Fields = new[]
        {
            new GridField("Lock", typeof(string)),
            new GridField("Role", typeof(string)),
            new GridField("Spid", typeof(string)),
            new GridField("Mode", typeof(string)),
            new GridField("Procedure", typeof(string)),
            new GridField("Statement", typeof(string)),
            new GridField("Holds", typeof(string)),
            new GridField("WaitsFor", typeof(string)),
            new GridField("WaitMs", typeof(long)),
            new GridField("Isolation", typeof(string)),
            new GridField("LogUsed", typeof(long)),
            new GridField("Priority", typeof(long)),
            new GridField("Login", typeof(string)),
            new GridField("Host", typeof(string)),
            new GridField("Application", typeof(string)),
            new GridField("Database", typeof(string)),
            new GridField("Transaction", typeof(string)),
            new GridField("TransactionStarted", typeof(DateTime)),
            new GridField("BatchStarted", typeof(DateTime)),
            new GridField("BatchCompleted", typeof(DateTime)),
        };

        private static readonly int SpidField = GridField.IndexOf(Fields, "Spid"), StatementField = GridField.IndexOf(Fields, "Statement");

        // A DeadlockSession each, by lock a DeadlockLink each
        private readonly RowGridEngine<object> _rows;
        private DeadlockGraph _graph;
        private DeadlockLink _step;
        private bool _byLock;

        public DeadlockGrid()
        {
            InitializeComponent();
            _rows = new RowGridEngine<object>(_grid, _view, MakeRow, ToolTipFor, field => field == StatementField);
            _rows.BindColumns(Fields);
            _rows.Start();
            Attach(_rows);
            ShowDurations(colWaitMs);
            HeaderIcon(colWaitMs, Icons.Duration);
            HeaderIcon(colLogUsed, Icons.Writes);
            _rows.ItemSelected += item => SessionSelected?.Invoke(SessionOf(item));
            _view.RowCellStyle += (s, e) =>
            {
                if (_step == null || e.RowHandle < 0 || !(_view.GetRow(e.RowHandle) is GridRow<object> row)) return;
                if (_byLock ? e.Column == colMode && row.Item == _step : row.Item == _step.Session && e.Column == (_step.IsWait ? colWaitsFor : colHolds))
                    e.Appearance.BackColor = Theme.MarkText.ToColor();
            };
        }

        // The current row changed to this session's by user action
        public event Action<DeadlockSession> SessionSelected;

        public void LoadDeadlock(DeadlockGraph graph)
        {
            _graph = graph;
            _rows.SetItems(graph == null ? null : _byLock ? graph.Links.Cast<object>() : graph.Sessions);
        }

        public bool SelectSession(DeadlockSession session) => _rows.SelectItem(item => SessionOf(item) == session);

        // The link whose cell is marked: the step shown in the graph; null for none
        public DeadlockLink Step
        {
            set { _step = value; _view.LayoutChanged(); }
        }

        public bool ByLock
        {
            get => _byLock;
            set
            {
                if (_byLock == value) return;
                var session = _rows.CurrentItem == null ? null : SessionOf(_rows.CurrentItem);
                _byLock = value;
                ShowGroupingColumns();
                LoadDeadlock(_graph);
                if (session != null) SelectSession(session);
            }
        }

        // Columns as last left (settings "grid.deadlock"), with the window's column menu; the grouping's columns are kept through Restore Default Layout
        public void AttachLayout(UserSettings settings)
        {
            GridLayout.Attach(this, "grid.deadlock", settings, ShowGroupingColumns);
            ShowGroupingColumns(); // A layout left by lock opens by session
        }

        // By lock: Role and Mode after the statement, grouped by lock; by session: what it holds and waits for there
        private void ShowGroupingColumns()
        {
            _view.BeginUpdate();
            try
            {
                colLock.GroupIndex = _byLock ? 0 : -1;
                colLock.Visible = false;
                if (_byLock)
                {
                    colHolds.Visible = colWaitsFor.Visible = false;
                    colRole.VisibleIndex = colStatement.VisibleIndex + 1;
                    colMode.VisibleIndex = colStatement.VisibleIndex + 2;
                }
                else
                {
                    colRole.Visible = colMode.Visible = false;
                    colHolds.VisibleIndex = colStatement.VisibleIndex + 1;
                    colWaitsFor.VisibleIndex = colStatement.VisibleIndex + 2;
                }
            }
            finally { _view.EndUpdate(); }
        }

        private static DeadlockSession SessionOf(object item) => item as DeadlockSession ?? ((DeadlockLink)item).Session;

        private GridRow<object> MakeRow(object item)
        {
            var s = SessionOf(item);
            var link = item as DeadlockLink;
            string Links(bool waits) => string.Join("; ", _graph.LinksOf(s, waits).Select(l => (l.Mode.Length > 0 ? "(" + l.Mode + ") " : "") + l.Lock.Name));
            var row = new GridRow<object>
            {
                Item = item,
                Cells = new[]
                {
                    link == null ? null : LockText(link.Lock),
                    link == null ? null : link.IsWait ? "Waiter" : "Owner",
                    s.Spid, // The victim's filled
                    link?.Mode,
                    s.Procedure,
                    s.Statement.Replace("\r", "").Replace('\n', ' '), // One line in a cell
                    Links(false),
                    Links(true),
                    GridCell.Of(s.WaitMs),
                    s.Isolation,
                    GridCell.Of(s.LogUsed),
                    GridCell.Of(s.Priority),
                    s.Login,
                    s.Host,
                    s.Application,
                    s.Database,
                    s.Transaction,
                    GridCell.Of(s.TransactionStarted),
                    GridCell.Of(s.BatchStarted),
                    GridCell.Of(s.BatchCompleted),
                }
            };
            return s.IsVictim ? row.Fill(ShareKind.Duration, SpidField) : row;
        }

        // Two rows of one table are two locks: the resource tells them apart
        private static string LockText(DeadlockLock l) => l.Kind + "  " + l.Name + (l.Resource.Length > 0 && l.Resource != l.Name ? "  " + l.Resource : "");

        private static string ToolTipFor(object item, int field, object value) =>
            field != StatementField ? RowGridEngine<object>.LongText(value)
                : SessionOf(item).Statement is string text && text.Length > 0 ? SyntaxHighlighter.ToTooltipMarkup(text) : null;
    }
}
