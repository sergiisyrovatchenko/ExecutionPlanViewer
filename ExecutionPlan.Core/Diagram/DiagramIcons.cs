using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace ExecutionPlan.Core.Diagram
{
    // Diagram's pictures compiled into the assembly (Icons\*.png). A key's picture is the file of its name, or the one
    // Aliases gives; else the generic iterator
    public static class DiagramIcons
    {
        // The badges drawn on an operator icon (64 x 64 pictures, drawn scaled)
        public enum Overlay { Warning, CriticalWarning, Parallelism, Batch, Info }

        // Badge of these warnings, on a node and in a grid's cell alike, by the worst of them: a spill or a join without
        // a predicate is critical, the ones of InfoWarnings alone are an info; null for none
        public static Overlay? WarningBadge(IEnumerable<PlanWarning> warnings)
        {
            Overlay? badge = null;
            foreach (var w in warnings)
            {
                if (CriticalWarning.IsMatch(w.Type)) return Overlay.CriticalWarning;
                if (!InfoWarnings.Contains(w.Type)) badge = Overlay.Warning;
                else if (badge == null) badge = Overlay.Info;
            }
            return badge;
        }

        private static readonly Regex CriticalWarning = new Regex("Spill|NoJoinPredicate", RegexOptions.CultureInvariant | RegexOptions.Compiled);

        // Types of the warnings that are not critical
        private static readonly HashSet<string> InfoWarnings = new HashSet<string> { "CardinalityEstimate", "ColumnsWithNoStatistics" };

        // The keys drawn with the picture of another name
        private static readonly Dictionary<string, string> Aliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Catchall"] = "IteratorCatchAll",
            ["DistributeStreams"] = "Parallelism",
            ["GatherStreams"] = "Parallelism",
            ["RepartitionStreams"] = "Parallelism",
            ["EagerSpool"] = "Spool",
            ["LazySpool"] = "Spool",
            ["WindowSpool"] = "Spool",
            ["FastForward"] = "CursorCatchAll",
            ["StmtCursor"] = "CursorCatchAll",
            ["KeyLookup"] = "BookmarkLookup", // The lookup's own picture (RID Lookup: RidLookup.png, by its name)
            ["RdiLookup"] = "RidLookup",
            ["LanguageElementCatchall"] = "LanguageConstructCatchAll",
            ["While"] = "LanguageConstructCatchAll",
            ["NonclusteredIndexDelete"] = "IndexDelete",
            ["NonclusteredIndexInsert"] = "IndexInsert",
            ["OnlineIndexInsert"] = "IndexInsert",
            ["NonclusteredIndexSpool"] = "IndexSpool",
            ["VectorIndexSeek"] = "IndexSeek", // SQL Server 2025's: no picture of its own
            ["NonclusteredIndexUpdate"] = "IndexUpdate",
            ["PopulateQuery"] = "PopulationQuery",
            ["Statement"] = "Database", // The statement's node: a cylinder without the SQL lettering
            ["StmtCond"] = "If",
            // Physical operators of the showplan schema whose picture is named shorter
            ["ConstantTableGet"] = "ConstTableGet",
            ["SingleSourceRoundRobinMove"] = "SingleSourceRoundRobin",
            // Physical operators whose picture has another name
            ["TFP"] = "Predict",
            ["GbApply"] = "Apply",
            ["GbAgg"] = "GroupByAggregate",
            ["LocalCube"] = "Intrinsic",
        };

        private const string Generic = "IteratorCatchAll";

        // The picture of an icon key as PNG bytes; the generic iterator for a key without one
        public static byte[] IconImage(string iconKey) =>
            EmbeddedBytes(PictureOf(iconKey) ?? Generic);

        // The name of the picture an icon key is drawn with (without ".png"); null when the key has none of its own
        internal static string PictureOf(string iconKey)
        {
            if (string.IsNullOrEmpty(iconKey)) return null;
            var name = Aliases.TryGetValue(iconKey, out var alias) ? alias : iconKey;
            return Find(name + ".png") != null ? name : null;
        }

        // A badge as PNG bytes
        public static byte[] OverlayImage(Overlay overlay)
        {
            switch (overlay)
            {
                case Overlay.CriticalWarning: return EmbeddedBytes("BadgeCriticalWarning");
                case Overlay.Parallelism: return EmbeddedBytes("OverlayParallelism");
                case Overlay.Batch: return EmbeddedBytes("OverlayBatch");
                case Overlay.Info: return EmbeddedBytes("OverlayInfo");
                default: return EmbeddedBytes("OverlayWarning");
            }
        }

        private static readonly string[] Names = typeof(DiagramIcons).Assembly.GetManifestResourceNames();

        // Manifest names are "RootNamespace.Icons.File.png": matched on ".File.png", the case aside
        private static string Find(string file) =>
            Names.FirstOrDefault(n => n.EndsWith("." + file, StringComparison.OrdinalIgnoreCase));

        private static byte[] EmbeddedBytes(string picture)
        {
            var name = Find(picture + ".png");
            if (name == null) throw new FileNotFoundException("Embedded resource " + picture + ".png is missing from " + typeof(DiagramIcons).Assembly.GetName().Name);
            using (var stream = typeof(DiagramIcons).Assembly.GetManifestResourceStream(name))
            using (var ms = new MemoryStream())
            {
                stream.CopyTo(ms);
                return ms.ToArray();
            }
        }
    }
}
