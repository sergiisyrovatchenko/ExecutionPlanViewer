using Microsoft.Win32;
using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace ExecutionPlan.SSMS
{
    // Execution Plan Viewer on this computer: found by the .sqlplan association it writes when it starts (FileAssociation)
    // A running one takes the file into a tab of its window
    internal static class ViewerProgram
    {
        // Null when it was never started here or is gone
        public static string FindPath()
        {
            using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Classes\ExecutionPlanViewer.sqlplan\shell\open\command"))
            {
                var parts = (key?.GetValue("") as string)?.Split('"'); // "path" "%1"
                return parts?.Length > 1 && File.Exists(parts[1]) ? parts[1] : null;
            }
        }

        // By the desktop, with the user's rights: from an SSMS run as administrator it would be one too, and the plans opened in
        // Explorer would not reach its window. From here when there is no desktop to ask
        public static void Open(string program, string file)
        {
            var arguments = "\"" + file + "\"";
            try
            {
                var shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
                var windows = Call(shell, "Windows");
                var desktop = Call(windows, "FindWindowSW", 0 /* CSIDL_DESKTOP */, Type.Missing, 8 /* SWC_DESKTOP */, 0, 1 /* SWFO_NEEDDISPATCH */);
                Call(Get(Get(desktop, "Document"), "Application"), "ShellExecute", program, arguments, Path.GetDirectoryName(program), "open", 1 /* SW_SHOWNORMAL */);
            }
            catch (Exception ex) when (ex is COMException || ex is TargetInvocationException || ex is ArgumentException || ex is NullReferenceException || ex is MissingMethodException)
            {
                Process.Start(program, arguments);
            }
        }

        private static object Call(object target, string name, params object[] args) =>
            target.GetType().InvokeMember(name, BindingFlags.InvokeMethod, null, target, args);

        private static object Get(object target, string name) => target.GetType().InvokeMember(name, BindingFlags.GetProperty, null, target, null);
    }
}
