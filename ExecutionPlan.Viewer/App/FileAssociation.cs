using Microsoft.Win32;
using System;
using System.IO;
using System.Runtime.InteropServices;

namespace ExecutionPlan.Viewer
{
    // Opens .sqlplan from Explorer: a per-user ProgID (no admin) in Open with; the default only if no other app owns .sqlplan (SSMS keeps it)
    public static class FileAssociation
    {
        public const string Extension = ".sqlplan";
        public const string ProgId = "ExecutionPlanViewer.sqlplan";

        // For the current user, on a worker thread; a registry that cannot be written leaves Explorer as it was
        public static void RegisterForUser()
        {
            try
            {
                string owner;
                using (var merged = Registry.ClassesRoot.OpenSubKey(Extension)) owner = merged?.GetValue("") as string;
                bool changed;
                using (var classes = Registry.CurrentUser.CreateSubKey(@"Software\Classes"))
                    changed = Register(classes, typeof(FileAssociation).Assembly.Location, owner);
                if (changed) SHChangeNotify(0x08000000 /* SHCNE_ASSOCCHANGED */, 0, IntPtr.Zero, IntPtr.Zero);
                Program.Trace("association  " + (changed ? "registered" : "as registered"));
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException || ex is System.Security.SecurityException || ex is IOException)
            {
                Program.Trace("association  not registered: " + ex.Message);
            }
        }

        // Writes the association for exe; owner is the current .sqlplan ProgID or null; true if anything changed
        public static bool Register(RegistryKey classes, string exe, string owner)
        {
            var changed = Set(classes, ProgId, "", "SQL Server execution plan");
            changed |= Set(classes, ProgId + @"\DefaultIcon", "", "\"" + exe + "\",0");
            changed |= Set(classes, ProgId + @"\shell\open\command", "", "\"" + exe + "\" \"%1\"");
            changed |= Set(classes, Extension + @"\OpenWithProgids", ProgId, "");
            if (string.IsNullOrEmpty(owner) || owner == ProgId) changed |= Set(classes, Extension, "", ProgId);
            return changed;
        }

        private static bool Set(RegistryKey root, string path, string name, string value)
        {
            using (var key = root.CreateSubKey(path))
            {
                if (key.GetValue(name) is string now && now == value) return false;
                key.SetValue(name, value);
                return true;
            }
        }

        [DllImport("shell32.dll")] private static extern void SHChangeNotify(int eventId, int flags, IntPtr item1, IntPtr item2);
    }
}
