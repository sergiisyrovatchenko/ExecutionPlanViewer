using ExecutionPlan.Core;
using ExecutionPlan.Core.Diagram;
using ExecutionPlan.Render;
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ExecutionPlan.Viewer
{
    internal static class Program
    {
        #region Start

        [STAThread]
        private static int Main(string[] args)
        {
            StartupTrace.Start(args.Any(a => string.Equals(a, "--trace-startup", StringComparison.OrdinalIgnoreCase)));

            // 64-bit only: big plans need the address space
            if (!Environment.Is64BitProcess)
            {
                const string why = "Execution Plan Viewer runs only as a 64-bit process on 64-bit Windows.";
                MessageBox.Show(why + "\n\nThis process is 32-bit (" + (Environment.Is64BitOperatingSystem ? "64-bit Windows, 32-bit build" : "32-bit Windows") + ").",
                    @"Execution Plan Viewer", MessageBoxButtons.OK, MessageBoxIcon.Stop);
                return 3;
            }

            // --log writes every report to errors.log (else only the message box), --trace-startup adds each assembly
            // loaded and when the first diagram was on screen, --new-instance runs a process of its own,
            // --instance=name one process per name (the tests)
            var files = new System.Collections.Generic.List<string>();
            var newInstance = false;
            string group = null;
            foreach (var a in args)
            {
                if (string.Equals(a, "--log", StringComparison.OrdinalIgnoreCase)) LogPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "errors.log");
                else if (a.StartsWith("--log=", StringComparison.OrdinalIgnoreCase) && a.Length > 6) LogPath = Path.GetFullPath(a.Substring(6));
                else if (string.Equals(a, "--trace-startup", StringComparison.OrdinalIgnoreCase)) { }
                else if (string.Equals(a, "--new-instance", StringComparison.OrdinalIgnoreCase)) newInstance = true;
                else if (a.StartsWith("--instance=", StringComparison.OrdinalIgnoreCase)) group = a.Substring("--instance=".Length);
                else files.Add(a);
            }
            // One process per user (SingleInstance): a later start hands its files to the running one and ends
            var listen = false;
            if (!newInstance)
            {
                if (SingleInstance.Claim(group)) listen = true;
                else if (SingleInstance.Forward(files.Select(FullPath).Where(File.Exists).ToList()))
                    return 0;
                // The running process did not answer: this one runs on its own
            }
            // .sqlplan opens here from Explorer (FileAssociation): kept up to date by the first process, off the UI thread
            if (listen) Task.Run(FileAssociation.RegisterForUser);

            // Multi-core JIT: methods compiled at start are recorded in ExecutionPlan.Viewer.profile and compiled ahead on later starts (~0.85 s faster)
            ProfileOptimization.SetProfileRoot(UserSettings.DataFolder);
            ProfileOptimization.StartProfile($"{Path.GetFileNameWithoutExtension(Application.ExecutablePath)}.profile");
            // The first plan is parsed while the window is built (PlanPreload)
            var firstPlan = files.FirstOrDefault(File.Exists);
            if (firstPlan != null) PlanPreload.Start(firstPlan);
            if (StartupTrace.Enabled && LogPath == null) LogPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "errors.log");
            if (StartupTrace.Enabled)
            {
                // Every assembly the process loads, with where it came from: what the output folder must carry
                foreach (var a in AppDomain.CurrentDomain.GetAssemblies()) TraceAssembly(a);
                AppDomain.CurrentDomain.AssemblyLoad += (s, e) => TraceAssembly(e.LoadedAssembly);
            }

            // Nothing dies quietly: UI and background task errors are shown and the app goes on; a fatal one is logged first
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) => Report(e.Exception, "UI thread");
            TaskScheduler.UnobservedTaskException += (s, e) =>
            {
                e.SetObserved();
                var ex = e.Exception.Flatten().InnerExceptions.FirstOrDefault() ?? e.Exception;
                Report(ex, "background task");
            };
            AppDomain.CurrentDomain.UnhandledException += (s, e) => ReportFatal(e.ExceptionObject as Exception ?? new Exception(e.ExceptionObject?.ToString() ?? "unknown"), e.IsTerminating);

            // The text engine of the diagram comes up on a worker thread while the form is built
            BeginDiagramStartup();
            RunWindow(files.ToArray(), listen);
            return 0;
        }

        private static string FullPath(string path)
        {
            try { return Path.GetFullPath(path); }
            catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException) { return path; }
        }

        // Files from a later start open in the last active window; a start without files opens a new window
        private static void OpenFromAnotherStart(System.Collections.Generic.IReadOnlyList<string> files)
        {
            Trace("instance  " + (files.Count == 0 ? "new window" : "open " + string.Join(" | ", files)));
            if (files.Count == 0) MainForm.OpenWindow();
            else MainForm.OpenInLastActive(files);
        }

        // A separate method so that DevExpress loads late: only when it is compiled, after the plan's parse and the
        // diagram's text engine have started on their threads. Main uses no DevExpress type
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static void RunWindow(string[] files, bool listen)
        {
            // PerMonitorV2: the window rescales when it moves to a screen of another DPI. A .NET Framework application
            // otherwise takes it from its .config; the process is per-monitor aware from its manifest. Before any window exists
            DevExpress.XtraEditors.WindowsFormsSettings.SetPerMonitorDpiAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            ApplyLook();
            // The splash on a thread of its own while the window is built; closed once the window is shown (Windows)
            DevExpress.XtraSplashScreen.SplashScreenManager.ShowForm(typeof(SplashScreenBox));
            var form = new MainForm(files);
            // The form's controls installed the UI thread's context: requests of later starts are posted to it
            if (listen) SingleInstance.Listen(System.Threading.SynchronizationContext.Current, OpenFromAnotherStart);
            UpdateCheck.Start(UserSettings.Shared);
            Application.Run(new Windows(form));
        }

        // The same look on every machine: Office 2016 Colorful skin, DevExpress's Segoe UI behaviour (before the font,
        // which it would undo, and before the first control), the theme's font. The window tests take it too
        // A message box wraps a long text (a server's error) instead of growing as wide as the screen
        internal static void ApplyLook()
        {
            DevExpress.XtraEditors.XtraMessageBox.SmartTextWrap = true;
            DevExpress.LookAndFeel.UserLookAndFeel.Default.SetSkinStyle(DevExpress.LookAndFeel.SkinStyle.Office2016Colorful);
            DevExpress.XtraEditors.WindowsFormsSettings.FontBehavior = DevExpress.XtraEditors.WindowsFormsFontBehavior.UseSegoeUI;
            DevExpress.XtraEditors.WindowsFormsSettings.DefaultFont = Theme.UiFont.ToFont(Theme.UiSize);
        }

        #endregion

        #region Windows and memory

        // Runs while any window is open: a tab dragged out opens another one (MainForm.WindowOpened). Windows are
        // counted on screen (Application.OpenForms), not as they are made: the tab strip makes one for a dragged tab
        // that is dropped back, never shown nor closed
        private sealed class Windows : ApplicationContext
        {
            public Windows(MainForm first)
            {
                Watch(first);
                Viewer.MainForm.WindowOpened += Watch;
                first.Show();
                DevExpress.XtraSplashScreen.SplashScreenManager.CloseForm(false);
            }

            private void Watch(MainForm window) => window.FormClosed += OnWindowClosed;

            private void OnWindowClosed(object sender, FormClosedEventArgs e)
            {
                if (Application.OpenForms.OfType<MainForm>().Any(f => !ReferenceEquals(f, sender) && f.Visible))
                {
                    CollectSoon();
                    return;
                }
                Viewer.MainForm.WindowOpened -= Watch;
                ExitThread();
            }

            // A closed window's panels, grids and GDI objects are tens of MB of garbage the GC would take only at its
            // next full collection: memory and GDI count climbed with every window dragged out and closed
            // Half a second later (disposal is done) one full collection and the finalizers (GDI objects): tens of
            // milliseconds, only when a window closes
            private static void CollectSoon()
            {
                var timer = new Timer { Interval = 500 };
                timer.Tick += (s, e) =>
                {
                    timer.Dispose();
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    GC.Collect();
                };
                timer.Start();
            }
        }

        #endregion

        #region Warm-up and trace

        // Prepares on a worker, before the form exists, what the first plan needs: loads DirectWrite, then parses, lays
        // out and draws a small plan of the exe and throws it away (Resources\WarmUp.sqlplan, 3 KB: the smallest actual
        // plan through the usual paths)
        // The first plan opened then does not pay for the first use of parser, layout and drawing (JIT, type loading,
        // static set-up: about 120 ms against 1-12 ms of work on a sample plan)
        // STA, as the diagram's control wants; no window handle is created
        private static void BeginDiagramStartup()
        {
            var thread = new System.Threading.Thread(() =>
            {
                try
                {
                    using (var m = new DiagramTextMeasurer())
                    {
                        m.Width("Clustered Index Scan", DiagramFont.Node);
                        PlanDocument plan;
                        using (var stream = typeof(Program).Assembly.GetManifestResourceStream("WarmUp.sqlplan"))
                        using (var reader = new StreamReader(stream)) plan = PlanParser.Parse(reader);
                        _ = plan.Totals;
                        DiagramView.WarmUp(DiagramContent.Build(plan.Statements, m));
                    }
                }
                catch (Exception) { /* only a head start: the first plan pays for it instead */ }
            }) { IsBackground = true, Name = "diagram warm-up", Priority = System.Threading.ThreadPriority.BelowNormal };
            thread.SetApartmentState(System.Threading.ApartmentState.STA);
            thread.Start();
        }

        private static void TraceAssembly(System.Reflection.Assembly a)
        {
            string location;
            try { location = a.IsDynamic ? "(dynamic)" : a.Location; } catch (NotSupportedException) { location = "(dynamic)"; }
            Trace("assembly  " + a.GetName().Name + "  " + location);
        }

        // Appends a line to the log (nothing without a log path); the startup trace goes through here
        internal static void Trace(string line)
        {
            if (LogPath == null) return;
            lock (TraceLock) // Assemblies load on worker threads too: one writer at a time, no line lost
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(LogPath));
                    File.AppendAllText(LogPath, line + Environment.NewLine);
                }
                catch (Exception) { }
            }
        }

        #endregion

        #region Errors, links and the log

        private static readonly object ReportLock = new object(), TraceLock = new object();
        private static string _lastReport;
        private static DateTime _lastReportAt;

        // Logs the exception and shows it once (the same message within a minute is only logged: no dialog storms)
        private static void Report(Exception ex, string where)
        {
            Log(ex, where);
            var text = ex.GetType().Name + ": " + ex.Message;
            lock (ReportLock)
            {
                if (text == _lastReport && (DateTime.UtcNow - _lastReportAt).TotalSeconds < 60) return;
                _lastReport = text;
                _lastReportAt = DateTime.UtcNow;
            }
            var form = Application.OpenForms.Count > 0 ? Application.OpenForms[0] : null;
            void Show() => ShowError(form, "Something went wrong (" + where + "): " + text + "\n\nThe application keeps running.", ex, where);
            if (form != null && form.IsHandleCreated && form.InvokeRequired) { try { form.BeginInvoke(new Action(Show)); } catch (Exception) { /* closing */ } }
            else Show();
        }

        // Exception nobody caught on a thread of its own: the process ends after the log and the error dialog
        private static void ReportFatal(Exception ex, bool terminating)
        {
            Log(ex, "fatal");
            if (terminating) ShowError(null, "Execution Plan Viewer stopped on an error it did not expect: " + ex.GetType().Name + ": " + ex.Message + "\n\nThe application has to close.", ex, "fatal");
        }

        // Error dialog with the details to copy (ErrorForm); a message box when even that fails (DevExpress assemblies missing, out of memory)
        private static void ShowError(IWin32Window owner, string message, Exception ex, string where)
        {
            try { ErrorForm.ShowError(owner, message, ex, where); }
            catch (Exception failed)
            {
                Log(failed, "error dialog");
                MessageBox.Show(owner, message + "\n\n" + ex, "Execution Plan Viewer", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // A web page in the default browser; none set: said in a message, not as a crash
        internal static void OpenLink(IWin32Window owner, string url)
        {
            try { using (Process.Start(url)) { } }
            catch (System.ComponentModel.Win32Exception ex)
            {
                DevExpress.XtraEditors.XtraMessageBox.Show(owner, ex.Message + Environment.NewLine + url, "Open link", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // Where reports are appended; null (no --log, no --trace-startup): nothing is written
        private static string LogPath;

        private static void Log(Exception ex, string where)
        {
            if (LogPath == null) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LogPath));
                var info = new FileInfo(LogPath);
                if (info.Exists && info.Length > 1024 * 1024) info.Delete(); // Megabyte of history is plenty
                File.AppendAllText(LogPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + @"  [" + where + @"]  " + ex + Environment.NewLine + Environment.NewLine);
            }
            catch (Exception) { }
        }

        #endregion
    }

    // --trace-startup: milliseconds from the process start to the first diagram, in the log ("startup ... ms  diagram shown")
    internal static class StartupTrace
    {
        public static bool Enabled { get; private set; }
        private static Stopwatch _clock;
        private static double _beforeMainMs;

        // Called at the top of Main: from here the clock runs; what came before (CLR, JIT of Main) is the process's age
        public static void Start(bool enabled)
        {
            Enabled = enabled;
            if (!enabled) return;
            _clock = Stopwatch.StartNew();
            try { _beforeMainMs = (DateTime.Now - Process.GetCurrentProcess().StartTime).TotalMilliseconds; } catch (Exception) { _beforeMainMs = 0; }
        }

        public static void Mark(string what)
        {
            if (!Enabled) return;
            var ms = _beforeMainMs + _clock.ElapsedMilliseconds;
            Program.Trace(string.Format(CultureInfo.InvariantCulture, "startup  {0,6:0} ms  {1}", ms, what));
        }
    }
}
