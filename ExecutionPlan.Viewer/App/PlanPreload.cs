using ExecutionPlan.Core;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace ExecutionPlan.Viewer
{
    // The command-line plan, parsed on a worker while the window is built (the form and DevExpress hold the UI thread 0.5-1 s)
    // The tab that opens the file takes the result (Take) instead of parsing again; once only, a later open parses afresh
    internal static class PlanPreload
    {
        private sealed class Started
        {
            public Task<PlanDocument> Parse;
            public Task<byte[]> Pack;
        }

        private static readonly Dictionary<string, Started> Files = new Dictionary<string, Started>(StringComparer.OrdinalIgnoreCase);

        // Starts parsing path (and compressing its source) on worker threads
        public static void Start(string path)
        {
            string key;
            try { key = Path.GetFullPath(path); }
            // Not a usable path: the tab reports it when it opens the file
            catch (Exception) { return; } 
            if (!File.Exists(key)) return;
            var started = new Started
            {
                Parse = Task.Run(() => { using (var reader = new StreamReader(key, new UTF8Encoding(false), true, 1 << 16)) return PlanParser.Parse(reader); }),
                Pack = Task.Run(() => CompressedText.CompressFile(key)),
            };
            // File that is never opened (the window closed first) must not report its failure as an unobserved task
            started.Parse.ContinueWith(t => { _ = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
            started.Pack.ContinueWith(t => { _ = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
            lock (Files) Files[key] = started;
        }

        // The parse and the compressed source started for path, once; false when none was started
        public static bool Take(string path, out Task<PlanDocument> parse, out Task<byte[]> pack)
        {
            parse = null;
            pack = null;
            string key;
            try { key = Path.GetFullPath(path); }
            catch (Exception) { return false; }
            Started started;
            lock (Files)
            {
                if (!Files.TryGetValue(key, out started)) return false;
                Files.Remove(key);
            }
            parse = started.Parse;
            pack = started.Pack;
            return true;
        }
    }
}
