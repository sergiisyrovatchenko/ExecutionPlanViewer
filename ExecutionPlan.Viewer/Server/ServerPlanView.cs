using DevExpress.XtraEditors;
using ExecutionPlan.Core;
using ExecutionPlan.Core.Text;
using ExecutionPlan.Render;
using System;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ExecutionPlan.Viewer
{
    // Server's plan tab (Get plan from server): a plan tab with its connection and the query whose plan it shows. The
    // editor is this tab's, shown in the window's Query panel (QueryPanel)
    // Get plan runs the query (estimated or actual) and loads its plan into this tab, again on every run; Stop cancels
    // it. Named "server / database", or the server alone
    public sealed class ServerPlanView : PlanView
    {
        private const string DefaultQuery = "SELECT TOP (100) * FROM sys.objects AS o\r\nJOIN sys.columns AS c ON c.object_id = o.object_id;";

        private readonly UserSettings _settings;
        // Non-null while the query runs; the clock and its timer tell the status bar how long it has been running
        private CancellationTokenSource _cts;
        private Stopwatch _clock;
        private bool _actualAllowed; // The actual plan's run confirmed once: not asked again in this tab
        private readonly System.Windows.Forms.Timer _runningTimer = new System.Windows.Forms.Timer { Interval = 1000 };

        // The query, typed in the Query panel (hosted there by QueryPanel; disposed with the tab)
        public CodeTextBox Editor { get; }
        public string Server { get; private set; }
        // "" when no database was chosen (the login's default)
        public string Database { get; private set; }
        // The plan wanted: actual (the query runs) or estimated. The last run's is a new tab's (the setting "mode")
        public bool Actual { get; set; }
        public bool IsRunning => _cts != null;
        // The script the query was opened from or saved to last (the Query panel's Open and Save); null: none yet
        public string QueryFile { get; set; }

        // Get plan started or ended (the Query panel's button: Get plan or Stop)
        public event Action<ServerPlanView> RunningChanged;

        public override bool OwnConnection => true;

        public ServerPlanView(UserSettings settings, string connectionString, string server, string database, int timeout) : base(settings)
        {
            _settings = settings;
            Connect(connectionString, server, database, timeout);
            Actual = settings.GetBool("mode", false);
            Editor = new CodeTextBox
            {
                AcceptsTab = true, AllowDrop = true, BackColor = SystemColors.Window, BorderStyle = BorderStyle.None, DetectUrls = false,
                Dock = DockStyle.Fill, HideSelection = false, WordWrap = false, Visible = false, Font = Theme.CodeFont.ToFont(Theme.QuerySize),
                Text = settings.Get("query", DefaultQuery)
            };
            SyntaxHighlighter.Rehighlight(Editor, SyntaxLanguage.Sql);
            SyntaxHighlighter.AttachLiveHighlighting(Editor, SyntaxLanguage.Sql);
            _runningTimer.Tick += (s, e) => ShowRunning();
        }

        // The tab's connection (again from the Query panel's Connection): the tab is named after it (Origin, the plan's title on every run); the plan shown stays
        public void Connect(string connectionString, string server, string database, int timeout)
        {
            UseConnection(connectionString, server, database, timeout);
            Server = server;
            Database = database ?? "";
            Title = Origin;
        }

        // Runs the query and loads its plan; none for an empty query, the actual plan declined, stopped or failed (a message says why)
        // A script that failed on the way shows the plans received, then its error
        public async Task GetPlanAsync()
        {
            if (_cts != null) return;
            var query = Editor.Text;
            if (string.IsNullOrWhiteSpace(query))
            {
                XtraMessageBox.Show(this, "Query is empty.", "Get plan", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (Actual && !_actualAllowed && XtraMessageBox.Show(this,
                    "Actual plan mode executes the query on the server.\nData-modifying statements will really run.\n\nContinue?",
                    "Get plan", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                return;
            _actualAllowed |= Actual;

            _settings.Set("query", query);
            _settings.Set("mode", Actual);
            _settings.Save();

            var cts = _cts = new CancellationTokenSource();
            _clock = Stopwatch.StartNew();
            Editor.ReadOnly = true;
            ShowRunning();
            _runningTimer.Start();
            RunningChanged?.Invoke(this);
            string xml, error;
            try
            {
                (xml, error) = await PlanSource.GetPlanAsync(ConnectionString, query, Actual ? PlanMode.Actual : PlanMode.Estimated, CommandTimeout, cts.Token);
            }
            // Stopped (or the tab closed): whatever the stop threw (SqlClient throws more than one kind) is not told
            catch (Exception) when (cts.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                if (IsDisposed) return;
                Stopped();
                XtraMessageBox.Show(this, ex.Message, "Failed to get plan", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            finally
            {
                if (!IsDisposed && ReferenceEquals(cts, _cts)) Stopped();
            }
            if (!IsDisposed) await LoadPlanAsync(xml, Origin, null);
            if (error != null && !IsDisposed)
                XtraMessageBox.Show(this, error + "\n\nThe plans received are shown.", "Get plan", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        // Stops a running query (SqlCommand.Cancel); the editor is editable again once it has stopped
        public void Stop() => _cts?.Cancel();

        private void Stopped()
        {
            if (_cts == null) return;
            _cts.Dispose();
            _cts = null;
            _runningTimer.Stop();
            Editor.ReadOnly = false;
            RestoreStatus();
            RunningChanged?.Invoke(this);
        }

        private void ShowRunning() =>
            SetStatus("Getting the " + (Actual ? "actual" : "estimated") + " plan from " + Server + "...  " + Figures.Duration(_clock.ElapsedMilliseconds) + "  (Stop cancels it)");

        // A running query stops with the tab; the editor is not the view's child (the Query panel hosts it)
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _cts?.Cancel();
                _runningTimer.Dispose();
                Editor.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
