using DevExpress.XtraEditors;
using ExecutionPlan.Core;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ExecutionPlan.Viewer
{
    // An execution stats tab: a plan tab whose plans come from its server's plan cache. The list of what ran
    // (procedures or statements) is in the window's panel (ExecutionStatsPanel); a row selected reads its cached plan
    // into the tab, without one the tab is empty
    // Keeps its choices: kind, databases (none: all), how many rows, the order; all but the databases as last left for
    // the next tab (settings "stats.*"). Read when it opens and on Refresh (F5) alone. Named after the server and the
    // databases of the list shown
    public sealed class ExecutionStatsView : PlanView
    {
        #region Fields and setup

        private const string KindKey = "stats.kind", TopKey = "stats.top", OrderKey = "stats.order";
        public static readonly int[] Tops = { 50, 100, 150, 250, 500 };

        private readonly UserSettings _settings;
        private string _server;
        private CancellationTokenSource _listCts, _planCts;
        // What the reads under way say on the status bar (null: none), the list's before the plan's (ShowReads)
        private string _listRead, _planRead;
        private int _lastRowTicks = int.MinValue / 2;

        public ExecutionStatsView(UserSettings settings, string connectionString, string server, string database, int timeout) : base(settings)
        {
            _settings = settings;
            Kind = settings.Get(KindKey) == nameof(StatsKind.Statements) ? StatsKind.Statements : StatsKind.Procedures;
            TopCount = settings.GetInt(TopKey, Tops[0]);
            if (!Tops.Contains(TopCount)) TopCount = Tops[0];
            Order = Enum.TryParse(settings.Get(OrderKey), out StatsOrder order) ? order : StatsOrder.TotalElapsed;
            Connect(connectionString, server, database, timeout);
        }

        #endregion

        #region What the tab holds

        public override bool OwnConnection => true;

        // Choices of the list to read: Procedures or Statements, how many rows, the order, the databases (null: all; at first the connection's own)
        public StatsKind Kind { get; set; }
        public int TopCount { get; set; }
        public StatsOrder Order { get; set; }
        public IReadOnlyList<string> Chosen { get; set; }
        // The databases the login opens, as last read
        public IReadOnlyList<string> Databases { get; private set; } = new string[0];
        // The list shown, of procedures or of statements (null: none read yet); the row whose plan the tab shows
        public IReadOnlyList<ExecutionStats> Rows { get; private set; }
        public StatsKind RowsKind { get; private set; }
        public ExecutionStats SelectedRow { get; private set; }

        // The list read again (its panel shows it)
        public event Action<ExecutionStatsView> ListChanged;

        #endregion

        #region Connection and choices

        // The tab's connection from now on: databases read again with the list (on Refresh), the tab named after it.
        // The old server's list goes and a read of it stops: its plans are not this server's
        public void Connect(string connectionString, string server, string database, int timeout)
        {
            _listCts?.Cancel();
            UseConnection(connectionString, server, database, timeout);
            _server = server;
            Chosen = string.IsNullOrEmpty(database) ? null : new[] { database };
            Databases = new string[0];
            Rows = null;
            ForgetRow();
            Title = OriginOf(Chosen);
            ListChanged?.Invoke(this);
        }

        private string OriginOf(IReadOnlyList<string> databases) => databases == null ? _server : _server + " / " + string.Join(", ", databases);

        // Choice made: kept for the next tab (but the databases). The list is read again on Refresh alone
        public void KeepChoices()
        {
            _settings.Set(KindKey, Kind.ToString());
            _settings.Set(TopKey, TopCount);
            _settings.Set(OrderKey, Order.ToString());
            _settings.Save();
        }

        #endregion

        #region The list

        // The databases and the list read again; a read under way is stopped first. F5 on the tab (MainForm), Refresh
        public void RefreshStats() => _ = RefreshAsync();

        private async Task RefreshAsync()
        {
            var cts = Renew(ref _listCts);
            var kind = Kind;
            var chosen = Chosen;
            _listRead = "Reading " + (kind == StatsKind.Procedures ? "procedures" : "statements") + "...";
            ShowReads();
            try
            {
                // Both at once, both awaited: the failure of either is told, neither is left unobserved
                var databases = PlanSource.GetDatabasesAsync(ConnectionString, cts.Token);
                var top = ExecutionStatsSource.GetTopAsync(ConnectionString, kind, chosen, TopCount, Order, CommandTimeout, cts.Token);
                await Task.WhenAll(databases, top);
                if (cts.IsCancellationRequested || IsDisposed) { EndRead(cts, list: true); return; }
                Databases = databases.Result;
                Rows = top.Result;
                RowsKind = kind;
                ForgetRow();
                Title = OriginOf(chosen);
                EndRead(cts, list: true);
                ListChanged?.Invoke(this);
            }
            // Stopped by a newer read, another connection or the tab closed: whatever the stop threw (SqlClient throws more than one kind) is not told
            catch (Exception) when (cts.IsCancellationRequested) { EndRead(cts, list: true); }
            catch (Exception ex)
            {
                if (IsDisposed) return;
                EndRead(cts, list: true);
                XtraMessageBox.Show(this, ex.Message, "Execution stats", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // No row selected (a new list, another connection): a read of the row's plan stops and the tab is empty, as it shows the selected row's plan or none
        private void ForgetRow()
        {
            SelectedRow = null;
            _planCts?.Cancel();
            ClearPlan();
        }

        // A read's token; the one before is cancelled only once this one is the latest: the stopped read may end at
        // once (its await resumes inside Cancel) and must not take the status bar's word away as if it were the latest
        private static CancellationTokenSource Renew(ref CancellationTokenSource latest)
        {
            var before = latest;
            latest = new CancellationTokenSource();
            before?.Cancel();
            return latest;
        }

        // Status bar's word on the reads under way: the list's, else the plan's (one ending leaves the other's); none when neither runs
        private void ShowReads() => SetStatus(_listRead ?? _planRead);

        // A read over, the latest of its kind (or stopped by another connection): its word off the status bar
        private void EndRead(CancellationTokenSource cts, bool list)
        {
            if (IsDisposed || !ReferenceEquals(cts, list ? _listCts : _planCts)) return;
            if (list) _listRead = null; else _planRead = null;
            ShowReads();
        }

        #endregion

        #region The selected row

        // Row selected: its plan is read from the server and loaded; a newer selection wins. Within 300 ms of the one
        // before (keys held down) it waits 120 ms, so only the row the user stops on is read (as PlanView.SelectStatement)
        // A plan gone from the cache, or a failed read (with a message), leaves the tab empty and says so in the status
        // bar: never another row's plan
        public async void ShowRow(ExecutionStats row)
        {
            SelectedRow = row;
            var cts = Renew(ref _planCts);
            var now = Environment.TickCount;
            var rapid = unchecked(now - _lastRowTicks) < 300;
            _lastRowTicks = now;
            _planRead = "Reading the plan...";
            ShowReads();
            try
            {
                if (rapid) await Task.Delay(120, cts.Token);
                var cached = await ExecutionStatsSource.GetCachedPlanAsync(ConnectionString, row, CommandTimeout, cts.Token);
                EndRead(cts, list: false);
                if (cts.IsCancellationRequested || IsDisposed) return;
                if (cached == null)
                {
                    ClearPlan(); // The plan shown is another row's
                    if (_listRead == null) SetStatus("The plan is no longer in the cache: Refresh the list.");
                    return;
                }
                await LoadPlanAsync(cached, Title, null);
                if (!IsDisposed && _listRead != null) ShowReads(); // The load's own words over, a list read under way says so again
            }
            // Stopped by a newer read, another connection or the tab closed: whatever the stop threw (SqlClient throws more than one kind) is not told
            catch (Exception) when (cts.IsCancellationRequested) { EndRead(cts, list: false); }
            catch (Exception ex)
            {
                if (IsDisposed) return;
                EndRead(cts, list: false);
                ClearPlan();
                XtraMessageBox.Show(this, ex.Message, "Execution stats", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // A read under way stops with the tab
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _listCts?.Cancel();
                _planCts?.Cancel();
            }
            base.Dispose(disposing);
        }

        #endregion
    }
}
