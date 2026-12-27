using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using ExecutionPlan.Core;
using ExecutionPlan.Render;

namespace ExecutionPlan.Viewer
{
    // Connection dialog, laid out as Management Studio's: a recent connection, its properties (Server lists local
    // instances and recent servers, Database the server's databases) and the Advanced options that matter here. One for every command that connects
    // Connect opens a connection and, when that works, remembers it and closes with it in ConnectionString, Server and
    // Database (the tab's name) and CommandTimeout (for every query over it)
    public sealed partial class ConnectForm : XtraForm
    {
        #region Fields and setup

        private readonly UserSettings _settings;
        private readonly ConnectionHistory _historyStore;

        // Non-null while a connection is being opened
        private CancellationTokenSource _cts;

        // Connect's own icon (the designer's): the button wears Cancel's while connecting
        private readonly DevExpress.Utils.Svg.SvgImage _connectImage;

        // The SQL login typed in User Name, kept while Windows authentication shows the Windows user there
        private string _sqlLogin = "";

        // Set while Recent Connections is refilled or set from the fields: its selection is then not the user's choice
        private bool _filling;

        public string ConnectionString { get; private set; }
        // The server as typed; the database chosen ("" when none was: all of them)
        public string Server { get; private set; }
        public string Database { get; private set; }
        public int CommandTimeout { get; private set; }

        // For the designer; the application opens the dialog over its settings
        public ConnectForm() : this(new UserSettings()) { }

        public ConnectForm(UserSettings settings)
        {
            InitializeComponent();
            _connectImage = _ok.ImageOptions.SvgImage;
            _settings = settings;
            _historyStore = new ConnectionHistory(settings);
            _status.Appearance.ForeColor = Theme.MutedText.ToColor();
            foreach (var header in new[] { _historyHeader, _connectionHeader, _optionsHeader })
                header.Appearance.ForeColor = Theme.MutedText.ToColor();
            AddEraser(_history, "Clear the recent connections");
            AddEraser(_database, "Clear the database: connect to the default one");
            LoadSettings();
            SetBusy(false, "");
            ActiveControl = _server;
        }

        // Shows the dialog with the command's icon and runs the command on the connection opened, nothing on Cancel
        public static void Open(IWin32Window owner, UserSettings settings, string icon, Action<ConnectForm> connected, string database = null)
        {
            using (var dlg = new ConnectForm(settings) { IconOptions = { SvgImage = Icons.Get(icon) } })
            {
                dlg.SuggestDatabase(database);
                if (dlg.ShowDialog(owner) == DialogResult.OK) connected(dlg);
            }
        }

        // An eraser button at the end of the editor; its ButtonClick tells it by the Glyph kind
        private static void AddEraser(ButtonEdit editor, string toolTip)
        {
            var eraser = new EditorButton(ButtonPredefines.Glyph) { ToolTip = toolTip };
            eraser.ImageOptions.SvgImage = Icons.Get(Icons.Eraser);
            eraser.ImageOptions.SvgImageSize = new Size(16, 16);
            editor.Properties.Buttons.Add(eraser);
        }

        #endregion

        #region Connect, Cancel

        // Connect; Cancel while connecting: that stops, the dialog stays open
        private void OnOkClick(object sender, EventArgs e)
        {
            if (_cts == null) { _ = ConnectAsync(); return; }
            _cts.Cancel();
            _status.Text = @"Cancelling...";
        }

        // Esc: Cancel while connecting, else the dialog closes
        protected override bool ProcessDialogKey(Keys keyData)
        {
            if (keyData != Keys.Escape) return base.ProcessDialogKey(keyData);
            if (_cts != null) OnOkClick(this, EventArgs.Empty);
            else { DialogResult = DialogResult.Cancel; Close(); }
            return true;
        }

        // Opens a connection with the properties as they are; when it works it is remembered (History, the settings) and the dialog closes
        private async Task ConnectAsync()
        {
            if (_cts != null || !ConnectionReady()) return;
            var connection = Current();
            var connectionString = Builder(withPassword: true).ConnectionString;
            _cts = new CancellationTokenSource();
            SetBusy(true, "Connecting to " + connection.Server + "...");
            try
            {
                await PlanSource.CheckConnectionAsync(connectionString, _cts.Token);
                if (IsDisposed) return;
                SetBusy(false, "Connected to " + connection.Server + ".");
                ConnectionString = connectionString;
                Server = connection.Server;
                Database = connection.Database;
                CommandTimeout = Spin(_timeout);
                _historyStore.Add(connection);
                SaveSettings();
                _settings.Save();
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (OperationCanceledException)
            {
                if (!IsDisposed) SetBusy(false, "Cancelled.");
            }
            catch (Exception ex)
            {
                if (IsDisposed) return;
                SetBusy(false, "The connection to " + connection.Server + " failed.");
                XtraMessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                _cts?.Dispose();
                _cts = null;
            }
        }

        // Closing the window while connecting stops that; the continuation checks IsDisposed
        private void OnFormClosing(object sender, FormClosingEventArgs e) => _cts?.Cancel();

        // While connecting the fields are locked and Connect turns into Cancel
        private void SetBusy(bool busy, string status)
        {
            UseWaitCursor = busy;
            _ok.Text = busy ? "Cancel" : "Connect";
            _ok.ImageOptions.SvgImage = busy ? Icons.Get(Icons.Cancel) : _connectImage;
            _props.Enabled = !busy;
            _options.Enabled = !busy;
            _status.Text = status;
        }

        #endregion

        #region Settings

        // The fields as the settings left them, the recent connections listed; the one they hold shown picked
        private void LoadSettings()
        {
            _server.Text = _settings.Get("server", "localhost");
            _auth.SelectedIndex = Math.Max(0, Math.Min(_auth.Properties.Items.Count - 1, _settings.GetInt("auth", 0)));
            _sqlLogin = _settings.Get("login");
            _login.Text = _sqlLogin;
            _database.Text = _settings.Get("database");
            _encrypt.SelectedIndex = _settings.GetBool("encrypt", false) ? 1 : 0;
            _trustCert.Checked = _settings.GetBool("trustCert", true);
            SetSpin(_timeout, _settings.GetInt("timeout", 60));
            SetSpin(_connectTimeout, _settings.GetInt("connectTimeout", 10));
            _multiSubnet.Checked = _settings.GetBool("multiSubnet", false);
            _readOnlyIntent.Checked = _settings.GetBool("readOnlyIntent", false);
            var remembered = _historyStore.All.FirstOrDefault(c => c.SameAs(Current()));
            if (remembered != null && remembered.RememberPassword) { _password.Text = remembered.Password; _rememberPassword.Checked = true; }
            UpdateAuthState();
            FillHistory();
            ShowRemembered();
        }

        // A database the caller knows (a deadlock's) over the last one chosen; a recent connection to it shown picked
        private void SuggestDatabase(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return;
            _database.Text = name;
            ShowRemembered();
        }

        private static int Spin(SpinEdit box) => Convert.ToInt32(box.Value);

        private static void SetSpin(SpinEdit box, int value) =>
            box.Value = Math.Max(box.Properties.MinValue, Math.Min(box.Properties.MaxValue, value));

        // Into the settings, unsaved: the caller saves them
        private void SaveSettings()
        {
            _settings.Set("server", _server.Text.Trim());
            _settings.Set("auth", _auth.SelectedIndex);
            _settings.Set("login", _sqlLogin);
            _settings.Set("database", _database.Text.Trim());
            _settings.Set("encrypt", _encrypt.SelectedIndex == 1);
            _settings.Set("trustCert", _trustCert.Checked);
            _settings.Set("timeout", Spin(_timeout));
            _settings.Set("connectTimeout", Spin(_connectTimeout));
            _settings.Set("multiSubnet", _multiSubnet.Checked);
            _settings.Set("readOnlyIntent", _readOnlyIntent.Checked);
        }

        #endregion

        #region The connection

        private ServerAuth Auth => (ServerAuth)Math.Max(0, _auth.SelectedIndex);

        private static bool UsesLogin(ServerAuth auth) => auth == ServerAuth.SqlServer || auth == ServerAuth.EntraPassword;

        private void OnAuthChanged(object sender, EventArgs e) => UpdateAuthState();

        // User Name and Password only for a login of its own; Windows authentication shows the Windows user, greyed
        private void UpdateAuthState()
        {
            var login = UsesLogin(Auth);
            if (!login && _login.Enabled) _sqlLogin = _login.Text.Trim();
            _login.Enabled = login;
            _login.Text = login ? _sqlLogin : Auth == ServerAuth.Windows ? Environment.UserDomainName + "\\" + Environment.UserName : "";
            _password.Enabled = login;
            _rememberPassword.Enabled = login;
        }

        // What the properties say, as History keeps it
        private SavedConnection Current()
        {
            if (_login.Enabled) _sqlLogin = _login.Text.Trim();
            var c = new SavedConnection
            {
                Server = _server.Text.Trim(), Auth = Auth, Login = UsesLogin(Auth) ? _sqlLogin : "", Database = _database.Text.Trim(),
                Encrypt = _encrypt.SelectedIndex == 1, TrustCertificate = _trustCert.Checked,
                MultiSubnet = _multiSubnet.Checked, ReadOnlyIntent = _readOnlyIntent.Checked,
                CommandTimeout = Spin(_timeout), ConnectTimeout = Spin(_connectTimeout),
                RememberPassword = UsesLogin(Auth) && _rememberPassword.Checked
            };
            if (c.RememberPassword) c.Password = _password.Text;
            return c;
        }

        private void Apply(SavedConnection c)
        {
            _server.Text = c.Server;
            _sqlLogin = c.Login;
            if (_auth.SelectedIndex == (int)c.Auth) UpdateAuthState(); else _auth.SelectedIndex = (int)c.Auth;
            if (UsesLogin(c.Auth)) _login.Text = c.Login;
            _password.Text = c.RememberPassword ? c.Password : "";
            _rememberPassword.Checked = c.RememberPassword;
            _database.Text = c.Database;
            _encrypt.SelectedIndex = c.Encrypt ? 1 : 0;
            _trustCert.Checked = c.TrustCertificate;
            _multiSubnet.Checked = c.MultiSubnet;
            _readOnlyIntent.Checked = c.ReadOnlyIntent;
            SetSpin(_timeout, c.CommandTimeout);
            SetSpin(_connectTimeout, c.ConnectTimeout);
        }

        private SqlConnectionStringBuilder Builder(bool withPassword)
        {
            var b = new SqlConnectionStringBuilder
            {
                DataSource = _server.Text.Trim(),
                ApplicationName = PlanSource.ApplicationName,
                ConnectTimeout = Spin(_connectTimeout),
                Encrypt = _encrypt.SelectedIndex == 1,
                TrustServerCertificate = _trustCert.Checked,
                MultiSubnetFailover = _multiSubnet.Checked,
                ApplicationIntent = _readOnlyIntent.Checked ? ApplicationIntent.ReadOnly : ApplicationIntent.ReadWrite,
                MultipleActiveResultSets = false
            };
            if (_database.Text.Trim().Length > 0) b.InitialCatalog = _database.Text.Trim();
            switch (Auth)
            {
                case ServerAuth.Windows:
                    b.IntegratedSecurity = true;
                    break;
                case ServerAuth.SqlServer:
                    b.UserID = _login.Text.Trim();
                    if (withPassword) b.Password = _password.Text;
                    break;
                case ServerAuth.EntraPassword:
                    b.Authentication = SqlAuthenticationMethod.ActiveDirectoryPassword;
                    b.UserID = _login.Text.Trim();
                    if (withPassword) b.Password = _password.Text;
                    break;
                case ServerAuth.EntraIntegrated:
                    b.Authentication = SqlAuthenticationMethod.ActiveDirectoryIntegrated;
                    break;
            }
            return b;
        }

        // The properties can be used: a server named
        private bool ConnectionReady()
        {
            if (!string.IsNullOrWhiteSpace(_server.Text)) return true;
            XtraMessageBox.Show(this, "Server name is required.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }

        #endregion

        #region History

        private void ClearHistory()
        {
            var count = _historyStore.All.Count;
            if (count == 0) return;
            var answer = XtraMessageBox.Show(this, "Remove all " + count + " recent connection" + (count == 1 ? "" : "s") + "?\n(Passwords remembered for them are removed too.)",
                Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
            if (answer != DialogResult.Yes) return;
            _historyStore.Clear();
            FillHistory();
        }

        // Recent Connections' list, nothing picked; an empty one says so in the field
        private void FillHistory()
        {
            var all = _historyStore.All;
            _filling = true;
            _history.Properties.Items.BeginUpdate();
            try
            {
                _history.Properties.Items.Clear();
                foreach (var c in all) _history.Properties.Items.Add(new ImageComboBoxItem(c.Caption, c));
                _history.EditValue = null;
            }
            finally { _history.Properties.Items.EndUpdate(); _filling = false; }
            _history.Properties.NullValuePrompt = all.Count == 0 ? "No recent connections" : "Pick one to fill the fields below";
            // Server's list: this machine's instances, then the servers of History
            var servers = _localServers.Concat(all.Select(c => c.Server)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if (!_server.Properties.Items.Cast<object>().Select(o => o.ToString()).SequenceEqual(servers))
            {
                var text = _server.Text;
                _server.Properties.Items.Clear();
                _server.Properties.Items.AddRange(servers);
                _server.Text = text;
            }
        }

        // The SQL Server instances installed on this machine (".", ".\NAME"), read once from the registry
        private readonly string[] _localServers = ServerBrowser.Local().Select(s => s.Server).ToArray();

        private SavedConnection PickedHistory => _history.EditValue as SavedConnection;

        // The connection the fields hold (at the start, a database suggested), shown picked when it is a recent one
        private void ShowRemembered()
        {
            var current = Current();
            _filling = true;
            try { _history.EditValue = _history.Properties.Items.Cast<ImageComboBoxItem>().Select(i => i.Value).OfType<SavedConnection>().FirstOrDefault(c => c.SameAs(current)); }
            finally { _filling = false; }
        }

        // A connection picked (the list, or the arrow keys on the closed field) fills the fields below
        private void OnHistoryPicked(object sender, EventArgs e)
        {
            if (!_filling && PickedHistory != null) Apply(PickedHistory);
        }

        // The eraser beside the list: every recent connection forgotten, after a yes
        private void OnHistoryButtonClick(object sender, ButtonPressedEventArgs e)
        {
            if (e.Button.Kind == ButtonPredefines.Glyph) ClearHistory();
        }

        // Delete on the closed field: the connection it shows out of the list
        private void OnHistoryKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != Keys.Delete || _history.IsPopupOpen || PickedHistory == null) return;
            _historyStore.Remove(PickedHistory);
            FillHistory();
            e.Handled = true;
        }

        #endregion

        #region Database Name's list

        // The databases of each server and sign-in that were read (the key: the connection string without a database)
        private readonly Dictionary<string, string[]> _databases = new Dictionary<string, string[]>();

        // The read under way: a newer one (another server, another sign-in) cancels it
        private CancellationTokenSource _databaseRead;
        private string _databaseReadKey;

        // A server was picked: the database named goes if the server's list, once read, has none of that name
        private bool _dropMissingDatabase;

        // Server picked from the list: its databases are read at once, quietly, to be ready when the list drops down; a database it does not have (the previous server's) goes
        private void OnServerPicked(object sender, EventArgs e)
        {
            _dropMissingDatabase = true;
            _ = ReadDatabasesAsync(showPopup: false);
        }

        // Database named, when the server picked does not have it: none (the login's default)
        private void DropMissingDatabase(string[] names)
        {
            if (!_dropMissingDatabase) return;
            _dropMissingDatabase = false;
            var name = _database.Text.Trim();
            if (name.Length > 0 && !names.Contains(name, StringComparer.OrdinalIgnoreCase)) _database.EditValue = null;
        }

        // The eraser beside the field: no database named, the login's default one used
        private void OnDatabaseButtonClick(object sender, ButtonPressedEventArgs e)
        {
            if (e.Button.Kind == ButtonPredefines.Glyph) _database.EditValue = null;
        }

        // The list drops down: the databases of the server the properties name, read now unless they were already
        private void OnDatabaseQueryPopUp(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (_server.Text.Trim().Length == 0) return;
            if (_databases.TryGetValue(DatabaseKey(), out var names)) { SetDatabaseItems(names); return; }
            SetDatabaseItems(Array.Empty<string>());
            _database.Properties.NullValuePrompt = @"Reading the databases...";
            _ = ReadDatabasesAsync(showPopup: true);
        }

        // The connection without a database: the server and the sign-in a list belongs to
        private string DatabaseKey()
        {
            var b = Builder(withPassword: true);
            b.Remove("Initial Catalog");
            return b.ConnectionString;
        }

        // Reads the databases the login can open, off the UI thread; an error leaves the list empty and says why in the hint (any name can still be typed)
        private async Task ReadDatabasesAsync(bool showPopup)
        {
            if (_server.Text.Trim().Length == 0) return;
            var key = DatabaseKey();
            if (_databases.TryGetValue(key, out var known)) { DropMissingDatabase(known); if (showPopup) SetDatabaseItems(known); return; }
            if (key == _databaseReadKey) return; // Already being read
            _databaseRead?.Cancel();
            var cts = _databaseRead = new CancellationTokenSource();
            _databaseReadKey = key;
            string[] names = null;
            string error = null;
            try { names = await PlanSource.GetDatabasesAsync(key, cts.Token); }
            catch (OperationCanceledException) { return; }
            catch (Exception ex) { error = ex.Message; }
            finally
            {
                if (ReferenceEquals(_databaseRead, cts)) { _databaseRead = null; _databaseReadKey = null; }
                cts.Dispose();
            }
            if (IsDisposed) return;
            if (names != null) _databases[key] = names;
            if (key != DatabaseKey()) return; // The properties moved on meanwhile
            if (names != null) DropMissingDatabase(names);
            else _dropMissingDatabase = false; // Not read: the name stays
            _database.Properties.NullValuePrompt = error == null ? "<default>" : "<default>   (databases not read: " + FirstLine(error) + ")";
            SetDatabaseItems(names ?? Array.Empty<string>());
            if (showPopup && names != null && _database.ContainsFocus) { _database.ClosePopup(); _database.ShowPopup(); } // The list it opened empty, filled
        }

        private static string FirstLine(string text)
        {
            var i = text.IndexOfAny(new[] { '\r', '\n' });
            return i < 0 ? text : text.Substring(0, i);
        }

        private void SetDatabaseItems(string[] names)
        {
            if (_database.Properties.Items.Cast<object>().Select(o => o.ToString()).SequenceEqual(names)) return;
            var text = _database.Text;
            _database.Properties.Items.BeginUpdate();
            try
            {
                _database.Properties.Items.Clear();
                _database.Properties.Items.AddRange(names);
            }
            finally { _database.Properties.Items.EndUpdate(); }
            _database.Text = text;
        }

        #endregion
    }
}
