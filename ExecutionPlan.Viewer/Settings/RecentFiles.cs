using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace ExecutionPlan.Viewer
{
    // Plan files opened last, newest first, at most Max (the Overview's "Recent files"), in the settings: "recent.files",
    // a full path per line with the time after a '|', which no path holds, and "|deadlock" after a deadlock graph's
    // A file is remembered once it opened (not one that failed to parse) or was saved; one that no longer
    // exists stays until it is clicked or removed (a disconnected drive comes back)
    public sealed class RecentFiles
    {
        public const string Key = "recent.files";
        public const int Max = 15;

        private readonly UserSettings _settings;

        public RecentFiles(UserSettings settings) { _settings = settings ?? new UserSettings(); }

        // Raised after the list changed
        public event Action Changed;

        // The files with the time each was opened, newest first
        public IReadOnlyList<RecentFile> Entries =>
            _settings.Get(Key).Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(f => f.Trim()).Where(f => f.Length > 0).Select(RecentFile.Parse).ToList();

        // The files, newest first
        public IReadOnlyList<string> Files => Entries.Select(e => e.Path).ToList();

        // Puts path at the top (once), opened now. Not written to disk: the caller saves once for all it opens
        public void Add(string path, bool deadlock = false) => Add(path, DateTime.UtcNow, deadlock);

        public void Add(string path, DateTime openedUtc, bool deadlock = false)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            string full;
            try { full = Path.GetFullPath(path); }
            catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException) { return; }
            var files = Entries.Where(f => !string.Equals(f.Path, full, StringComparison.OrdinalIgnoreCase)).ToList();
            files.Insert(0, new RecentFile(full, openedUtc, deadlock));
            Set(files.Take(Max));
        }

        // Takes path out of the list and saves
        public void Remove(string path)
        {
            var files = Entries.ToList();
            if (files.RemoveAll(f => string.Equals(f.Path, path, StringComparison.OrdinalIgnoreCase)) == 0) return;
            Set(files);
            _settings.Save();
        }

        // Empties the list and saves
        public void Clear()
        {
            if (Entries.Count == 0) return;
            Set(Enumerable.Empty<RecentFile>());
            _settings.Save();
        }

        private void Set(IEnumerable<RecentFile> files)
        {
            _settings.Set(Key, string.Join("\n", files.Select(f => f.ToString())));
            Changed?.Invoke();
        }
    }

    // File of the list: full path and the time it was opened (UTC; null for one listed before times were kept)
    public sealed class RecentFile
    {
        private const char TimeMark = '|';
        private const string DeadlockMark = "|deadlock";

        public RecentFile(string path, DateTime? openedUtc, bool deadlock = false) { Path = path; OpenedUtc = openedUtc; IsDeadlock = deadlock; }

        public string Path { get; }
        public DateTime? OpenedUtc { get; }

        // A deadlock graph, never compared: an .xml one does not tell it by its name
        public bool IsDeadlock { get; }

        // "path|2026-12-10T14:31:00.0000000Z", or the path alone; "|deadlock" after either for a deadlock graph
        public static RecentFile Parse(string line)
        {
            var deadlock = line.EndsWith(DeadlockMark, StringComparison.Ordinal);
            if (deadlock) line = line.Substring(0, line.Length - DeadlockMark.Length);
            var mark = line.LastIndexOf(TimeMark);
            if (mark > 0 && DateTime.TryParse(line.Substring(mark + 1), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var opened))
                return new RecentFile(line.Substring(0, mark), opened.ToUniversalTime(), deadlock);
            return new RecentFile(line, null, deadlock);
        }

        // When a file was opened, as the recent list says it: "Just now", "5 min ago", "2 h ago" (the same day),
        // "Yesterday, 17:42", "3 days ago" (within a week), "9 Dec" (this year), "9 Dec 2025". Local times
        public static string When(DateTime opened, DateTime now)
        {
            var culture = CultureInfo.InvariantCulture;
            var ago = now - opened;
            if (ago < TimeSpan.FromMinutes(1)) return "Just now";
            if (ago < TimeSpan.FromHours(1)) return ((int)ago.TotalMinutes).ToString(culture) + " min ago";
            var days = (now.Date - opened.Date).Days;
            if (days == 0) return ((int)ago.TotalHours).ToString(culture) + " h ago";
            if (days == 1) return "Yesterday, " + opened.ToString("HH:mm", culture);
            if (days < 7) return days.ToString(culture) + " days ago";
            return opened.ToString(opened.Year == now.Year ? "d MMM" : "d MMM yyyy", culture);
        }

        public override string ToString() =>
            (OpenedUtc == null ? Path : Path + TimeMark + OpenedUtc.Value.ToString("o", CultureInfo.InvariantCulture)) + (IsDeadlock ? DeadlockMark : "");
    }
}
