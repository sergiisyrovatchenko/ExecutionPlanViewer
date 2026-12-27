using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace ExecutionPlan.Viewer
{
    // A server instance found on this machine: how it is shown and what goes into Server
    public sealed class BrowsedServer
    {
        public string Name = "";
        public string Server = "";
    }

    // The SQL Server instances of this machine, for the Server list of the connection dialog
    public static class ServerBrowser
    {
        // Instances installed here (the registry's Instance Names, 64- and 32-bit views): "." for a default one, ".\NAME" for a named one
        public static IReadOnlyList<BrowsedServer> Local()
        {
            var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                try
                {
                    using (var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
                    using (var key = hklm.OpenSubKey(@"SOFTWARE\Microsoft\Microsoft SQL Server\Instance Names\SQL"))
                        if (key != null) foreach (var n in key.GetValueNames()) names.Add(n);
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException || ex is System.Security.SecurityException || ex is IOException) { }
            }
            return names.Select(n => n.Equals("MSSQLSERVER", StringComparison.OrdinalIgnoreCase)
                ? new BrowsedServer { Name = Environment.MachineName + " (default instance)", Server = "." }
                : new BrowsedServer { Name = Environment.MachineName + "\\" + n, Server = ".\\" + n }).ToList();
        }
    }
}
