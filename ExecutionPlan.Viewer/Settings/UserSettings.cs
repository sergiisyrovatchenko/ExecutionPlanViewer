using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace ExecutionPlan.Viewer
{
    // Tiny key=value store in ExecutionPlan.Viewer.settings in the DataFolder, values in base64 so they can contain anything
    // Saving merges: the file is read again and only the keys changed here are written, so two instances keep each other's
    // changes; a named mutex keeps two saves from interleaving; a temp file and File.Replace, so a crash cannot leave a
    // truncated file; one that could not be read (locked by the other instance) is never overwritten with an empty set
    public sealed class UserSettings
    {
        // The exe's name with .settings: ExecutionPlan.Viewer.exe keeps ExecutionPlan.Viewer.settings
        private static readonly string FileName = Path.GetFileNameWithoutExtension(System.Windows.Forms.Application.ExecutablePath) + ".settings";

        private readonly string _filePath;
        private readonly Dictionary<string, string> _values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _dirty = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // In-memory settings that are never saved (tests, tools)
        public UserSettings() : this(null) { }

        private UserSettings(string filePath) { _filePath = filePath; }

        // The application's settings, one for all its windows: with a copy each, a window wrote its old list of recent files
        // over the one another had saved, and did not save a choice that was still its own old value
        public static UserSettings Shared => SharedOnce.Value;
        private static readonly Lazy<UserSettings> SharedOnce = new Lazy<UserSettings>(Load);

        // Read from the settings file (none yet: empty, the defaults)
        private static UserSettings Load()
        {
            var s = new UserSettings(ChooseFile());
            ReadInto(s._filePath, s._values);
            return s;
        }

        // Where the application writes what it keeps (settings, JIT profile): its own folder, as it is portable, or per
        // user %LOCALAPPDATA%\ExecutionPlanViewer when that cannot be written (Program Files). Decided once per process
        internal static string DataFolder => DataFolderOnce.Value;

        private static readonly Lazy<string> DataFolderOnce = new Lazy<string>(() =>
        {
            var exeDir = AppDomain.CurrentDomain.BaseDirectory;
            if (CanWrite(exeDir)) return exeDir;
            var local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ExecutionPlanViewer");
            try { Directory.CreateDirectory(local); }
            catch (IOException ex) { Log("creating " + local, ex); }
            catch (UnauthorizedAccessException ex) { Log("creating " + local, ex); }
            return local;
        });

        // The settings file in the data folder; in %LOCALAPPDATA% it is seeded once from a file shipped next to the exe
        private static string ChooseFile()
        {
            var portable = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, FileName);
            var file = Path.Combine(DataFolder, FileName);
            if (string.Equals(file, portable, StringComparison.OrdinalIgnoreCase)) return file;
            try { if (!File.Exists(file) && File.Exists(portable)) File.Copy(portable, file); }
            catch (IOException ex) { Log("seeding " + file, ex); }
            catch (UnauthorizedAccessException ex) { Log("seeding " + file, ex); }
            return file;
        }

        private static bool CanWrite(string dir)
        {
            try
            {
                using (new FileStream(Path.Combine(dir, Guid.NewGuid().ToString("N") + ".tmp"), FileMode.CreateNew, FileAccess.Write,
                    FileShare.None, 1, FileOptions.DeleteOnClose)) { }
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        // Reads the file into target; true when it was read (or does not exist), false when it could not be
        private static bool ReadInto(string filePath, Dictionary<string, string> target)
        {
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    if (!File.Exists(filePath)) return true;
                    foreach (var line in File.ReadAllLines(filePath))
                    {
                        var i = line.IndexOf('=');
                        if (i <= 0) continue;
                        var key = line.Substring(0, i);
                        var val = line.Substring(i + 1);
                        try { target[key] = Encoding.UTF8.GetString(Convert.FromBase64String(val)); }
                        catch (FormatException) { }
                    }
                    return true;
                }
                catch (IOException) when (attempt < 3) { Thread.Sleep(50); } // The other instance is writing it right now
                catch (IOException ex) { Log("reading " + filePath, ex); return false; }
                catch (UnauthorizedAccessException ex) { Log("reading " + filePath, ex); return false; }
            }
        }

        public void Save()
        {
            if (_filePath == null || _dirty.Count == 0) return;
            Mutex mutex;
            try { mutex = new Mutex(false, MutexName(_filePath)); }
            catch (UnauthorizedAccessException ex) { Log("locking " + _filePath, ex); Write(); return; } // Another user's instance made it: save unguarded, as before
            using (mutex)
            {
                try
                {
                    if (!mutex.WaitOne(2000)) { Log("saving " + _filePath, new TimeoutException("Another instance holds the settings file.")); return; } // Kept dirty: the next save writes it
                }
                catch (AbandonedMutexException) { } // The other instance died while saving: the mutex is ours now
                try { Write(); }
                finally { mutex.ReleaseMutex(); }
            }
        }

        private void Write()
        {
            var temp = _filePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                // What is on disk now (another instance may have saved since we loaded), with our changes on top
                var merged = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                if (!ReadInto(_filePath, merged)) return; // Unreadable right now: better to keep the file than to replace it with less
                foreach (var key in _dirty) merged[key] = _values[key];

                var sb = new StringBuilder();
                foreach (var kv in merged)
                    sb.Append(kv.Key).Append('=').Append(Convert.ToBase64String(Encoding.UTF8.GetBytes(kv.Value))).AppendLine();

                File.WriteAllText(temp, sb.ToString());
                if (File.Exists(_filePath)) File.Replace(temp, _filePath, null);
                else File.Move(temp, _filePath);

                foreach (var kv in merged) _values[kv.Key] = kv.Value; // Adopt the other instance's changes too
                _dirty.Clear();
            }
            catch (IOException ex) { Log("saving " + _filePath, ex); }
            catch (UnauthorizedAccessException ex) { Log("saving " + _filePath, ex); }
            finally
            {
                try { File.Delete(temp); } // Left over only when the write failed
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        // One mutex per settings file for all sessions on the machine: the path folded into a name (it cannot have a '\')
        private static string MutexName(string filePath)
        {
            var hash = 2166136261u; // FNV-1a: stable across processes and bitness, unlike string.GetHashCode
            foreach (var c in filePath.ToUpperInvariant()) hash = (hash ^ c) * 16777619u;
            return @"Global\ExecutionPlan.Viewer.settings." + hash.ToString("x8", CultureInfo.InvariantCulture);
        }

        private static void Log(string what, Exception ex) => Program.Trace("settings  " + what + ": " + ex.GetType().Name + ": " + ex.Message);

        public string Get(string key, string defaultValue = "") =>
            _values.TryGetValue(key, out var v) ? v : defaultValue;

        public int GetInt(string key, int defaultValue) =>
            int.TryParse(Get(key, null), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : defaultValue;

        public void Set(string key, int value) => Set(key, value.ToString(CultureInfo.InvariantCulture));

        // A flag, kept as "1" / "0"; anything else (or none) is the default
        public bool GetBool(string key, bool defaultValue)
        {
            var v = Get(key, null);
            return v == "1" || (v != "0" && defaultValue);
        }

        public void Set(string key, bool value) => Set(key, value ? "1" : "0");

        public void Set(string key, string value)
        {
            value = value ?? "";
            if (_values.TryGetValue(key, out var old) && old == value) return;
            _values[key] = value;
            _dirty.Add(key);
        }
    }
}
