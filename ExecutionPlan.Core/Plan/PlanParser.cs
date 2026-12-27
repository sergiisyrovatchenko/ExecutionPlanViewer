using ExecutionPlan.Core.Diagram;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Linq;

namespace ExecutionPlan.Core
{
    // Parses SQL Server showplan XML into PlanDocument, streaming: one read through an XmlReader, no tree of the
    // operators (expression trees are the bulk of a plan, only their ScalarString is wanted). Small parts (grant,
    // waits, warnings, seek predicates) are XElements dropped right after
    public static class PlanParser
    {
        #region Element and attribute names

        public static readonly XNamespace Ns = "http://schemas.microsoft.com/sqlserver/2004/07/showplan";

        // Names of the small subtrees still read as XElements (XName is what XElement.Element / Attribute take)
        private static class El
        {
            public static readonly XName PartitionsAccessed = Ns + "PartitionsAccessed";
            public static readonly XName PartitionRange = Ns + "PartitionRange";
            public static readonly XName ColumnReference = Ns + "ColumnReference";
            public static readonly XName SeekKeys = Ns + "SeekKeys";
            public static readonly XName Prefix = Ns + "Prefix";
            public static readonly XName StartRange = Ns + "StartRange";
            public static readonly XName EndRange = Ns + "EndRange";
            public static readonly XName IsNotNull = Ns + "IsNotNull";
            public static readonly XName RangeColumns = Ns + "RangeColumns";
            public static readonly XName RangeExpressions = Ns + "RangeExpressions";
            public static readonly XName ScalarOperator = Ns + "ScalarOperator";
        }

        private static class At
        {
            public static readonly XName PartitionCount = "PartitionCount";
            public static readonly XName Start = "Start";
            public static readonly XName End = "End";
            public static readonly XName Database = "Database";
            public static readonly XName Schema = "Schema";
            public static readonly XName Table = "Table";
            public static readonly XName Alias = "Alias";
            public static readonly XName Column = "Column";
            public static readonly XName ScalarString = "ScalarString";
            public static readonly XName ScanType = "ScanType";
        }

        #endregion

        #region Entry points

        // Streamed, no XML tree at any time: it would be larger than the model. A host that shows the XML reads it
        // itself (ShowplanXml.CreateReader) and finds statements by PlanStatement.Index, operators by PlanOperator.NodeId
        // Throws FormatException for a bad document: empty, not well-formed (XmlException inside), not ShowPlanXML, no
        // QueryPlan, nested too deep. Anything else is a parser defect
        public static PlanDocument Parse(string xml)
        {
            using (var reader = ShowplanXml.CreateReader(xml)) return ParseStream(reader);
        }

        // Straight from a reader: the text never exists as one string, which for a 24 MB plan saves 48 MB of UTF-16 on
        // the large object heap and the time to build it
        public static PlanDocument Parse(TextReader reader)
        {
            using (var xml = ShowplanXml.CreateReader(reader)) return ParseStream(xml);
        }

        // The text starts as a showplan document does; a document broken further on still fails Parse
        public static bool LooksLikePlan(string xml) => ShowplanXml.RootOf(xml) == "ShowPlanXML";

        private static PlanDocument ParseStream(XmlReader reader)
        {
            try { return new StreamParser(reader).Run(); }
            catch (XmlException ex) { throw ShowplanXml.NotWellFormed(ex); }
        }

        #endregion

        #region The streaming walk

        // One pass. The structure above a QueryPlan varies (batches, cursors, conditions, procedures), so the walk keeps a
        // stack of open elements with what a statement takes from its ancestors and hands every QueryPlan to ParseQueryPlan
        private sealed class StreamParser
        {
            #region State

            private readonly XmlReader _r;
            private readonly List<Frame> _frames = new List<Frame>();
            private PlanDocument _result;
            private int _batchCount;
            private int _fallbackId;
            private int _depth; // The operators open around the one being read (DeepTree.MaxDepth)
            private int _deepest; // The most of them so far in the statement being read (PlanStatement.OperatorDepth)
            // One instance of each short text that repeats (operators, tables, columns), found by its characters in
            // _text. Long, mostly unique ones are not pooled: hashing costs more
            private readonly NameTable _pool = new NameTable();
            // A value while it is read, a name while it is put together: no string for what the pool has or a number
            private char[] _text = new char[256];
            private int _length;
            private readonly List<string> _columns = new List<string>(); // An output list while it is read
            private readonly Dictionary<string[], string[]> _outputLists = new Dictionary<string[], string[]>(new SameStrings());
            private readonly long[] _counters = new long[ThreadPacker.Counters]; // A thread's runtime counters while it is read, by ThreadCounter
            private readonly long[] _sums = new long[ThreadPacker.Counters]; // The operator's, over its threads
            private readonly ThreadPacker _threads = new ThreadPacker();
            private readonly OperatorTimes _times = new OperatorTimes(); // The times of the operators read so far

            #endregion

            #region Values and text

            // Attribute of the current element (showplan's have no namespace). Not GetAttribute(name): it looks for ':'
            // in the name on every call, which cost more than the lookup; this overload compares atomized names
            private string Attr(string name) => _r.GetAttribute(name, "");

            // The value of the attribute the reader is on, added to _text
            private void AppendValue()
            {
                while (true)
                {
                    var room = _text.Length - _length;
                    var n = _r.ReadValueChunk(_text, _length, room);
                    _length += n;
                    if (n < room) return; // An attribute's value is never cut short
                    Array.Resize(ref _text, _text.Length * 2);
                }
            }

            private void AppendValueAt(int attribute)
            {
                if (attribute < 0) return;
                _r.MoveToAttribute(attribute);
                AppendValue();
            }

            private void Append(char c)
            {
                if (_length == _text.Length) Array.Resize(ref _text, _text.Length * 2);
                _text[_length++] = c;
            }

            // ParseLong of the attribute the reader is on
            private long? LongValue()
            {
                _length = 0;
                AppendValue();
                long v = 0;
                for (var i = 0; i < _length; i++)
                {
                    var digit = _text[i] - '0';
                    if ((uint)digit > 9 || i == 18) return ParseLong(new string(_text, 0, _length));
                    v = v * 10 + digit;
                }
                return _length == 0 ? (long?)null : v;
            }

            private string Pooled(string s) => s == null ? null : _pool.Add(s);
            private string PooledText() => _pool.Add(_text, 0, _length);

            // The value of the attribute the reader is on
            private string PooledValue()
            {
                _length = 0;
                AppendValue();
                return PooledText();
            }

            private string PooledAttr(string name)
            {
                if (!_r.MoveToAttribute(name, "")) return null;
                var value = PooledValue();
                _r.MoveToElement();
                return value;
            }

            // Arrays of the pool's strings, the same ones in the same order: compared as objects
            private sealed class SameStrings : IEqualityComparer<string[]>
            {
                public bool Equals(string[] x, string[] y)
                {
                    if (x.Length != y.Length) return false;
                    for (var i = 0; i < x.Length; i++) if (!ReferenceEquals(x[i], y[i])) return false;
                    return true;
                }

                public int GetHashCode(string[] strings)
                {
                    var hash = strings.Length;
                    foreach (var s in strings) hash = hash * 31 + RuntimeHelpers.GetHashCode(s);
                    return hash;
                }
            }

            #endregion

            #region The walk

            // An open element above a QueryPlan: what its descendants' statements take from it
            private sealed class Frame
            {
                public string Name;
                public bool IsStatement; // Carries a StatementId: the Stmt* element of the statements below it
                public string StatementId, StatementText, StatementType, SubTreeCost, EstRows, OptmLevel, EarlyAbortReason, CeVersion, QueryHash, QueryPlanHash;
                public string ParentObjectId, BatchSqlHandle, StatementSqlHandle, RetrievedFromCache, BatchModeOnRowStore;
                public List<PlanExtra> Extras; // Its attributes the model does not name
                public Frame Call; // Its StoredProc child (the plan of a procedure call)
                public List<KeyValuePair<string, string>> SetOptions; // Its StatementSetOptions child, applied to its statements
                public List<DispatcherPredicate> Dispatcher; // Its Dispatcher child, applied to the QueryPlans under it
                public List<PlanStatement> Created; // The statements parsed under it so far (a StoredProc / SetOptions child after them still applies)
                public string CursorActualType, CursorRequestedType, CursorName, CursorConcurrency, ForwardOnly; // CursorPlan
                public string OperationType; // Operation (a cursor's OPEN / FETCH ...)
                public string ProcName, NativelyCompiled; // StoredProc, UDF
                public string ExternalShowplan; // ExternalDistributedComputation
                public int BatchNumber; // Batch, 1-based in document order
            }

            public StreamParser(XmlReader reader) { _r = reader; }

            public PlanDocument Run()
            {
                _r.MoveToContent();
                if (_r.NodeType != XmlNodeType.Element || _r.LocalName != "ShowPlanXML")
                    throw new FormatException("This is not an execution plan: the root element is not ShowPlanXML.");
                _result = new PlanDocument { Build = Attr("Build"), ClusteredMode = Switch(Attr("ClusteredMode")) };

                if (!_r.IsEmptyElement)
                {
                    _r.Read();
                    Walk();
                }
                if (_result.Statements.Count == 0)
                    throw new FormatException("The plan has no operators, as for SET, DECLARE or a SELECT without a table.");
                try { Task.WaitAll(_finishing.ToArray()); }
                catch (AggregateException ex) { ExceptionDispatchInfo.Capture(ex.InnerExceptions[0]).Throw(); } // As if thrown here

                // Settled before anyone else sees the document: it is read from many threads, no reader races another on it
                _result.ComputeTotals();
                return _result;
            }

            // From the first child of the root to its end tag
            private void Walk()
            {
                while (_r.NodeType != XmlNodeType.None)
                {
                    if (_r.NodeType == XmlNodeType.EndElement)
                    {
                        if (_frames.Count == 0) return; // The root's own end tag
                        // A statement with several plans and none of its own ("MULTIPLE PLAN"): only its dispatcher,
                        // still a statement of the document
                        var closing = Top;
                        if (closing.IsStatement && closing.Dispatcher != null && closing.Created == null) AddPlanlessStatement();
                        _frames.RemoveAt(_frames.Count - 1);
                        _r.Read();
                        continue;
                    }
                    if (_r.NodeType != XmlNodeType.Element) { _r.Read(); continue; }

                    var name = _r.LocalName;
                    if (name == "QueryPlan") { ParseQueryPlan(); continue; }
                    if (name == "StatementSetOptions") { ReadSetOptions(); continue; }
                    if (name == "Dispatcher") { ReadDispatcher(); continue; }

                    var frame = new Frame { Name = name };
                    switch (name)
                    {
                        case "Batch": frame.BatchNumber = ++_batchCount; break;
                        case "CursorPlan":
                            frame.CursorActualType = Attr("CursorActualType");
                            frame.CursorRequestedType = Attr("CursorRequestedType");
                            frame.CursorName = Attr("CursorName");
                            frame.CursorConcurrency = Attr("CursorConcurrency");
                            frame.ForwardOnly = Attr("ForwardOnly");
                            break;
                        case "Operation": frame.OperationType = Attr("OperationType"); break;
                        case "ExternalDistributedComputation": frame.ExternalShowplan = Attr("EdcShowplanXml"); break;
                        case "UDF":
                            // The statements in it are the function's
                            frame.ProcName = Attr("ProcName");
                            frame.NativelyCompiled = Attr("IsNativelyCompiled");
                            break;
                        case "StoredProc":
                            // The procedure's statements; a direct child of Stmt* marks its statements as a call of it
                            // (it comes after the QueryPlan in the schema, so those already parsed are marked too)
                            frame.ProcName = Attr("ProcName");
                            frame.NativelyCompiled = Attr("IsNativelyCompiled");
                            var owner = Top;
                            if (owner != null && owner.IsStatement)
                            {
                                owner.Call = frame;
                                if (owner.Created != null) foreach (var st in owner.Created) Call(st, frame);
                            }
                            break;
                    }
                    if (Attr("StatementId") != null) ReadStatementAttributes(frame);
                    if (_r.IsEmptyElement) { _r.Read(); continue; } // Nothing below it, no end tag to pop
                    _frames.Add(frame);
                    _r.Read();
                }
            }

            // The attributes of a Stmt* element (it carries a StatementId): the statements under it take them
            private void ReadStatementAttributes(Frame frame)
            {
                frame.IsStatement = true;
                while (_r.MoveToNextAttribute())
                    switch (_r.LocalName)
                    {
                        case "StatementId": frame.StatementId = _r.Value; break;
                        case "StatementText": frame.StatementText = _r.Value; break;
                        case "StatementType": frame.StatementType = _r.Value; break;
                        case "StatementSubTreeCost": frame.SubTreeCost = _r.Value; break;
                        case "StatementEstRows": frame.EstRows = _r.Value; break;
                        case "StatementOptmLevel": frame.OptmLevel = _r.Value; break;
                        case "StatementOptmEarlyAbortReason": frame.EarlyAbortReason = _r.Value; break;
                        case "CardinalityEstimationModelVersion": frame.CeVersion = _r.Value; break;
                        case "QueryHash": frame.QueryHash = _r.Value; break;
                        case "QueryPlanHash": frame.QueryPlanHash = _r.Value; break;
                        case "ParentObjectId": frame.ParentObjectId = _r.Value; break;
                        case "BatchSqlHandle": frame.BatchSqlHandle = _r.Value; break;
                        case "StatementSqlHandle": frame.StatementSqlHandle = _r.Value; break;
                        case "RetrievedFromCache": frame.RetrievedFromCache = _r.Value; break;
                        case "BatchModeOnRowStoreUsed": frame.BatchModeOnRowStore = _r.Value; break;
                        default:
                            if (!IsXmlns && !Hidden.Contains(_r.LocalName))
                                (frame.Extras ?? (frame.Extras = new List<PlanExtra>())).Add(new PlanExtra(_r.LocalName, _r.Value));
                            break;
                    }
                _r.MoveToElement();
            }

            // StatementSetOptions as written (ANSI_NULLS="true", ...), for the statements of the Stmt* element it sits in
            private void ReadSetOptions()
            {
                var owner = Top;
                if (owner != null && owner.IsStatement)
                {
                    var options = new List<KeyValuePair<string, string>>();
                    while (_r.MoveToNextAttribute())
                        if (!IsXmlns) options.Add(new KeyValuePair<string, string>(_r.LocalName, _r.Value));
                    _r.MoveToElement();
                    owner.SetOptions = options;
                    if (owner.Created != null) foreach (var st in owner.Created) if (st.MutableSetOptions.Count == 0) st.MutableSetOptions.AddRange(options);
                }
                _r.Skip();
            }

            // Dispatcher: predicates that choose among a statement's plans, for the QueryPlans of its element: Stmt* (a
            // statement parsed already gets it too) or a cursor's Operation
            private void ReadDispatcher()
            {
                var owner = Top;
                var dispatcher = ReadElement();
                if (owner == null) return;
                var predicates = new List<DispatcherPredicate>();
                foreach (var p in dispatcher.Elements())
                {
                    var predicate = new DispatcherPredicate
                    {
                        Kind = p.Name.LocalName == "OptionalParameterPredicate" ? "Optional Parameter"
                             : p.Name.LocalName == "ParameterSensitivePredicate" ? "Parameter Sensitive"
                             : p.Name.LocalName,
                        Predicate = (string)p.Element(Ns + "Predicate")?.Element(El.ScalarOperator)?.Attribute(At.ScalarString),
                        LowBoundary = GetDouble(p, "LowBoundary"),
                        HighBoundary = GetDouble(p, "HighBoundary"),
                    };
                    foreach (var s in p.Elements(Ns + "StatisticsInfo")) predicate.MutableStatistics.Add(ReadStatisticsInfo(s));
                    predicates.Add(predicate);
                }
                owner.Dispatcher = predicates;
                if (owner.Created != null) foreach (var st in owner.Created) if (st.MutableDispatcher.Count == 0) st.MutableDispatcher.AddRange(predicates);
            }

            // A statement that calls a procedure (its Stmt* element has a StoredProc child): the procedure's name
            private static void Call(PlanStatement st, Frame storedProc)
            {
                st.IsStoredProcedure = true;
                st.Routine = storedProc.ProcName;
                st.RoutineKind = "Procedure";
                st.NativelyCompiled = Switch(storedProc.NativelyCompiled);
            }

            // The innermost open element, null above the first
            private Frame Top => _frames.Count > 0 ? _frames[_frames.Count - 1] : null;

            private Frame Nearest(Func<Frame, bool> match)
            {
                for (var i = _frames.Count - 1; i >= 0; i--) if (match(_frames[i])) return _frames[i];
                return null;
            }

            #endregion

            #region Statement

            // A QueryPlan and what the Stmt* element around it says, with the operator tree. Consumes the element
            private void ParseQueryPlan()
            {
                var stmt = NewStatement();
                stmt.DegreeOfParallelism = ParseInt(Attr("DegreeOfParallelism"));
                stmt.CompileTimeMs = ParseDouble(Attr("CompileTime"));
                stmt.CompileCpuMs = ParseDouble(Attr("CompileCPU"));
                stmt.CompileMemoryKb = ParseLong(Attr("CompileMemory"));
                stmt.CachedPlanSizeKb = ParseLong(Attr("CachedPlanSize"));
                stmt.NonParallelPlanReason = Attr("NonParallelPlanReason");
                stmt.ContainsInlineScalarTsqlUdfs = Switch(Attr("ContainsInlineScalarTsqlUdfs"));
                stmt.MemoryGrantKb = ParseLong(Attr("MemoryGrant"));
                stmt.QueryVariantId = ParseInt(Attr("QueryVariantID"));
                // The QueryPlan's attributes the model does not name
                while (_r.MoveToNextAttribute())
                    if (Array.IndexOf(QueryPlanAttributes, _r.LocalName) < 0 && !IsXmlns && !Hidden.Contains(_r.LocalName))
                        stmt.MutableExtras.Add(new PlanExtra(_r.LocalName, _r.Value));
                _r.MoveToElement();

                if (Enter())
                    while (NextChild())
                    {
                        switch (_r.LocalName)
                        {
                            case "QueryTimeStats":
                                stmt.CpuTimeMs = ParseLong(Attr("CpuTime"));
                                stmt.ElapsedTimeMs = ParseLong(Attr("ElapsedTime"));
                                stmt.UdfCpuTimeMs = ParseLong(Attr("UdfCpuTime"));
                                stmt.UdfElapsedTimeMs = ParseLong(Attr("UdfElapsedTime"));
                                _r.Skip();
                                break;
                            case "MemoryGrantInfo": stmt.MemoryGrant = ParseMemoryGrant(ReadElement()); break;
                            case "WaitStats": ParseWaits(ReadElement(), stmt); break;
                            case "ParameterList": ParseParameters(ReadElement(), stmt); break;
                            case "Warnings": ParseWarnings(ReadElement(), stmt, null, stmt.MutableWarnings); break;
                            case "MissingIndexes": ParseMissingIndexes(ReadElement(), stmt); break;
                            case "TraceFlags": ParseTraceFlags(ReadElement(), stmt); break;
                            case "OptimizerStatsUsage": ParseStatisticsUsage(ReadElement(), stmt); break;
                            case "OptimizerHardwareDependentProperties":
                                stmt.OptimizerHardware = new OptimizerHardware
                                {
                                    EstimatedAvailableMemoryGrant = ParseLong(Attr("EstimatedAvailableMemoryGrant")),
                                    EstimatedPagesCached = ParseLong(Attr("EstimatedPagesCached")),
                                    EstimatedAvailableDegreeOfParallelism = ParseInt(Attr("EstimatedAvailableDegreeOfParallelism")),
                                    MaxCompileMemory = ParseLong(Attr("MaxCompileMemory")),
                                };
                                _r.Skip();
                                break;
                            case "ThreadStat": ParseThreadStat(ReadElement(), stmt); break;
                            case "RelOp":
                                _deepest = 0;
                                var root = ParseRelOp(stmt, null);
                                stmt.OperatorDepth = Math.Max(stmt.OperatorDepth, _deepest);
                                if (stmt.Root == null) stmt.Root = root; // One RelOp per QueryPlan; a second one would be a malformed plan, its operators are kept but not the tree
                                break;
                            default:
                                if (Hidden.Contains(_r.LocalName)) _r.Skip();
                                else ReadExtraElement(null, stmt.MutableExtras);
                                break;
                        }
                    }

                if (stmt.Root != null && stmt.SubtreeCost <= 0) stmt.SubtreeCost = stmt.Root.SubtreeCost;
                Add(stmt);
            }

            // Statement of the Stmt* element on top with a dispatcher and no QueryPlan: no operators
            private void AddPlanlessStatement() => Add(NewStatement());

            // Derived warnings of a complete statement, worked out on another core while the reader goes on; Run waits
            // for them. No rule reads what the walk still sets later (StoredProc, StatementSetOptions)
            private void Add(PlanStatement stmt)
            {
                _finishing.Add(Task.Run(() => DeepTree.Walk(stmt, () => { Finish(stmt); return 0; })));
                _result.MutableStatements.Add(stmt);
            }

            // A statement with what its nearest Stmt* element and those around it say (header, batch, cursor, SET
            // options, dispatcher); the QueryPlan's figures are the caller's
            private PlanStatement NewStatement()
            {
                var stmtIndex = -1;
                for (var i = _frames.Count - 1; i >= 0; i--) if (_frames[i].IsStatement) { stmtIndex = i; break; }
                var stmtFrame = stmtIndex >= 0 ? _frames[stmtIndex] : null;
                var batch = Nearest(f => f.Name == "Batch");
                var routine = Nearest(f => f.Name == "StoredProc" || f.Name == "UDF");
                var parent = Top;
                // CursorPlan is a direct child of the Stmt* element (StmtCursor / CursorPlan / Operation / QueryPlan)
                var cursor = stmtIndex >= 0 && stmtIndex + 1 < _frames.Count && _frames[stmtIndex + 1].Name == "CursorPlan" ? _frames[stmtIndex + 1] : null;
                _fallbackId++;

                var stmt = new PlanStatement
                {
                    Plan = _result,
                    Index = _result.Statements.Count,
                    BatchIndex = batch?.BatchNumber ?? 1,
                    StatementKind = stmtFrame?.Name,
                    CursorOperation = parent?.Name == "Operation" ? parent.OperationType : null,
                    CursorType = cursor?.CursorActualType,
                    CursorRequestedType = cursor?.CursorRequestedType,
                    CursorName = cursor?.CursorName,
                    CursorConcurrency = cursor?.CursorConcurrency,
                    CursorForwardOnly = Switch(cursor?.ForwardOnly),
                    Routine = routine?.ProcName,
                    RoutineKind = routine == null ? null : routine.Name == "UDF" ? "Function" : "Procedure",
                    NativelyCompiled = Switch(routine?.NativelyCompiled),
                    ExternalShowplan = Nearest(f => f.Name == "ExternalDistributedComputation")?.ExternalShowplan,
                    StatementId = ParseInt(stmtFrame?.StatementId) ?? _fallbackId,
                    StatementType = stmtFrame?.StatementType,
                    StatementText = stmtFrame?.StatementText,
                    SubtreeCost = ParseDouble(stmtFrame?.SubTreeCost) ?? 0,
                    EstimateRows = ParseDouble(stmtFrame?.EstRows) ?? 0,
                    OptimizationLevel = stmtFrame?.OptmLevel,
                    EarlyAbortReason = stmtFrame?.EarlyAbortReason,
                    CardinalityEstimationModelVersion = ParseInt(stmtFrame?.CeVersion),
                    QueryHash = stmtFrame?.QueryHash,
                    QueryPlanHash = stmtFrame?.QueryPlanHash,
                    ParentObjectId = stmtFrame?.ParentObjectId,
                    BatchSqlHandle = stmtFrame?.BatchSqlHandle,
                    StatementSqlHandle = stmtFrame?.StatementSqlHandle,
                    RetrievedFromCache = Switch(stmtFrame?.RetrievedFromCache),
                    BatchModeOnRowStoreUsed = Switch(stmtFrame?.BatchModeOnRowStore),
                };
                if (stmtFrame?.Extras != null) stmt.MutableExtras.AddRange(stmtFrame.Extras);
                if (stmtFrame?.Call != null) Call(stmt, stmtFrame.Call);
                // The dispatcher of the element right above (the Stmt* element, a cursor's Operation)
                if (parent?.Dispatcher != null) stmt.MutableDispatcher.AddRange(parent.Dispatcher);
                if (stmtFrame != null)
                {
                    (stmtFrame.Created ?? (stmtFrame.Created = new List<PlanStatement>())).Add(stmt);
                    if (stmtFrame.SetOptions != null) stmt.MutableSetOptions.AddRange(stmtFrame.SetOptions);
                }
                return stmt;
            }

            private readonly List<Task> _finishing = new List<Task>();

            private static void Finish(PlanStatement stmt)
            {
                Analysis.PlanRules.Apply(stmt);
                foreach (var op in stmt.Operators) op.Freeze();
                stmt.ComputeTotals();
            }

            #endregion

            #region Operators

            // A RelOp and everything below it; the reader is on the RelOp start tag and ends after its end tag
            private PlanOperator ParseRelOp(PlanStatement stmt, PlanOperator parent)
            {
                // Recursive, about 4 KB of stack a level: where the caller's runs short, the rest is read on a stack of
                // its own (DeepTree)
                if (++_depth > DeepTree.MaxDepth) throw new FormatException("Operators are nested more than " + DeepTree.MaxDepth + " levels deep.");
                if (_depth > _deepest) _deepest = _depth;
                var op = HasStack() ? ReadRelOp(stmt, parent) : ReadRelOpOnStackOfItsOwn(stmt, parent);
                _depth--;
                return op;
            }

            private static bool HasStack()
            {
                try { System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack(); return true; }
                catch (InsufficientExecutionStackException) { return false; }
            }

            // A method of its own: written in ParseRelOp, the lambda's closure would be allocated on every operator
            private PlanOperator ReadRelOpOnStackOfItsOwn(PlanStatement stmt, PlanOperator parent) =>
                DeepTree.OnStackOfItsOwn(() => ReadRelOp(stmt, parent));

            private PlanOperator ReadRelOp(PlanStatement stmt, PlanOperator parent)
            {
                var op = new PlanOperator { Statement = stmt, Parent = parent, NodeId = -1 };
                double rebinds = 0, rewinds = 0;
                bool sawRebinds = false, sawRewinds = false;
                while (_r.MoveToNextAttribute())
                    switch (_r.LocalName)
                    {
                        case "NodeId": op.NodeId = ParseInt(_r.Value) ?? -1; break;
                        case "PhysicalOp": op.PhysicalOp = PooledValue(); break;
                        case "LogicalOp": op.LogicalOp = PooledValue(); break;
                        case "EstimateRows": op.EstimateRows = ParseDouble(_r.Value) ?? 0; break;
                        case "EstimateRebinds": rebinds = ParseDouble(_r.Value) ?? 0; sawRebinds = true; break;
                        case "EstimateRewinds": rewinds = ParseDouble(_r.Value) ?? 0; sawRewinds = true; break;
                        case "EstimateCPU": op.EstimateCpu = ParseDouble(_r.Value) ?? 0; break;
                        case "EstimateIO": op.EstimateIo = ParseDouble(_r.Value) ?? 0; break;
                        case "EstimatedTotalSubtreeCost": op.SubtreeCost = ParseDouble(_r.Value) ?? 0; break;
                        case "Parallel": op.Parallel = IsTrue(_r.Value); break;
                        case "EstimatedExecutionMode": op.EstimatedExecutionMode = PooledValue(); break;
                        case "AvgRowSize": op.AvgRowSize = ParseInt(_r.Value); break;
                        case "EstimatedRowsRead": op.EstimateRowsRead = ParseDouble(_r.Value); break;
                        case "EstimateRowsWithoutRowGoal": op.EstimateRowsWithoutRowGoal = ParseDouble(_r.Value); break;
                        case "TableCardinality": op.TableCardinality = ParseDouble(_r.Value); break;
                        default: AddExtraAttribute(op); break;
                    }
                _r.MoveToElement();
                // SSMS "Estimated Number of Executions" = 1 + rebinds + rewinds
                op.EstimateExecutions = 1 + rebinds + rewinds;
                if (sawRebinds) op.EstimateRebinds = rebinds;
                if (sawRewinds) op.EstimateRewinds = rewinds;

                var sawRuntimeInformation = false;
                var sawOperatorElement = false;
                if (Enter())
                    while (NextChild())
                    {
                        var name = _r.LocalName;
                        switch (name)
                        {
                            case "OutputList": ReadOutputList(op); break;
                            case "Warnings": ParseWarnings(ReadElement(), stmt, op.NodeId, op.MutableWarnings); break;
                            case "RunTimeInformation": sawRuntimeInformation = true; ReadRuntimeCounters(op); break;
                            case "RunTimePartitionSummary": ParsePartitions(ReadElement().Element(El.PartitionsAccessed), op); break;
                            case "MemoryFractions":
                                op.MemoryFractionInput = ParseDouble(Attr("Input"));
                                op.MemoryFractionOutput = ParseDouble(Attr("Output"));
                                _r.Skip();
                                break;
                            case "RelOp": ReadInput(op); break; // Not expected right under RelOp, kept as an input all the same
                            default:
                                if (Hidden.Contains(name)) SkipCollectingRelOps(op);
                                else if (!sawOperatorElement)
                                {
                                    // Operator-specific element (IndexScan, Hash, ...): the first not a RelOp meta one
                                    sawOperatorElement = true;
                                    op.ElementName = name;
                                    ReadOperatorElement(op);
                                }
                                else ReadExtraElement(op, op.MutableExtras);
                                break;
                        }
                    }

                op.ExecutionMode = string.IsNullOrEmpty(op.ActualExecutionMode) ? op.EstimatedExecutionMode : op.ActualExecutionMode;
                var kids = op.Children;
                _times.Add(op, kids);

                // A Compute Scalar evaluated later has no RunTimeInformation, so at the root the query's rows would
                // show as an estimate. It passes every row through once: rows and executions come from its input,
                // marked as inherited so no cardinality warning is raised twice
                if (!op.ActualRows.HasValue && !sawRuntimeInformation && op.PhysicalOp == "Compute Scalar"
                    && kids.Count == 1 && kids[0].ActualRows.HasValue)
                {
                    op.ActualRows = kids[0].ActualRows;
                    op.ActualExecutions = kids[0].ActualExecutions;
                    op.ActualRowsInherited = true;
                }

                stmt.MutableOperators.Add(op);
                return op;
            }

            // The true / false attributes of the operator-specific elements
            private static readonly Dictionary<string, OperatorSwitch> SwitchNames = new Dictionary<string, OperatorSwitch>(StringComparer.Ordinal)
            {
                ["Ordered"] = OperatorSwitch.Ordered, ["ForcedIndex"] = OperatorSwitch.ForcedIndex, ["ForceSeek"] = OperatorSwitch.ForceSeek, ["ForceScan"] = OperatorSwitch.ForceScan,
                ["NoExpandHint"] = OperatorSwitch.NoExpandHint, ["Lookup"] = OperatorSwitch.Lookup, ["ManyToMany"] = OperatorSwitch.ManyToMany, ["Partitioned"] = OperatorSwitch.Partitioned,
                ["Optimized"] = OperatorSwitch.Optimized, ["WithOrderedPrefetch"] = OperatorSwitch.WithOrderedPrefetch, ["WithUnorderedPrefetch"] = OperatorSwitch.WithUnorderedPrefetch,
                ["StartupExpression"] = OperatorSwitch.StartupExpression, ["Distinct"] = OperatorSwitch.Distinct, ["DMLRequestSort"] = OperatorSwitch.DmlRequestSort,
                ["RowCount"] = OperatorSwitch.RowCount, ["IsPercent"] = OperatorSwitch.IsPercent, ["WithTies"] = OperatorSwitch.WithTies, ["Stack"] = OperatorSwitch.Stack,
                ["BitmapCreator"] = OperatorSwitch.BitmapCreator,
            };

            // Operator-specific element: object, predicates (ScalarString only), seek predicates, key lists, order /
            // group by, defined values, flags and the input RelOps
            private void ReadOperatorElement(PlanOperator op)
            {
                while (_r.MoveToNextAttribute())
                    switch (_r.LocalName)
                    {
                        case "ScanDirection": op.ScanDirection = PooledValue(); break;
                        case "Storage": op.Storage = PooledValue(); break;
                        case "PartitioningType": op.PartitioningType = PooledValue(); break;
                        case "UDXName": op.UdxName = PooledValue(); break;
                        case "Rows" when op.ElementName == "TopSort": op.TopRows = ParseInt(_r.Value); break;
                        default:
                            if (SwitchNames.TryGetValue(_r.LocalName, out var s)) op.SetSwitch(s, IsTrue(_r.Value));
                            else AddExtraAttribute(op);
                            break;
                    }
                _r.MoveToElement();

                if (!Enter()) return;
                // The first element of each kind counts (what XElement.Element gave)
                bool sawPredicate = false, sawProbeResidual = false, sawResidual = false, sawTop = false;
                bool sawHashBuild = false, sawHashProbe = false, sawOuter = false, sawGroupBy = false, sawOrderBy = false, sawDefined = false;
                XElement seekPredicates = null, seekPredicateNew = null, seekPredicate = null;
                while (NextChild())
                {
                    switch (_r.LocalName)
                    {
                        case "Object":
                            {
                                var o = new PlanObject
                                {
                                    Database = PooledAttr("Database"),
                                    Schema = PooledAttr("Schema"),
                                    Table = PooledAttr("Table"),
                                    Index = PooledAttr("Index"),
                                    Alias = PooledAttr("Alias"),
                                    IndexKind = PooledAttr("IndexKind"),
                                    Storage = PooledAttr("Storage"),
                                    Filtered = PooledAttr("Filtered"), // Not @TableReferenceId: an internal id
                                    Server = PooledAttr("Server"),
                                    CloneAccessScope = PooledAttr("CloneAccessScope"),
                                    OnlineInbuildIndex = PooledAttr("OnlineInbuildIndex"),
                                    OnlineIndexBuildMappingIndex = PooledAttr("OnlineIndexBuildMappingIndex"),
                                    GraphWorkTableType = PooledAttr("GraphWorkTableType"),
                                    GraphWorkTableIdentifier = PooledAttr("GraphWorkTableIdentifier"),
                                };
                                if (op.Object == null)
                                {
                                    op.Object = o;
                                    op.ObjectName = Pooled(FormatObject(o));
                                }
                                else
                                {
                                    // The list is kept only when there are several
                                    if (op.MutableObjects.Count == 0) op.MutableObjects.Add(op.Object);
                                    op.MutableObjects.Add(o);
                                }
                            }
                            SkipCollectingRelOps(op);
                            break;
                        case "Predicate":
                            if (!sawPredicate) { sawPredicate = true; op.Predicate = ReadScalarString(op); } else SkipCollectingRelOps(op);
                            break;
                        case "ProbeResidual":
                            if (!sawProbeResidual) { sawProbeResidual = true; op.ProbeResidual = ReadScalarString(op); } else SkipCollectingRelOps(op);
                            break;
                        case "Residual":
                            if (!sawResidual) { sawResidual = true; op.Residual = ReadScalarString(op); } else SkipCollectingRelOps(op);
                            break;
                        case "TopExpression":
                            if (!sawTop) { sawTop = true; op.TopExpression = ReadScalarString(op); } else SkipCollectingRelOps(op);
                            break;
                        // IndexScan: SeekPredicates; Spool: one SeekPredicateNew, or SeekPredicate in pre-2012 plans
                        case "SeekPredicates": if (seekPredicates == null) seekPredicates = ReadShallowElement(op); else SkipCollectingRelOps(op); break;
                        case "SeekPredicateNew": if (seekPredicateNew == null) seekPredicateNew = ReadShallowElement(op); else SkipCollectingRelOps(op); break;
                        case "SeekPredicate": if (seekPredicate == null) seekPredicate = ReadShallowElement(op); else SkipCollectingRelOps(op); break;
                        case "HashKeysBuild": if (!sawHashBuild) { sawHashBuild = true; ReadColumnRefs(op, op.MutableHashKeysBuild); } else SkipCollectingRelOps(op); break;
                        case "HashKeysProbe": if (!sawHashProbe) { sawHashProbe = true; ReadColumnRefs(op, op.MutableHashKeysProbe); } else SkipCollectingRelOps(op); break;
                        case "OuterReferences": if (!sawOuter) { sawOuter = true; ReadColumnRefs(op, op.MutableOuterReferences); } else SkipCollectingRelOps(op); break;
                        case "GroupBy": if (!sawGroupBy) { sawGroupBy = true; ReadColumnRefs(op, op.MutableGroupBy); } else SkipCollectingRelOps(op); break;
                        case "OrderBy": if (!sawOrderBy) { sawOrderBy = true; ReadOrderBy(op); } else SkipCollectingRelOps(op); break;
                        case "DefinedValues":
                            if (!sawDefined) { sawDefined = true; ReadDefinedValues(op); } else SkipCollectingRelOps(op);
                            break;
                        case "SetPredicate":
                            var type = Pooled(Attr("SetPredicateType"));
                            var assignments = ReadScalarString(op);
                            if (assignments != null) op.MutableSetPredicates.Add(new KeyValuePair<string, string>(type, assignments));
                            break;
                        case "PassThru": if (op.PassThru == null) op.PassThru = ReadScalarString(op); else SkipCollectingRelOps(op); break;
                        case "BuildResidual": if (op.BuildResidual == null) op.BuildResidual = ReadScalarString(op); else SkipCollectingRelOps(op); break;
                        case "OuterSideJoinColumns": ReadColumnRefs(op, op.MutableOuterSideJoinColumns); break;
                        case "InnerSideJoinColumns": ReadColumnRefs(op, op.MutableInnerSideJoinColumns); break;
                        case "PartitionColumns": ReadColumnRefs(op, op.MutablePartitionColumns); break;
                        case "UsedUDXColumns": ReadColumnRefs(op, op.MutableUdxColumns); break;
                        case "ParameterList": ReadScalarStrings(op, op.MutableParameterList); break;
                        case "NamedParameterList": ReadNamedParameters(op); break;
                        case "Values": ReadValues(op); break;
                        case "RelOp": ReadInput(op); break;
                        // Anything else may still hold an input RelOp somewhere below
                        default: if (Hidden.Contains(_r.LocalName)) SkipCollectingRelOps(op); else ReadExtraElement(op, op.MutableExtras); break;
                    }
                }

                var seek = seekPredicates ?? seekPredicateNew ?? seekPredicate;
                if (seek != null)
                {
                    FormatSeekPredicates(seek, out var fullLines, out var shortLines);
                    op.SeekPredicateLines = fullLines;
                    op.SeekPredicate = shortLines.Count == 0 ? null : string.Join("; ", shortLines);
                }
            }

            #endregion

            #region Lists and extra parts

            // DefinedValues: "column = expression", the column alone without one (a scan's), a ValueVector as "(a, b)",
            // computed columns marked; cut for the tooltip (a CASE can run to kilobytes), never dropped. Read as it
            // streams: scans list every column they read
            private void ReadDefinedValues(PlanOperator op)
            {
                if (!Enter()) return;
                while (NextChild())
                {
                    if (_r.LocalName != "DefinedValue" || _r.IsEmptyElement) { SkipCollectingRelOps(op); continue; }
                    string columns = null, expr = null;
                    var sawExpr = false;
                    _r.Read();
                    while (NextChild())
                    {
                        if (_r.LocalName == "ValueVector")
                        {
                            var vector = new List<string>();
                            ReadColumnRefs(op, vector);
                            var set = "(" + string.Join(", ", vector) + ")";
                            columns = columns == null ? set : columns + ", " + set;
                            continue;
                        }
                        if (_r.LocalName == "ColumnReference")
                        {
                            var column = IsTrue(Attr("ComputedColumn")) ? FullColumn() + " (computed)" : FullColumn();
                            columns = columns == null ? column : columns + ", " + column;
                        }
                        else if (!sawExpr && _r.LocalName == "ScalarOperator") { sawExpr = true; expr = Attr("ScalarString"); }
                        SkipCollectingRelOps(op); // An expression's tree: an input RelOp inside is still parsed
                    }
                    if (columns == null) continue;
                    var line = expr == null ? columns : columns + " = " + expr;
                    op.MutableDefinedValues.Add(line.Length <= 400 ? line : line.Substring(0, 397) + "...");
                }
            }

            // OutputList: one short column name per ColumnReference child
            private void ReadOutputList(PlanOperator op)
            {
                if (!Enter()) return;
                _columns.Clear();
                while (NextChild())
                {
                    if (_r.LocalName == "ColumnReference") _columns.Add(ShortColumn());
                    _r.Skip();
                }
                if (_columns.Count == 0) return;
                // The operators a row goes through mostly put out the same columns: one array for all of them
                var list = _columns.ToArray();
                if (!_outputLists.TryGetValue(list, out var shared)) _outputLists.Add(list, shared = list);
                op.OutputList = shared;
            }

            // The qualified column names of a container's ColumnReference children into target
            private void ReadColumnRefs(PlanOperator op, List<string> target)
            {
                if (!Enter()) return;
                while (NextChild())
                {
                    if (_r.LocalName == "ColumnReference") target.Add(FullColumn());
                    SkipCollectingRelOps(op);
                }
            }

            // Attributes and elements no panel shows (internal ids, columns, server info): not read into the model
            private static readonly HashSet<string> Hidden = new HashSet<string>(StringComparer.Ordinal)
            {
                "PrimaryNodeId", "SegmentColumn", "ActionColumn", "InternalInfo",
                "DatabaseContextSettingsId", "StatementCompId", "SecurityPolicyApplied", "StatementParameterizationType", // A statement's
                "CardinalityFeedback", // A statement's (SQL Server 2025): internal hashes of expressions and their figures, undocumented
            };

            // The QueryPlan's attributes the model reads
            private static readonly string[] QueryPlanAttributes =
                { "DegreeOfParallelism", "MemoryGrant", "CachedPlanSize", "CompileTime", "CompileCPU", "CompileMemory", "NonParallelPlanReason", "QueryVariantID", "ContainsInlineScalarTsqlUdfs" };

            // A switch as the plan writes it (true / false, 1 / 0); null when it leaves it out
            private static bool? Switch(string value) => value == null ? (bool?)null : IsTrue(value);

            // The attribute the reader is on as an extra of the operator (PlanOperator.Extras), unless it is hidden
            private void AddExtraAttribute(PlanOperator op)
            {
                if (IsXmlns || Hidden.Contains(_r.LocalName)) return;
                op.MutableExtras.Add(new PlanExtra(Pooled(_r.LocalName), PooledValue()));
            }

            // Current element as an extra: attributes ("Name: value"), expressions, columns and text in document order,
            // separated by commas; nothing when empty. An input RelOp inside is parsed
            private void ReadExtraElement(PlanOperator op, List<PlanExtra> target)
            {
                var name = _r.LocalName;
                var parts = new List<string>();
                ReadExtraParts(op, parts);
                if (parts.Count > 0) target.Add(new PlanExtra(Pooled(name), string.Join(", ", parts)));
            }

            // Reads through the current element: an operator's collects the input RelOps, a statement's (op null) skips them
            private void SkipPart(PlanOperator op)
            {
                if (op == null) _r.Skip();
                else SkipCollectingRelOps(op);
            }

            private void ReadExtraParts(PlanOperator op, List<string> parts)
            {
                while (_r.MoveToNextAttribute())
                    if (!IsXmlns) parts.Add(_r.LocalName + ": " + _r.Value);
                _r.MoveToElement();
                if (!Enter()) return;
                while (_r.NodeType != XmlNodeType.EndElement)
                {
                    if (_r.NodeType == XmlNodeType.Text || _r.NodeType == XmlNodeType.CDATA)
                    {
                        if (!string.IsNullOrWhiteSpace(_r.Value)) parts.Add(_r.Value.Trim());
                        _r.Read();
                        continue;
                    }
                    if (_r.NodeType != XmlNodeType.Element) { _r.Read(); continue; }
                    switch (_r.LocalName)
                    {
                        case "ScalarOperator": parts.Add(Attr("ScalarString") ?? ""); SkipPart(op); break;
                        case "ColumnReference": parts.Add(FullColumn()); SkipPart(op); break;
                        case "Object": case "Spatial": parts.Add(ObjectPath()); SkipPart(op); break; // An indexed view, an unmatched index, a spatial one
                        case "RelOp": if (op == null) _r.Skip(); else ReadInput(op); break;
                        default: ReadExtraParts(op, parts); break;
                    }
                }
                _r.ReadEndElement();
            }

            // The ScalarStrings of a container's ScalarOperator children into target (a parameter list)
            private void ReadScalarStrings(PlanOperator op, List<string> target)
            {
                if (!Enter()) return;
                while (NextChild())
                {
                    if (_r.LocalName == "ScalarOperator") target.Add(Attr("ScalarString") ?? "");
                    SkipCollectingRelOps(op);
                }
            }

            // NamedParameterList (a Vector Index Seek's): "NAME = expression" per NamedParameter
            private void ReadNamedParameters(PlanOperator op)
            {
                if (!Enter()) return;
                while (NextChild())
                {
                    if (_r.LocalName != "NamedParameter") { SkipCollectingRelOps(op); continue; }
                    var name = Attr("Name");
                    var value = ReadScalarString(op);
                    op.MutableNamedParameters.Add(name == null ? value ?? "" : name + " = " + value);
                }
            }

            // Constant Scan's Values: a line per Row, its expressions separated by commas
            private void ReadValues(PlanOperator op)
            {
                if (!Enter()) return;
                var row = new List<string>();
                while (NextChild())
                {
                    if (_r.LocalName != "Row") { SkipCollectingRelOps(op); continue; }
                    row.Clear();
                    ReadScalarStrings(op, row);
                    op.MutableValues.Add(string.Join(", ", row));
                }
            }

            // OrderBy / OrderByColumn: the column with " Ascending" / " Descending"
            private void ReadOrderBy(PlanOperator op)
            {
                if (!Enter()) return;
                while (NextChild())
                {
                    if (_r.LocalName != "OrderByColumn") { SkipCollectingRelOps(op); continue; }
                    var direction = IsTrue(Attr("Ascending")) ? " Ascending" : " Descending";
                    var column = "";
                    var sawColumn = false;
                    if (Enter())
                        while (NextChild())
                        {
                            if (!sawColumn && _r.LocalName == "ColumnReference") { sawColumn = true; column = FullColumn(); }
                            SkipCollectingRelOps(op);
                        }
                    op.MutableOrderBy.Add(column + direction);
                }
            }

            #endregion

            #region Runtime counters

            // Counters of RunTimeCountersPerThread. Not read (ThreadCounter): page server and HPC counters, timestamps,
            // SchedulerId, TaskAddr, BrickId
            private static readonly Dictionary<string, ThreadCounter> CounterNames = new Dictionary<string, ThreadCounter>(StringComparer.Ordinal)
            {
                ["ActualRows"] = ThreadCounter.Rows, ["ActualRowsRead"] = ThreadCounter.RowsRead, ["Batches"] = ThreadCounter.Batches,
                ["ActualRebinds"] = ThreadCounter.Rebinds, ["ActualRewinds"] = ThreadCounter.Rewinds, ["ActualEndOfScans"] = ThreadCounter.EndOfScans,
                ["ActualExecutions"] = ThreadCounter.Executions, ["ActualLogicalReads"] = ThreadCounter.LogicalReads, ["ActualPhysicalReads"] = ThreadCounter.PhysicalReads,
                ["ActualReadAheads"] = ThreadCounter.ReadAheads, ["ActualLobLogicalReads"] = ThreadCounter.LobLogicalReads, ["ActualLobPhysicalReads"] = ThreadCounter.LobPhysicalReads,
                ["ActualLobReadAheads"] = ThreadCounter.LobReadAheads, ["ActualScans"] = ThreadCounter.Scans, ["ActualElapsedms"] = ThreadCounter.ElapsedMs,
                ["ActualCPUms"] = ThreadCounter.CpuMs, ["RowRequalifications"] = ThreadCounter.RowRequalifications, ["InputMemoryGrant"] = ThreadCounter.InputMemoryGrant,
                ["OutputMemoryGrant"] = ThreadCounter.OutputMemoryGrant, ["UsedMemoryGrant"] = ThreadCounter.UsedMemoryGrant, ["SegmentReads"] = ThreadCounter.SegmentReads,
                ["SegmentSkips"] = ThreadCounter.SegmentSkips, ["ActualLocallyAggregatedRows"] = ThreadCounter.LocallyAggregatedRows,
            };
            // Attributes of the thread before and their counters by place: threads write the same ones in the same
            // order, so a name is looked up only where it differs (names are compared as objects)
            private readonly string[] _nameAt = new string[40];
            private readonly int[] _counterAt = new int[40];

            // The counter in the attribute the reader is on, by its place in the thread; -1 when it is none
            private int CounterAt(int at)
            {
                var name = _r.LocalName;
                if (at < _nameAt.Length && ReferenceEquals(_nameAt[at], name)) return _counterAt[at];
                var counter = CounterNames.TryGetValue(name, out var c) ? (int)c : -1;
                if (at < _nameAt.Length) { _nameAt[at] = name; _counterAt[at] = counter; }
                return counter;
            }

            // Runtime counters: sums over the threads, elapsed the slowest thread's (in a parallel branch plus thread
            // 0's offset: OperatorTimes.BranchElapsed), each thread's when there are several. The actual mode is only
            // here, the same on every thread. Counters without ActualRows: 0 rows
            private void ReadRuntimeCounters(PlanOperator op)
            {
                var anyThread = false;
                var sumSet = 0; // The counters of _sums any thread writes
                long? zeroElapsed = null, workerElapsed = null;
                _threads.Reset();
                if (Enter())
                    while (NextChild())
                    {
                        if (_r.LocalName != "RunTimeCountersPerThread") { _r.Skip(); continue; }
                        anyThread = true;
                        // One walk over the attributes: nearly every one is wanted and is seen exactly once
                        var thread = 0;
                        var written = 0; // The counters this thread writes (_counters), a bit each
                        for (var at = 0; _r.MoveToNextAttribute(); at++)
                        {
                            var counter = CounterAt(at);
                            if (counter >= 0)
                            {
                                var v = LongValue();
                                if (v.HasValue) { _counters[counter] = v.Value; written |= 1 << counter; }
                                continue;
                            }
                            switch (_r.LocalName)
                            {
                                case "Thread": thread = ToInt(LongValue()) ?? 0; break;
                                case "ActualExecutionMode": if (op.ActualExecutionMode == null) op.ActualExecutionMode = PooledValue(); break;
                                case "ActualJoinType": if (op.ActualJoinType == null) op.ActualJoinType = PooledValue(); break;
                                case "IsInterleavedExecuted": if (op.IsInterleavedExecuted != true) op.SetSwitch(OperatorSwitch.IsInterleavedExecuted, IsTrue(_r.Value)); break;
                            }
                        }
                        _r.MoveToElement();
                        // The operator's: the sums, the elapsed time the slowest thread's
                        var nonZero = 0;
                        for (int w = written, c = 0; w != 0; w >>= 1, c++)
                        {
                            if ((w & 1) == 0) continue;
                            var v = _counters[c];
                            if (v != 0) nonZero |= 1 << c;
                            if ((sumSet >> c & 1) == 0) _sums[c] = v;
                            else _sums[c] = c == (int)ThreadCounter.ElapsedMs ? Math.Max(_sums[c], v) : _sums[c] + v;
                        }
                        sumSet |= written;
                        if ((written >> (int)ThreadCounter.ElapsedMs & 1) != 0)
                        {
                            var elapsed = _counters[(int)ThreadCounter.ElapsedMs];
                            if (thread == 0) zeroElapsed = elapsed;
                            else workerElapsed = Math.Max(workerElapsed ?? 0, elapsed);
                        }
                        _threads.Add(thread, written, nonZero, _counters);
                        _r.Skip();
                    }
                if (anyThread && (sumSet & 1 << (int)ThreadCounter.Rows) == 0) { _sums[(int)ThreadCounter.Rows] = 0; sumSet |= 1 << (int)ThreadCounter.Rows; }
                if (workerElapsed.HasValue) _sums[(int)ThreadCounter.ElapsedMs] = _times.BranchElapsed(op, zeroElapsed, workerElapsed.Value);
                op.SetCounters(sumSet, _sums);
                op.SetThreads(_threads.ToArray());
            }

            #endregion

            #region Reader helpers

            // Steps into the element the reader is on; an empty one is read past (false)
            private bool Enter()
            {
                var empty = _r.IsEmptyElement;
                _r.Read();
                return !empty;
            }

            // Moves to the next child element; after the last one reads past the parent's end tag (false)
            private bool NextChild()
            {
                while (_r.NodeType != XmlNodeType.EndElement)
                {
                    if (_r.NodeType == XmlNodeType.Element) return true;
                    _r.Read();
                }
                _r.ReadEndElement();
                return false;
            }

            // The attribute the reader is on declares a namespace, it is not the plan's data
            private bool IsXmlns => _r.NamespaceURI == "http://www.w3.org/2000/xmlns/";

            // The RelOp the reader is on as the next input of the operator
            private void ReadInput(PlanOperator op) => op.MutableChildren.Add(ParseRelOp(op.Statement, op));

            // ScalarString of the first ScalarOperator child; expression trees are read through, not built (an input
            // RelOp inside is still parsed)
            private string ReadScalarString(PlanOperator op)
            {
                string result = null;
                if (!Enter()) return null;
                var sawScalar = false;
                while (NextChild())
                {
                    if (!sawScalar && _r.LocalName == "ScalarOperator") { sawScalar = true; result = Attr("ScalarString"); }
                    SkipCollectingRelOps(op);
                }
                return result;
            }

            // Reads through the current element without building anything; a RelOp inside is an input of op and is
            // parsed (subquery plans sit under scalar expressions). Ends after the end tag
            private void SkipCollectingRelOps(PlanOperator op)
            {
                if (_r.IsEmptyElement) { _r.Read(); return; }
                var depth = _r.Depth;
                _r.Read();
                while (!(_r.NodeType == XmlNodeType.EndElement && _r.Depth == depth))
                {
                    if (_r.NodeType == XmlNodeType.Element && _r.LocalName == "RelOp") { ReadInput(op); continue; }
                    if (_r.NodeType == XmlNodeType.None) return; // Malformed: the reader has thrown by now or will
                    _r.Read();
                }
                _r.ReadEndElement();
            }

            // Current element as a small XElement tree (grant, waits, warnings, ...); ends after its end tag
            private XElement ReadElement() => (XElement)XNode.ReadFrom(_r);

            // Like ReadElement, but a ScalarOperator keeps only its attributes: a seek predicate wants the
            // ScalarString, not the tree behind it (an input RelOp inside is parsed)
            private XElement ReadShallowElement(PlanOperator op)
            {
                var el = new XElement(XName.Get(_r.LocalName, _r.NamespaceURI));
                CopyAttributes(el);
                if (!Enter()) return el;
                while (_r.NodeType != XmlNodeType.EndElement)
                {
                    switch (_r.NodeType)
                    {
                        case XmlNodeType.Element:
                            if (_r.LocalName == "ScalarOperator")
                            {
                                var scalar = new XElement(XName.Get(_r.LocalName, _r.NamespaceURI));
                                CopyAttributes(scalar);
                                el.Add(scalar);
                                SkipCollectingRelOps(op);
                            }
                            else el.Add(ReadShallowElement(op));
                            break;
                        case XmlNodeType.Text: case XmlNodeType.CDATA: el.Add(new XText(_r.Value)); _r.Read(); break;
                        default: _r.Read(); break;
                    }
                }
                _r.ReadEndElement();
                return el;
            }

            private void CopyAttributes(XElement el)
            {
                while (_r.MoveToNextAttribute())
                    if (!IsXmlns) el.SetAttributeValue(XName.Get(_r.LocalName, _r.NamespaceURI), _r.Value);
                _r.MoveToElement();
            }

            // A part of a qualified name, from its attribute: bracketed unless the plan already wrote the brackets
            private void AppendNamePart(string attribute)
            {
                if (!_r.MoveToAttribute(attribute, "")) return;
                var before = _length;
                if (before > 0) Append('.');
                var start = _length;
                Append('[');
                AppendValue();
                if (_length == start + 1) _length = before; // Empty
                else if (_text[start + 1] != '[') Append(']');
                else
                {
                    _length--;
                    Array.Copy(_text, start + 1, _text, start, _length - start);
                }
            }

            // The Object element the reader is on as a name: server to index, bracketed, dotted
            private string ObjectPath()
            {
                _length = 0;
                AppendNamePart("Server");
                AppendNamePart("Database");
                AppendNamePart("Schema");
                AppendNamePart("Table");
                AppendNamePart("Index");
                _r.MoveToElement();
                return PooledText();
            }

            // [db].[schema].[table].[column] as alias (SSMS tooltip style), from the ColumnReference the reader is on
            private string FullColumn()
            {
                _length = 0;
                AppendNamePart("Server"); // A linked server's column
                AppendNamePart("Database");
                AppendNamePart("Schema");
                AppendNamePart("Table");
                AppendNamePart("Column");
                if (_r.MoveToAttribute("Alias", ""))
                {
                    var before = _length;
                    foreach (var c in " as ") Append(c);
                    AppendValue();
                    if (_length == before + 4) _length = before; // Empty
                }
                _r.MoveToElement();
                return PooledText(); // The same key columns recur in the joins and sorts of a plan
            }

            // Output list style: column prefixed with the alias (or table, unbracketed) when there is one
            private string ShortColumn()
            {
                // One walk for the places: most columns of a plan are read here, a search by name for each is slower
                int alias = -1, table = -1, column = -1;
                for (var at = 0; _r.MoveToNextAttribute(); at++)
                    switch (_r.LocalName)
                    {
                        case "Alias": alias = at; break;
                        case "Table": table = at; break;
                        case "Column": column = at; break;
                    }
                _length = 0;
                AppendValueAt(alias >= 0 ? alias : table);
                if (_length > 0)
                {
                    if (_length >= 2 && _text[0] == '[' && _text[_length - 1] == ']')
                    {
                        _length -= 2;
                        Array.Copy(_text, 1, _text, 0, _length);
                    }
                    Append('.');
                }
                AppendValueAt(column);
                _r.MoveToElement();
                return PooledText(); // A column flows through every operator above its scan: one string for all of them
            }

            #endregion
        }

        #endregion

        #region Statement parts (small XElement subtrees)

        private static MemoryGrantInfo ParseMemoryGrant(XElement grant)
        {
            return new MemoryGrantInfo
            {
                SerialRequiredMemory = GetLong(grant, "SerialRequiredMemory"),
                SerialDesiredMemory = GetLong(grant, "SerialDesiredMemory"),
                RequiredMemory = GetLong(grant, "RequiredMemory"),
                DesiredMemory = GetLong(grant, "DesiredMemory"),
                RequestedMemory = GetLong(grant, "RequestedMemory"),
                GrantWaitTime = GetLong(grant, "GrantWaitTime"),
                GrantedMemory = GetLong(grant, "GrantedMemory"),
                MaxUsedMemory = GetLong(grant, "MaxUsedMemory"),
                MaxQueryMemory = GetLong(grant, "MaxQueryMemory"),
                LastRequestedMemory = GetLong(grant, "LastRequestedMemory"),
                MemoryGrantFeedbackAdjusted = (string)grant.Attribute("IsMemoryGrantFeedbackAdjusted") // "No: First Execution", "Yes: Adjusting", ...
            };
        }

        private static void ParseWaits(XElement waitStats, PlanStatement stmt)
        {
            foreach (var w in waitStats.Elements(Ns + "Wait"))
            {
                var type = (string)w.Attribute("WaitType");
                if (string.IsNullOrEmpty(type)) continue;
                stmt.MutableWaits.Add(new PlanWait { WaitType = type, WaitTimeMs = GetLong(w, "WaitTimeMs") ?? 0, WaitCount = GetLong(w, "WaitCount") ?? 0 });
            }
        }

        // Statement's parameters; their text form (ParameterList) is built on demand, so only that the element was
        // there is kept
        private static void ParseParameters(XElement paramList, PlanStatement stmt)
        {
            stmt.HasParameterList = true;
            foreach (var c in paramList.Elements(El.ColumnReference))
            {
                var name = (string)c.Attribute("Column");
                if (string.IsNullOrEmpty(name)) continue;
                stmt.MutableParameters.Add(new PlanParameter
                {
                    Name = name,
                    DataType = (string)c.Attribute("ParameterDataType"),
                    CompiledValue = (string)c.Attribute("ParameterCompiledValue"),
                    RuntimeValue = (string)c.Attribute("ParameterRuntimeValue")
                });
            }
        }

        private static void ParseMissingIndexes(XElement mi, PlanStatement stmt)
        {
            foreach (var group in mi.Elements(Ns + "MissingIndexGroup"))
            {
                var impact = GetDouble(group, "Impact") ?? 0;
                foreach (var idx in group.Elements(Ns + "MissingIndex"))
                {
                    var m = new MissingIndex
                    {
                        StatementId = stmt.StatementId,
                        Impact = impact,
                        Database = (string)idx.Attribute("Database"),
                        Schema = (string)idx.Attribute("Schema"),
                        Table = (string)idx.Attribute("Table")
                    };
                    foreach (var cg in idx.Elements(Ns + "ColumnGroup"))
                    {
                        var cols = cg.Elements(Ns + "Column").Select(c => (string)c.Attribute("Name"));
                        switch ((string)cg.Attribute("Usage"))
                        {
                            case "EQUALITY": m.MutableEqualityColumns.AddRange(cols); break;
                            case "INEQUALITY": m.MutableInequalityColumns.AddRange(cols); break;
                            case "INCLUDE": m.MutableIncludeColumns.AddRange(cols); break;
                        }
                    }
                    stmt.MutableMissingIndexes.Add(m);
                }
            }
        }

        // One TraceFlags element of the QueryPlan: compile time or run time, a list of TraceFlag
        private static void ParseTraceFlags(XElement group, PlanStatement stmt)
        {
            var target = GetBool(group, "IsCompileTime") ? stmt.MutableCompileTimeTraceFlags : stmt.MutableRuntimeTraceFlags;
            foreach (var f in group.Elements(Ns + "TraceFlag"))
            {
                var value = GetInt(f, "Value");
                if (value.HasValue) target.Add(new PlanTraceFlag { Value = value.Value, Scope = (string)f.Attribute("Scope") });
            }
        }

        // ThreadStat: the branches and threads of a parallel plan, the threads reserved per node
        private static void ParseThreadStat(XElement stat, PlanStatement stmt)
        {
            stmt.ThreadBranches = GetInt(stat, "Branches");
            stmt.UsedThreads = GetInt(stat, "UsedThreads");
            foreach (var r in stat.Elements(Ns + "ThreadReservation"))
                stmt.MutableThreadReservations.Add(new KeyValuePair<int, int>(GetInt(r, "NodeId") ?? 0, GetInt(r, "ReservedThreads") ?? 0));
        }

        // OptimizerStatsUsage/StatisticsInfo: statistics the optimizer loaded, with modifications, sampling and last update
        private static void ParseStatisticsUsage(XElement usage, PlanStatement stmt)
        {
            foreach (var s in usage.Elements(Ns + "StatisticsInfo")) stmt.MutableStatisticsUsed.Add(ReadStatisticsInfo(s));
        }

        // A StatisticsInfo element (the optimizer's statistics usage, a dispatcher's predicate)
        private static StatisticsInfo ReadStatisticsInfo(XElement s)
        {
            var lastUpdate = (string)s.Attribute("LastUpdate");
            return new StatisticsInfo
            {
                Database = (string)s.Attribute("Database"),
                Schema = (string)s.Attribute("Schema"),
                Table = (string)s.Attribute("Table"),
                Statistics = (string)s.Attribute("Statistics"),
                ModificationCount = GetLong(s, "ModificationCount"),
                SamplingPercent = GetDouble(s, "SamplingPercent"),
                // Server's local time without a zone ("2026-09-23T07:23:40.95"): kept as such, never shifted
                LastUpdate = DateTime.TryParse(lastUpdate, CultureInfo.InvariantCulture, DateTimeStyles.None, out var when) ? when : (DateTime?)null
            };
        }

        #endregion

        #region Operator parts (small XElement subtrees)

        private static void ParsePartitions(XElement partitions, PlanOperator op)
        {
            if (partitions == null) return;
            op.PartitionsAccessed = GetInt(partitions, At.PartitionCount);
            foreach (var range in partitions.Elements(El.PartitionRange))
            {
                var start = (string)range.Attribute(At.Start);
                var end = (string)range.Attribute(At.End);
                if (string.IsNullOrEmpty(start)) continue;
                op.MutablePartitionRanges.Add(string.IsNullOrEmpty(end) || end == start ? start : start + ".." + end);
            }
        }

        #endregion

        #region XML warnings

        private static void ParseWarnings(XElement warnings, PlanStatement stmt, int? nodeId, List<PlanWarning> target)
        {
            var statementId = stmt.StatementId;

            // Boolean warnings as attributes: NoJoinPredicate, UnmatchedIndexes, SpatialGuess, FullUpdateForOnlineIndexBuild
            foreach (var attr in warnings.Attributes())
            {
                if (IsTrue(attr.Value))
                    target.Add(new PlanWarning
                    {
                        Statement = stmt, StatementId = statementId, NodeId = nodeId,
                        Type = attr.Name.LocalName, Details = "", Message = WarningMessage(attr.Name.LocalName)
                    });
            }

            foreach (var same in warnings.Elements().GroupBy(WarningGroup).Select(g => g.ToArray()))
            {
                var type = same[0].Name.LocalName;
                var details = string.Join("; ", same.Select(WarningDetails).Where(d => d.Length > 0));
                target.Add(new PlanWarning
                {
                    Statement = stmt,
                    StatementId = statementId,
                    NodeId = nodeId,
                    Type = type,
                    Details = details,
                    Message = WarningMessage(type, same) ?? type + (details.Length > 0 ? ": " + details : "")
                });
            }
        }

        // One place's warnings with the same key are one: the conversions with the same effect, the columns without (or with stale) statistics
        private static object WarningGroup(XElement w)
        {
            switch (w.Name.LocalName)
            {
                case "PlanAffectingConvert": return "PlanAffectingConvert " + (string)w.Attribute("ConvertIssue");
                case "ColumnsWithNoStatistics":
                case "ColumnsWithStaleStatistics": return w.Name.LocalName;
                default: return w;
            }
        }

        // Attributes of a warning, then of what is inside it (ColumnReference in ColumnsWithNoStatistics)
        private static string WarningDetails(XElement w)
        {
            var details = string.Join(", ", w.Attributes().Select(a => a.Name.LocalName + "=" + a.Value));
            var nested = string.Join("; ", w.Descendants()
                .Where(d => d.HasAttributes)
                .Select(d => d.Name.LocalName + "(" + string.Join(", ", d.Attributes().Select(a => a.Name.LocalName + "=" + a.Value)) + ")"));
            return details.Length > 0 && nested.Length > 0 ? details + "; " + nested : details + nested;
        }

        // SSMS-style prose for the warnings of a group (none for an attribute); null when there is no dedicated wording
        private static string WarningMessage(string type, params XElement[] same)
        {
            var w = same.FirstOrDefault();
            string A(string name) => (string)w?.Attribute(name);
            string N(string name) => FormatNumber(GetDouble(w, name));
            string Size(string name) => Figures.Size(GetLong(w, name));
            // Columns as the output list has them: "alias.column"
            string Columns() => string.Join(", ", same.Descendants(El.ColumnReference).Select(c => OperatorCatalog.ShortColumn(FullColumn(c, true))).Distinct());
            switch (type)
            {
                case "NoJoinPredicate":
                    return "No Join Predicate";
                case "UnmatchedIndexes":
                    return "Unmatched indexes: the plan could not use some filtered index(es) because of parameterization";
                case "SpatialGuess":
                    return "Spatial guess: the optimizer guessed how many rows match a spatial predicate, so the row estimates may be far off";
                case "FullUpdateForOnlineIndexBuild":
                    return "Full update for an online index build: an index of the table is being built online, so the plan updates whole rows, not only the changed columns";
                case "SpillToTempDb":
                    return "Operator used tempdb to spill data during execution with spill level " + (A("SpillLevel") ?? "?")
                         + " and " + (A("SpilledThreadCount") ?? "?") + " spilled thread(s)";
                case "Wait":
                    return "The query had to wait " + (A("WaitTime") ?? "?") + " seconds for " + (A("WaitType") ?? "?") + " during execution";
                case "PlanAffectingConvert":
                    var expressions = same.Select(x => (string)x.Attribute("Expression")).Distinct().ToList();
                    return "Type conversion in " + (expressions.Count > 1 ? "expressions" : "expression") + " may affect \"" + (A("ConvertIssue") ?? "") + "\" in query plan choice: "
                         + string.Join(", ", expressions);
                case "SortSpillDetails":
                    return "Sort wrote " + N("WritesToTempDb") + " pages to and read " + N("ReadsFromTempDb") + " pages from tempdb with granted memory "
                         + Size("GrantedMemoryKb") + " and used memory " + Size("UsedMemoryKb");
                case "HashSpillDetails":
                    return "Hash wrote " + N("WritesToTempDb") + " pages to and read " + N("ReadsFromTempDb") + " pages from tempdb with granted memory "
                         + Size("GrantedMemoryKb") + " and used memory " + Size("UsedMemoryKb");
                case "ExchangeSpillDetails":
                    return "Parallelism wrote " + N("WritesToTempDb") + " pages to tempdb: the exchange of rows between the threads ran out of memory and spilled";
                case "MemoryGrantWarning":
                    return "The query memory grant detected \"" + (A("GrantWarningKind") ?? "") + "\", which may impact the reliability. Grant size: Initial "
                         + Size("RequestedMemory") + ", Final " + Size("GrantedMemory") + ", Used " + Size("MaxUsedMemory");
                case "ColumnsWithNoStatistics":
                    return "Columns With No Statistics: " + Columns();
                case "ColumnsWithStaleStatistics":
                    return "Columns With Stale Statistics: " + Columns();
                default:
                    return w == null ? type : null;
            }
        }

        private static string FormatNumber(double? v) => v.HasValue ? v.Value.ToString("#,0.##", CultureInfo.InvariantCulture) : "";

        #endregion

        #region Names and predicates

        // "[db].[schema].[table].[index] AS alias [Kind]", the parts there are. One StringBuilder: once per operator
        private static string FormatObject(PlanObject obj)
        {
            var sb = new StringBuilder(64);
            AppendPart(sb, obj.Server);
            AppendPart(sb, obj.Database);
            AppendPart(sb, obj.Schema);
            AppendPart(sb, obj.Table);
            AppendPart(sb, obj.Index);
            if (!string.IsNullOrEmpty(obj.Alias)) sb.Append(" AS ").Append(obj.Alias);
            if (!string.IsNullOrEmpty(obj.IndexKind)) sb.Append(" [").Append(obj.IndexKind).Append(']');
            return sb.ToString();
        }

        private static void AppendPart(StringBuilder sb, string part)
        {
            if (string.IsNullOrEmpty(part)) return;
            if (sb.Length > 0) sb.Append('.');
            sb.Append(part);
        }

        private static readonly XName[] ColumnParts = { "Server", At.Database, At.Schema, At.Table, At.Column };

        // [db].[schema].[table].[column], optionally " as alias" (as SSMS), from a ColumnReference (seek predicates, warnings)
        private static string FullColumn(XElement c, bool withAlias)
        {
            if (c == null) return "";
            var sb = new StringBuilder(64);
            foreach (var part in ColumnParts) AppendColumnPart(sb, (string)c.Attribute(part));
            if (withAlias)
            {
                var alias = (string)c.Attribute(At.Alias);
                if (!string.IsNullOrEmpty(alias)) sb.Append(" as ").Append(alias);
            }
            return sb.ToString();
        }

        // One part of a qualified column name: bracketed unless the plan already wrote the brackets
        private static void AppendColumnPart(StringBuilder sb, string v)
        {
            if (string.IsNullOrEmpty(v)) return;
            if (sb.Length > 0) sb.Append('.');
            if (v[0] != '[') sb.Append('[').Append(v).Append(']'); else sb.Append(v);
        }

        // One entry per SeekKeys, in both spellings at once: qualified column names (tooltip) and bare ones (grids)
        private static void FormatSeekPredicates(XElement seek, out List<string> fullLines, out List<string> shortLines)
        {
            fullLines = new List<string>();
            shortLines = new List<string>();
            // SeekPredicates / SeekPredicateNew / SeekKeys / (Prefix | StartRange | EndRange)
            // Older plans: SeekPredicates / SeekPredicate / (Prefix | StartRange | EndRange)
            var keySets = seek.Descendants(El.SeekKeys).ToList();
            if (keySets.Count == 0) // The old shape has the ranges right inside SeekPredicate (which may be the element passed in)
                keySets = seek.DescendantsAndSelf().Where(e => e.Name.LocalName == "SeekPredicateNew" || e.Name.LocalName == "SeekPredicate").ToList();

            var full = new List<string>();
            var bare = new List<string>();
            foreach (var keys in keySets)
            {
                full.Clear();
                bare.Clear();
                var prefix = keys.Element(El.Prefix);
                if (prefix != null) AddRangeClauses(prefix, "=", full, bare);
                var start = keys.Element(El.StartRange);
                if (start != null) AddRangeClauses(start, RangeOp((string)start.Attribute(At.ScanType), true), full, bare);
                var end = keys.Element(El.EndRange);
                if (end != null) AddRangeClauses(end, RangeOp((string)end.Attribute(At.ScanType), false), full, bare);
                // The third shape of a seek key: "col IS NOT NULL" (SSMS: Start: [col] IsNotNull)
                foreach (var col in keys.Elements(El.IsNotNull).Elements(El.ColumnReference))
                {
                    full.Add(FullColumn(col, false) + " IS NOT NULL");
                    bare.Add((string)col.Attribute(At.Column) + " IS NOT NULL");
                }
                full.RemoveAll(string.IsNullOrEmpty);
                bare.RemoveAll(string.IsNullOrEmpty);
                if (full.Count > 0) fullLines.Add(string.Join(" AND ", full));
                if (bare.Count > 0) shortLines.Add(string.Join(" AND ", bare));
            }
        }

        // "col op value" per range column, qualified into full and bare into bare
        private static void AddRangeClauses(XElement range, string op, List<string> full, List<string> bare)
        {
            var cols = range.Element(El.RangeColumns)?.Elements(El.ColumnReference).ToList() ?? new List<XElement>();
            var vals = range.Element(El.RangeExpressions)?.Elements(El.ScalarOperator).Select(s => (string)s.Attribute(At.ScalarString)).ToList() ?? new List<string>();
            var fullPairs = new List<string>();
            var barePairs = new List<string>();
            for (var i = 0; i < Math.Max(cols.Count, vals.Count); i++)
            {
                var v = i < vals.Count ? vals[i] : "?";
                fullPairs.Add((i < cols.Count ? FullColumn(cols[i], false) : "?") + " " + op + " " + v);
                barePairs.Add((i < cols.Count ? (string)cols[i].Attribute(At.Column) : "?") + " " + op + " " + v);
            }
            full.Add(string.Join(" AND ", fullPairs));
            bare.Add(string.Join(" AND ", barePairs));
        }

        private static string RangeOp(string scanType, bool isStart)
        {
            switch (scanType)
            {
                case "EQ": return "=";
                case "GT": return ">";
                case "GE": return ">=";
                case "LT": return "<";
                case "LE": return "<=";
                case "NE": return "<>";
                default: return isStart ? ">=" : "<=";
            }
        }

        #endregion

        #region Attribute readers

        // Readers of the materialized subtrees: string names, they run once per statement or small element. The
        // streaming paths use the same Parse* helpers
        private static int? GetInt(XElement el, string attr) => ParseInt((string)el?.Attribute(attr));
        private static int? GetInt(XElement el, XName attr) => ParseInt((string)el?.Attribute(attr));
        private static long? GetLong(XElement el, string attr) => ParseLong((string)el?.Attribute(attr));
        private static double? GetDouble(XElement el, string attr) => ParseDouble((string)el?.Attribute(attr));
        private static bool GetBool(XElement el, string attr) => IsTrue((string)el?.Attribute(attr));

        private static int? ParseInt(string s) => ToInt(ParseLong(s));
        private static int? ToInt(long? v) => v.HasValue && v.Value >= int.MinValue && v.Value <= int.MaxValue ? (int)v.Value : (int?)null;

        // Counters are plain digits (half a million in a 10,000-operator actual plan): read here four times faster than
        // long.TryParse, which gets anything else (a plus, spaces, over 18 digits)
        private static long? ParseLong(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length > 18) return ParseLongSlow(s);
            var negative = s[0] == '-';
            if (negative && s.Length == 1) return null;
            long v = 0;
            for (var i = negative ? 1 : 0; i < s.Length; i++)
            {
                var digit = s[i] - '0';
                if ((uint)digit > 9) return ParseLongSlow(s);
                v = v * 10 + digit;
            }
            return negative ? -v : v;
        }

        private static long? ParseLongSlow(string s) =>
            long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : (long?)null;

        // Estimates are short decimals (a quarter of a million in a 10,000-operator plan). Up to 15 digits and a power
        // of ten up to 22 are exact in a double, so there is one IEEE rounding: the nearest double, several times
        // faster than double.TryParse, which on .NET Framework is a last bit off in about one value of 7,000
        // Anything else goes through double.TryParse
        private static double? ParseDouble(string s)
        {
            if (string.IsNullOrEmpty(s)) return null;
            var i = 0;
            var negative = s[0] == '-';
            if (negative || s[0] == '+') i++;
            ulong mantissa = 0;
            int digits = 0, scale = 0; // The significant digits read; the power of ten the mantissa is scaled by
            var any = false;
            for (; i < s.Length; i++)
            {
                var d = s[i] - '0';
                if ((uint)d > 9) break;
                any = true;
                if (mantissa == 0 && d == 0) continue; // A leading zero
                if (++digits > 15) return ParseDoubleSlow(s);
                mantissa = mantissa * 10 + (uint)d;
            }
            if (i < s.Length && s[i] == '.')
                for (i++; i < s.Length; i++)
                {
                    var d = s[i] - '0';
                    if ((uint)d > 9) break;
                    any = true;
                    scale--;
                    if (mantissa == 0 && d == 0) continue;
                    if (++digits > 15) return ParseDoubleSlow(s);
                    mantissa = mantissa * 10 + (uint)d;
                }
            if (!any) return ParseDoubleSlow(s);
            if (i < s.Length && (s[i] == 'E' || s[i] == 'e'))
            {
                i++;
                var negativeExponent = i < s.Length && s[i] == '-';
                if (i < s.Length && (s[i] == '-' || s[i] == '+')) i++;
                int exponent = 0, from = i;
                for (; i < s.Length && i - from < 4; i++)
                {
                    var d = s[i] - '0';
                    if ((uint)d > 9) break;
                    exponent = exponent * 10 + d;
                }
                if (i == from) return ParseDoubleSlow(s);
                scale += negativeExponent ? -exponent : exponent;
            }
            if (i != s.Length) return ParseDoubleSlow(s);
            if (mantissa == 0) return negative ? ParseDoubleSlow(s) : 0.0; // "-0": the sign as the framework gives it
            if (scale < -22 || scale > 22) return ParseDoubleSlow(s);
            var v = scale >= 0 ? mantissa * ExactPowersOfTen[scale] : mantissa / ExactPowersOfTen[-scale];
            return negative ? -v : v;
        }

        // 10^0 ... 10^22: the powers of ten a double holds exactly
        private static readonly double[] ExactPowersOfTen =
        {
            1e0, 1e1, 1e2, 1e3, 1e4, 1e5, 1e6, 1e7, 1e8, 1e9, 1e10, 1e11, 1e12, 1e13, 1e14, 1e15, 1e16, 1e17, 1e18, 1e19, 1e20, 1e21, 1e22,
        };

        private static double? ParseDoubleSlow(string s) =>
            double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : (double?)null;

        // Showplan's two spellings of a true flag: "true" (any case) and "1"; null and anything else are false
        private static bool IsTrue(string s) =>
            string.Equals(s, "true", StringComparison.OrdinalIgnoreCase) || s == "1";

        #endregion
    }
}
