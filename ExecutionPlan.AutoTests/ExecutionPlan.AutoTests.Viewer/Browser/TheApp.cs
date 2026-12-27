using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace ExecutionPlan.Tests
{
    internal static class AppUnderTest
    {
        // Newest ExecutionPlan.Viewer.exe of Bin\ (Release) and Bin\Debug\; inconclusive without one
        public static string ViewerExe()
        {
            var bin = Path.Combine(Path.GetDirectoryName(Samples.Dir), "Bin");
            var exe = new[] { bin, Path.Combine(bin, "Debug") }.Select(d => Path.Combine(d, "ExecutionPlan.Viewer.exe")).Where(File.Exists)
                .OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
            if (exe == null) Assert.Inconclusive("ExecutionPlan.Viewer.exe not found under " + bin + ": build the solution first");
            return exe;
        }
    }

    // Real application started on a plan with --trace-startup: its marks (milliseconds since the process started;
    // "diagram shown" when the first diagram is on screen) and other lines are read from its log. Dispose asks its
    // windows to close and kills it if they do not; the settings it saves on close go to the exe's folder
    internal sealed class TheApp : IDisposable
    {
        private readonly Process _process;
        private readonly string _log;

        // "--new-instance" (default) is a process of its own, never handing its plan to an application the user has
        // open; "--instance=name" joins the group of that name
        public TheApp(string sample, string instance = "--new-instance")
        {
            var dir = Path.Combine(Path.GetTempPath(), "ExecutionPlan.Tests");
            Directory.CreateDirectory(dir);
            _log = Path.Combine(dir, "startup-" + Guid.NewGuid().ToString("N") + ".log");
            var exe = AppUnderTest.ViewerExe();
            _process = Process.Start(new ProcessStartInfo(exe, instance + " --trace-startup \"--log=" + _log + "\" \"" + Samples.PathOf(sample) + "\"") { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe) });
        }

        public Process Process => _process;

        // Lines of the log so far that start with prefix, without it and the spaces after it
        public List<string> LogLines(string prefix)
        {
            var lines = new List<string>();
            try
            {
                using (var stream = new FileStream(_log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var reader = new StreamReader(stream))
                    for (var line = reader.ReadLine(); line != null; line = reader.ReadLine())
                        if (line.StartsWith(prefix, StringComparison.Ordinal)) lines.Add(line.Substring(prefix.Length).TrimStart());
            }
            catch (IOException) { /* not written yet */ }
            return lines;
        }

        // Startup marks so far: (milliseconds since the process started, what)
        public List<KeyValuePair<int, string>> Marks()
        {
            var marks = new List<KeyValuePair<int, string>>();
            try
            {
                using (var stream = new FileStream(_log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var reader = new StreamReader(stream))
                    for (var line = reader.ReadLine(); line != null; line = reader.ReadLine())
                    {
                        if (!line.StartsWith("startup", StringComparison.Ordinal)) continue;
                        var rest = line.Substring("startup".Length).TrimStart();
                        var ms = rest.IndexOf(" ms", StringComparison.Ordinal);
                        if (ms > 0 && int.TryParse(rest.Substring(0, ms).Trim(), out var at)) marks.Add(new KeyValuePair<int, string>(at, rest.Substring(ms + 3).Trim()));
                    }
            }
            catch (IOException) { /* not written yet */ }
            return marks;
        }

        // Waits for a mark that starts with what; fails the test after seconds
        public KeyValuePair<int, string> WaitFor(string what, int seconds = 30)
        {
            var until = DateTime.UtcNow.AddSeconds(seconds);
            while (DateTime.UtcNow < until)
            {
                if (_process.HasExited) Assert.Fail("ExecutionPlan.Viewer.exe exited with code " + _process.ExitCode + " before \"" + what + "\"");
                var hit = Marks().FirstOrDefault(m => m.Value.StartsWith(what, StringComparison.Ordinal));
                if (hit.Value != null) return hit;
                Thread.Sleep(20);
            }
            Assert.Fail("No \"" + what + "\" mark in " + seconds + " s; the marks: " + string.Join(" | ", Marks().Select(m => m.Key + " ms " + m.Value)));
            return default(KeyValuePair<int, string>);
        }

        // Visible windows titled "Execution Plan Viewer"
        public int WindowCount => Windows(_process.Id).Count(h => { var title = new System.Text.StringBuilder(64); GetWindowText(h, title, 64); return title.ToString() == "Execution Plan Viewer"; });

        // Visible top-level windows of the process
        private static List<IntPtr> Windows(int processId)
        {
            var windows = new List<IntPtr>();
            EnumWindows((h, p) =>
            {
                GetWindowThreadProcessId(h, out var id);
                if (id == processId && IsWindowVisible(h)) windows.Add(h);
                return true;
            }, IntPtr.Zero);
            return windows;
        }

        private delegate bool EnumProc(IntPtr window, IntPtr parameter);
        [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc callback, IntPtr parameter);
        [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern int GetWindowThreadProcessId(IntPtr window, out int processId);
        [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
        [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool PostMessage(IntPtr window, int message, IntPtr w, IntPtr l);
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] private static extern int GetWindowText(IntPtr window, System.Text.StringBuilder text, int max);

        public void Dispose()
        {
            try
            {
                if (!_process.HasExited)
                {
                    // Every window it has open (a tab dragged out, a start without a plan open more), as the user closes them: the process ends with the last one
                    foreach (var window in Windows(_process.Id)) PostMessage(window, 0x0010 /* WM_CLOSE */, IntPtr.Zero, IntPtr.Zero);
                    if (!_process.WaitForExit(10000)) _process.Kill();
                }
            }
            catch (InvalidOperationException) { /* gone already */ }
            _process.Dispose();
            try { File.Delete(_log); } catch (IOException) { }
        }
    }
}
