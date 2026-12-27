using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace ExecutionPlan.Viewer
{
    // How the connection dialog signs in
    public enum ServerAuth
    {
        Windows = 0,
        SqlServer = 1,
        EntraPassword = 2,
        EntraIntegrated = 3
    }

    // A connection the dialog made, as History lists it. The password is kept only when asked for (Remember Password), encrypted for the Windows user (DPAPI)
    public sealed class SavedConnection
    {
        public string Server = "";
        public ServerAuth Auth;
        public string Login = "";
        public string Database = "";
        public bool Encrypt; // Encrypt: Mandatory (true) or Optional
        public bool TrustCertificate = true;
        public bool MultiSubnet, ReadOnlyIntent;
        public int CommandTimeout = 60, ConnectTimeout = 10; // Seconds
        public bool RememberPassword;
        public string ProtectedPassword = ""; // base64 of the DPAPI-protected password, empty when not remembered

        // The caption in History: the server, the database and who signs in, as Management Studio lists them
        public string Caption =>
            Server + ", " + (Database.Length > 0 ? Database : "<default>") + " (" + Who + ")";

        public string Who => Auth == ServerAuth.Windows ? Environment.UserDomainName + "\\" + Environment.UserName
            : Auth == ServerAuth.EntraIntegrated ? "Entra integrated" : Login;

        // The same server and database signed in the same way: one entry in History
        public bool SameAs(SavedConnection other) =>
            string.Equals(Server, other.Server, StringComparison.OrdinalIgnoreCase) && Auth == other.Auth
            && string.Equals(Auth == ServerAuth.Windows || Auth == ServerAuth.EntraIntegrated ? "" : Login,
                other.Auth == ServerAuth.Windows || other.Auth == ServerAuth.EntraIntegrated ? "" : other.Login, StringComparison.OrdinalIgnoreCase)
            && string.Equals(Database, other.Database, StringComparison.OrdinalIgnoreCase);

        public string Password
        {
            get
            {
                if (ProtectedPassword.Length == 0) return "";
                try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(ProtectedPassword), null, DataProtectionScope.CurrentUser)); }
                catch (Exception ex) when (ex is CryptographicException || ex is FormatException) { return ""; } // Another user's, or damaged
            }
            set =>
                ProtectedPassword = string.IsNullOrEmpty(value) ? ""
                    : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(value), null, DataProtectionScope.CurrentUser));
        }

        // One line in the settings: the fields escaped and separated by tabs
        internal string Serialize() => string.Join("\t", new[]
        {
            Server, ((int)Auth).ToString(), Login, Database, Encrypt ? "1" : "0", TrustCertificate ? "1" : "0",
            RememberPassword ? "1" : "0", ProtectedPassword,
            MultiSubnet ? "1" : "0", ReadOnlyIntent ? "1" : "0", CommandTimeout.ToString(), ConnectTimeout.ToString()
        }.Select(Uri.EscapeDataString));

        internal static SavedConnection Parse(string line)
        {
            var f = line.Split('\t').Select(Uri.UnescapeDataString).ToArray();
            if (f.Length < 8 || f[0].Length == 0) return null;
            int.TryParse(f[1], out var auth);
            var c = new SavedConnection
            {
                Server = f[0], Auth = Enum.IsDefined(typeof(ServerAuth), auth) ? (ServerAuth)auth : ServerAuth.Windows,
                Login = f[2], Database = f[3], Encrypt = f[4] == "1", TrustCertificate = f[5] == "1",
                RememberPassword = f[6] == "1", ProtectedPassword = f[7]
            };
            if (f.Length < 12) return c; // Saved before the options were kept
            c.MultiSubnet = f[8] == "1";
            c.ReadOnlyIntent = f[9] == "1";
            if (int.TryParse(f[10], out var command)) c.CommandTimeout = command;
            if (int.TryParse(f[11], out var connect)) c.ConnectTimeout = connect;
            return c;
        }
    }

    // History of the connection dialog: the recent connections, newest first, in the settings
    public sealed class ConnectionHistory
    {
        public const string Key = "connections.recent";
        public const int MaxRecent = 20;

        private readonly UserSettings _settings;

        public ConnectionHistory(UserSettings settings) { _settings = settings ?? new UserSettings(); }

        public IReadOnlyList<SavedConnection> All =>
            _settings.Get(Key).Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(SavedConnection.Parse).Where(c => c != null).ToList();

        // Puts the connection at the top (in place of the same one: SameAs), keeps the newest MaxRecent and saves
        public void Add(SavedConnection connection) =>
            Save(new[] { connection }.Concat(All.Where(c => !c.SameAs(connection))).Take(MaxRecent));

        public void Remove(SavedConnection connection) => Save(All.Where(c => !c.SameAs(connection)));

        // Forgets every connection (and every remembered password with them)
        public void Clear() => Save(Enumerable.Empty<SavedConnection>());

        private void Save(IEnumerable<SavedConnection> list)
        {
            _settings.Set(Key, string.Join("\n", list.Select(c => c.Serialize())));
            _settings.Save();
        }
    }
}
