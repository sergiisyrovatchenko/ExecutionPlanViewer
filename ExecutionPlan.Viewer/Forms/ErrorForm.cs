using DevExpress.XtraEditors;
using System;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace ExecutionPlan.Viewer
{
    // An error the viewer did not expect: details for a bug report, which Copy details puts on the clipboard and Report
    // issue into a new issue (in the browser, read before it is sent): version, Windows, .NET, culture, where, the
    // exception with its inner ones and stack traces
    // Nothing of the plan is added, no XML and no statement text: only what the exception's own message says
    public sealed partial class ErrorForm : XtraForm
    {
        // What happened, in a sentence or two: the title of the issue Report issue opens
        private readonly string _message;

        public ErrorForm()
        {
            InitializeComponent();
            _details.Font = SyntaxHighlighter.CodeFont;
        }

        internal ErrorForm(string message, string details) : this()
        {
            _message = message;
            _details.Text = details;
        }

        // Shows the error over owner (none: on its own) and returns when closed. From a thread that is not STA (a
        // worker, a dying process) the form gets an STA thread of its own: the clipboard needs one
        public static void ShowError(IWin32Window owner, string message, Exception error, string where)
        {
            void Show()
            {
                using (var form = new ErrorForm(message, Details(error, where)))
                {
                    if (owner == null) form.StartPosition = FormStartPosition.CenterScreen;
                    form.ShowDialog(owner);
                }
            }
            if (Thread.CurrentThread.GetApartmentState() == ApartmentState.STA) { Show(); return; }
            var thread = new Thread(Show) { Name = "error dialog" };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
        }

        // Text of a bug report: version, Windows and .NET, culture, time and where, then the exception as .NET writes it
        internal static string Details(Exception error, string where)
        {
            var asm = typeof(ErrorForm).Assembly;
            var version = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? asm.GetName().Version.ToString();
            var text = new StringBuilder();
            text.AppendLine("Execution Plan Viewer " + version + (Environment.Is64BitProcess ? " (64-bit)" : " (32-bit)"));
            text.AppendLine(RuntimeInformation.OSDescription.Trim() + ", " + RuntimeInformation.FrameworkDescription.Trim());
            text.AppendLine("Culture " + CultureInfo.CurrentCulture.Name + ", UI " + CultureInfo.CurrentUICulture.Name);
            text.AppendLine(DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " UTC, " + where);
            text.AppendLine();
            text.Append(error);
            return text.ToString();
        }

        private void OnCopyClick(object sender, EventArgs e)
        {
            try
            {
                Clipboard.SetText(_details.Text);
                _copy.Text = @"Copied";
            }
            catch (ExternalException) { _copy.Text = @"Clipboard is busy. Try again..."; }
        }

        // In the default browser
        private void OnReportClick(object sender, EventArgs e) => Program.OpenLink(this, IssueUrl(_message, _details.Text));

        // GitHub's form for a new issue, filled in: first line of the message as the title, a line asking what was
        // being done, the details as a code block. Cut to MaxDetails: GitHub refuses a longer address (the frames that matter are at the top)
        internal static string IssueUrl(string message, string details)
        {
            const int MaxTitle = 120, MaxDetails = 4000;
            var title = (message ?? "").Split('\n')[0].Trim();
            if (title.Length > MaxTitle) title = title.Substring(0, MaxTitle - 3) + "...";
            details = (details ?? "").Replace("\r\n", "\n");
            if (details.Length > MaxDetails) details = details.Substring(0, MaxDetails) + "\n...";
            var body = "What were you doing when it happened?\n\n\n```\n" + details + "\n```\n";
            return OverviewPage.GitHubUrl + "/issues/new?title=" + Uri.EscapeDataString(title) + "&body=" + Uri.EscapeDataString(body);
        }
    }
}
