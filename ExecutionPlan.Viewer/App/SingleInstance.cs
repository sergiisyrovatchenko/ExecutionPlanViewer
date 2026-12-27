using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace ExecutionPlan.Viewer
{
    // One process per user, Windows session and copy of the application, as browsers do: a later start hands its files
    // to the running one (new tabs in its last active window; no files: a new window) and ends. All windows are then of
    // one process, so a tab can be dragged between them (MainForm, OuterFormCreating)
    // The first process owns a named mutex and listens on a named pipe, a later one writes its request there and waits
    // for "ok"; without a connection in 3 s it goes on as a process of its own
    // Both names come from the exe's folder (two portable copies are two applications) and an optional group for the
    // tests (--instance=name)
    internal static class SingleInstance
    {
        private const int ConnectTimeoutMs = 3000;
        private static Mutex _mutex;
        private static string _name;

        // Mutex is "Local\" + this name, the pipe the name itself. The session is in it: a mutex is per session, a pipe is not (one user in two sessions of a terminal server)
        private static string NameFor(string group)
        {
            var key = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\').ToUpperInvariant() + "|" + (group ?? "");
            using (var sha = SHA256.Create())
            {
                var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(key));
                int session;
                using (var self = System.Diagnostics.Process.GetCurrentProcess()) session = self.SessionId;
                return "ExecutionPlanViewer-" + Environment.UserName + "-" + session + "-" + BitConverter.ToString(hash, 0, 8).Replace("-", "");
            }
        }

        // True when this process is the first of the group (it owns the mutex from now on and should Listen)
        public static bool Claim(string group)
        {
            _name = NameFor(group);
            bool createdNew;
            // The mutex of an elevated process is denied to a normal one: taken, and the pipe refuses too (Forward)
            try { _mutex = new Mutex(true, "Local\\" + _name, out createdNew); }
            catch (UnauthorizedAccessException) { return false; }
            if (createdNew) return true;
            _mutex.Dispose();
            _mutex = null;
            return false;
        }

        // Hands files (full paths; none: a new window) to the group's first process. False when it did not answer: this process then runs on its own
        public static bool Forward(IReadOnlyList<string> files)
        {
            try
            {
                using (var pipe = new NamedPipeClientStream(".", _name, PipeDirection.InOut))
                {
                    pipe.Connect(ConnectTimeoutMs);
                    var reader = new StreamReader(pipe, new UTF8Encoding(false));
                    var writer = new StreamWriter(pipe, new UTF8Encoding(false)) { AutoFlush = true };
                    // First line is the running process's id: this process, started by the user, may let it bring its window to the front
                    if (int.TryParse(reader.ReadLine(), out var pid)) AllowSetForegroundWindow(pid);
                    writer.WriteLine(files.Count == 0 ? "window" : "open");
                    foreach (var file in files) writer.WriteLine(file);
                    writer.WriteLine(); // The end of the request
                    return reader.ReadLine() == "ok";
                }
            }
            catch (TimeoutException) { return false; }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        // The first process: answers later starts on a background thread and hands each request to ui (the UI thread's
        // context) as files to open (empty: a new window)
        public static void Listen(SynchronizationContext ui, Action<IReadOnlyList<string>> open)
        {
            if (_name == null || _mutex == null) return;
            var thread = new Thread(() =>
            {
                while (true)
                {
                    NamedPipeServerStream server;
                    try { server = new NamedPipeServerStream(_name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte); }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { return; } // The name is held by another process: no listening, no spinning
                    try
                    {
                        using (var pipe = server)
                        {
                            pipe.WaitForConnection();
                            var reader = new StreamReader(pipe, new UTF8Encoding(false));
                            var writer = new StreamWriter(pipe, new UTF8Encoding(false)) { AutoFlush = true };
                            writer.WriteLine(System.Diagnostics.Process.GetCurrentProcess().Id);
                            var kind = reader.ReadLine();
                            var files = new List<string>();
                            for (var line = reader.ReadLine(); !string.IsNullOrEmpty(line); line = reader.ReadLine()) files.Add(line);
                            if (kind == "open" || kind == "window")
                            {
                                ui.Post(_ => open(files), null);
                                writer.WriteLine("ok");
                            }
                        }
                    }
                    catch (IOException) { /* the other start went away mid-request: wait for the next one */ }
                    catch (ObjectDisposedException) { return; }
                }
            })
            { IsBackground = true, Name = "single instance" };
            thread.Start();
        }

        [DllImport("user32.dll")] private static extern bool AllowSetForegroundWindow(int processId);
    }
}
