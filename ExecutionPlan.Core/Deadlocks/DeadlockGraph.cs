using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace ExecutionPlan.Core.Deadlocks
{
    // A deadlock graph (.xdl): sessions, locks and the links between them in the order they came about
    // The file has no time of a grant, only how long each session waited: grants first, then waits, both from the
    // longest wait; the victim's step last
    public sealed class DeadlockGraph
    {
        #region The graph

        private DeadlockGraph(IReadOnlyList<DeadlockSession> sessions, IReadOnlyList<DeadlockLock> locks, IReadOnlyList<DeadlockLink> links)
        {
            Sessions = sessions;
            Locks = locks;
            Links = links;
            Ring = RingOf();
        }

        // In the file's order, the victim first
        public IReadOnlyList<DeadlockSession> Sessions { get; }
        public IReadOnlyList<DeadlockLock> Locks { get; }
        // Step 1 is the first one, the step past the last one is the victim's
        public IReadOnlyList<DeadlockLink> Links { get; }
        // Sessions and locks as the circle goes: the victim, the lock it waits for, its owner, ...
        public IReadOnlyList<object> Ring { get; }

        public int StepCount => Links.Count + 1;
        public IEnumerable<DeadlockLink> LinksOf(DeadlockSession session, bool waits) => Links.Where(l => l.Session == session && l.IsWait == waits);

        // What happens at a step, 1 to StepCount: "SPID 71 gets X on Products.PK_Products"
        public string StepText(int step)
        {
            if (step > Links.Count)
            {
                var victims = Sessions.Where(s => s.IsVictim).Select(s => s.Name).ToList();
                return victims.Count == 0 ? "The circle is closed"
                    : "The circle is closed: " + string.Join(", ", victims) + (victims.Count == 1 ? " is the victim" : " are the victims") + ", rolled back with error 1205";
            }
            var link = Links[step - 1];
            if (!link.IsWait) return link.Session.Name + " gets " + ModeOn(link) + link.Lock.Name;
            var owners = Links.Where(l => l.Lock == link.Lock && !l.IsWait && l.Session != link.Session).Select(l => l.Session.Name + (l.Mode.Length > 0 ? " (" + l.Mode + ")" : "")).ToList();
            var held = Links.FirstOrDefault(l => l.Lock == link.Lock && l.Session == link.Session && !l.IsWait);
            return link.Session.Name + (held != null ? " converts its " + held.Mode + " to " : " asks for ") + ModeOn(link) + link.Lock.Name
                + (owners.Count == 0 ? ": waits" : ": waits for " + string.Join(", ", owners));

            // A parallel plan's exchange has no mode
            string ModeOn(DeadlockLink l) => l.Mode.Length > 0 ? l.Mode + " on " : "";
        }

        #endregion

        #region The file

        // The text starts as a deadlock does: <deadlock>, or <deadlock-list> (Profiler)
        public static bool LooksLikeDeadlock(string xml)
        {
            var root = ShowplanXml.RootOf(xml);
            return root == "deadlock" || root == "deadlock-list";
        }

        // First element is a deadlock's, whatever the extension (system_health's are saved as .xml). False when unreadable: opened as a plan, the reading tells why
        public static bool IsDeadlockFile(string path)
        {
            try
            {
                using (var text = new System.IO.StreamReader(path))
                using (var reader = ShowplanXml.CreateReader(text))
                    return reader.MoveToContent() == XmlNodeType.Element && (reader.LocalName == "deadlock" || reader.LocalName == "deadlock-list");
            }
            catch (Exception ex) when (ex is XmlException || ex is FormatException || ex is System.IO.IOException || ex is UnauthorizedAccessException) { return false; }
        }

        // The deadlocks of a document: one, of a <deadlock-list> any number, empty ones left out; a
        // FormatException for another document and when all are empty
        public static IReadOnlyList<DeadlockGraph> Parse(XmlReader reader)
        {
            XElement root;
            try { root = XDocument.Load(reader).Root; }
            catch (XmlException ex) { throw ShowplanXml.NotWellFormed(ex); }
            var list = root.Name.LocalName == "deadlock-list";
            if (!list && root.Name.LocalName != "deadlock") throw new FormatException("A deadlock graph starts with <deadlock>, this document with <" + root.Name.LocalName + ">.");
            var deadlocks = (list ? root.Elements("deadlock") : new[] { root }).Select(Of).Where(d => d.Sessions.Count > 0 || d.Locks.Count > 0).ToList();
            if (deadlocks.Count == 0) throw new FormatException("The deadlock graph is empty: it lists neither processes nor locks.");
            return deadlocks;
        }

        private static DeadlockGraph Of(XElement deadlock)
        {
            var victims = new HashSet<string>(deadlock.Elements("victim-list").Elements("victimProcess").Attributes("id").Concat(deadlock.Attributes("victim")).Select(a => a.Value));
            var sessions = deadlock.Elements("process-list").Elements("process").Select(p => new DeadlockSession(p, victims.Contains((string)p.Attribute("id") ?? "")))
                .OrderByDescending(s => s.IsVictim).ToList();
            var locks = new List<DeadlockLock>();
            var links = new List<DeadlockLink>();
            foreach (var resource in deadlock.Elements("resource-list").Elements())
            {
                var waiters = resource.Elements("waiter-list").Elements("waiter").ToList();
                var id = (string)resource.Attribute("id") ?? "";
                // A lock waited for in several sessions is listed once for each: one lock
                var held = locks.FirstOrDefault(l => id.Length > 0 && l.Id == id);
                if (held == null) locks.Add(held = new DeadlockLock(resource, id, SessionOf(waiters.FirstOrDefault())?.WaitResource ?? ""));
                // An owner that converts its lock is its wait, listed among the waiters too
                foreach (var owner in resource.Elements("owner-list").Elements("owner")) if ((string)owner.Attribute("requestType") != "convert") Add(owner, held, false);
                foreach (var waiter in waiters) Add(waiter, held, true);
            }
            foreach (var same in locks.GroupBy(l => l.Name).Where(g => g.Count() > 1))
                foreach (var l in same) l.TellApart();
            var ordered = links.OrderBy(l => l.IsWait).ThenByDescending(l => l.Session.WaitMs ?? 0).ToList();
            for (var i = 0; i < ordered.Count; i++) ordered[i].Step = i + 1;
            return new DeadlockGraph(sessions, locks, ordered);

            DeadlockSession SessionOf(XElement side) => side == null ? null : sessions.FirstOrDefault(s => s.Id == (string)side.Attribute("id"));

            void Add(XElement side, DeadlockLock on, bool waits)
            {
                var session = SessionOf(side);
                if (session != null && !links.Any(l => l.Session == session && l.Lock == on && l.IsWait == waits))
                    links.Add(new DeadlockLink(session, on, (string)side.Attribute("mode") ?? "", waits));
            }
        }

        // From the victim along the waits; what is off the circle comes after it
        private IReadOnlyList<object> RingOf()
        {
            var ring = new List<object>();
            foreach (var start in Sessions)
                for (var session = start; session != null && !ring.Contains(session);)
                {
                    ring.Add(session);
                    var wait = LinksOf(session, true).FirstOrDefault(l => !ring.Contains(l.Lock));
                    if (wait == null) break;
                    ring.Add(wait.Lock);
                    session = Links.FirstOrDefault(l => l.Lock == wait.Lock && !l.IsWait && !ring.Contains(l.Session))?.Session;
                }
            ring.AddRange(Locks.Where(l => !ring.Contains(l)));
            return ring;
        }

        #endregion
    }

    // A session of a deadlock, or one thread of it (Ecid) when the session runs in parallel
    public sealed class DeadlockSession
    {
        internal DeadlockSession(XElement process, bool victim)
        {
            string Text(string name) => ((string)process.Attribute(name) ?? "").Trim();
            long? Number(string name) => long.TryParse(Text(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : (long?)null;
            DateTime? Time(string name) => DateTime.TryParse(Text(name), CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t : (DateTime?)null;
            Id = Text("id");
            IsVictim = victim;
            Spid = Text("spid") + (Text("ecid").Trim('0').Length > 0 ? ":" + Text("ecid") : "");
            WaitMs = Number("waittime");
            WaitResource = Text("waitresource");
            Database = Text("currentdbname");
            Isolation = Text("isolationlevel");
            LogUsed = Number("logused");
            Priority = Number("priority");
            Login = Text("loginname");
            Host = Text("hostname");
            Application = Text("clientapp");
            Transaction = Text("transactionname");
            TransactionStarted = Time("lasttranstarted");
            BatchStarted = Time("lastbatchstarted");
            BatchCompleted = Time("lastbatchcompleted");

            // The innermost frame of the user's own code: not of a system procedure it calls
            var frames = process.Elements("executionStack").Elements("frame").ToList();
            var frame = frames.FirstOrDefault(f => !((string)f.Attribute("procname") ?? "").StartsWith("mssqlsystemresource.", StringComparison.OrdinalIgnoreCase)) ?? frames.FirstOrDefault();
            var procedure = (string)frame?.Attribute("procname") ?? "";
            Procedure = procedure == "adhoc" || procedure == "unknown" ? ""
                : Database.Length > 0 && procedure.StartsWith(Database + ".", StringComparison.OrdinalIgnoreCase) ? procedure.Substring(Database.Length + 1) : procedure;
            var statement = (frame?.Value ?? "").Trim();
            var batch = ((string)process.Element("inputbuf") ?? "").Trim();
            Statement = statement.Length == 0 || statement == "unknown" ? batch : statement;
            SqlHandle = Handle((string)frame?.Attribute("sqlhandle"));
            StatementStart = int.TryParse((string)frame?.Attribute("stmtstart"), out var start) ? start : 0;
            StatementEnd = int.TryParse((string)frame?.Attribute("stmtend"), out var end) ? end : -1;
        }

        // "0x0300...", zeros after it to 64 bytes; null for none or all zeros
        private static byte[] Handle(string hex)
        {
            if (hex == null || !hex.StartsWith("0x", StringComparison.OrdinalIgnoreCase) || hex.Length % 2 != 0) return null;
            var bytes = new byte[hex.Length / 2 - 1];
            for (var i = 0; i < bytes.Length; i++)
                if (!byte.TryParse(hex.Substring(2 + 2 * i, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out bytes[i])) return null;
            return bytes.Any(b => b != 0) ? bytes : null;
        }

        internal string Id { get; }
        public bool IsVictim { get; }
        // "57", a thread's "57:3"
        public string Spid { get; }
        public string Name => "SPID " + Spid;
        // "dbo.PayOrder"; empty for a batch
        public string Procedure { get; }
        // As the file has it: SQL Server leaves out the last character
        public string Statement { get; }
        public long? WaitMs { get; }
        // "KEY: 9:72057594046054400 (0e714e3837b3)"
        public string WaitResource { get; }
        public string Database { get; }
        public string Isolation { get; }
        public long? LogUsed { get; }
        public long? Priority { get; }
        public string Login { get; }
        public string Host { get; }
        public string Application { get; }
        public string Transaction { get; }
        // lasttranstarted, lastbatchstarted, lastbatchcompleted: the server's local time
        public DateTime? TransactionStarted { get; }
        public DateTime? BatchStarted { get; }
        public DateTime? BatchCompleted { get; }
        // Frame's batch or procedure in the plan cache (sql_handle) and its statement there in bytes (end -1: to the end): the statement's plan is read by them
        public byte[] SqlHandle { get; }
        public int StatementStart { get; }
        public int StatementEnd { get; }
    }

    // What the sessions of a deadlock hold and wait for: a lock mostly, in a parallel plan an exchange too
    public sealed class DeadlockLock
    {
        private static readonly Dictionary<string, string> Kinds = new Dictionary<string, string>
        {
            ["keylock"] = "KEY LOCK", ["ridlock"] = "RID LOCK", ["pagelock"] = "PAGE LOCK", ["objectlock"] = "OBJECT LOCK", ["hobtlock"] = "HOBT LOCK",
            ["rowgrouplock"] = "ROW GROUP LOCK", ["extentlock"] = "EXTENT LOCK", ["applicationlock"] = "APPLICATION LOCK", ["metadatalock"] = "METADATA LOCK",
            ["databaselock"] = "DATABASE LOCK", ["filelock"] = "FILE LOCK", ["allocunitlock"] = "ALLOCATION UNIT LOCK", ["exchangeEvent"] = "EXCHANGE", ["threadpool"] = "THREAD POOL",
        };

        internal DeadlockLock(XElement resource, string id, string waitResource)
        {
            Id = id;
            Resource = waitResource;
            Kind = Kinds.TryGetValue(resource.Name.LocalName, out var kind) ? kind : resource.Name.LocalName.ToUpperInvariant();
            ObjectName = (string)resource.Attribute("objectname") ?? "";
            // "DeadlockDemo.dbo.Products": the table alone, with its schema when that is another one
            var parts = ObjectName.Split('.');
            var table = parts.Length < 2 ? ObjectName : parts[parts.Length - 2] == "dbo" ? parts[parts.Length - 1] : parts[parts.Length - 2] + "." + parts[parts.Length - 1];
            var index = (string)resource.Attribute("indexname") ?? "";
            var application = Regex.Match(waitResource, @"^APPLICATION: .*?\[(.*)\]");
            Name = table.Length > 0 ? table + (index.Length > 0 && index != table ? "." + index : "")
                : application.Success ? application.Groups[1].Value
                : waitResource.Length > 0 ? waitResource : Id;
        }

        // Another lock of the deadlock has its name: the key's hash or the row's place added ("Queue 1:536:2")
        internal void TellApart()
        {
            var key = Regex.Match(Resource, @"\(\w+\)$");
            var place = Regex.Match(Resource, @"^\w+: \d+:(.+)$");
            var part = key.Success ? key.Value : place.Success ? place.Groups[1].Value : "";
            if (part.Length > 0 && Name != Resource) Name += " " + part;
        }

        internal string Id { get; }
        // "KEY LOCK", as the interface writes it
        public string Kind { get; }
        // "Products.PK_Products"; an application lock's own name
        public string Name { get; private set; }
        // "DeadlockDemo.dbo.Products"; empty when it is on no object
        public string ObjectName { get; }
        // The row, page or object as its waiter names it: "KEY: 9:72057594046054400 (0e714e3837b3)"
        public string Resource { get; }
    }

    // A session that holds a lock or waits for it, in the mode it has or asks for
    public sealed class DeadlockLink
    {
        internal DeadlockLink(DeadlockSession session, DeadlockLock on, string mode, bool isWait)
        {
            Session = session;
            Lock = on;
            Mode = mode;
            IsWait = isWait;
        }

        public DeadlockSession Session { get; }
        public DeadlockLock Lock { get; }
        public string Mode { get; }
        public bool IsWait { get; }
        // Its place in the order of events, from 1
        public int Step { get; internal set; }
    }
}
