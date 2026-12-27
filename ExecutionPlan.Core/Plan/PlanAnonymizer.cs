using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.IO;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using ExecutionPlan.Core.Text;

namespace ExecutionPlan.Core
{
    // Makes a plan safe to share: names of objects, columns, aliases, cursors and parameters become neutral ones (Db1,
    // Table1, Col1, a1, Proc1, @p1; # and @ prefixes stay), the same across the document; literals and parameter values
    // become '?', comments are emptied
    // Figures, node ids and hashes stay, so the plan reads like the original. System schemas and databases, type names
    // and the optimizer's own names (Expr1002) say nothing about the owner and are kept
    // Names come from the identifier attributes, the expressions and the SQL texts (views, CTEs, aliases and synonyms
    // are nowhere else), then every attribute is rewritten in one linear pass
    public static class PlanAnonymizer
    {
        #region What is a name and what is not

        private static readonly HashSet<string> KeptSchemas = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "dbo", "sys", "INFORMATION_SCHEMA", "guest", "tempdb", "master", "msdb", "model" };
        // Types and type modifiers, never names: the shared type list plus MAX / NULL / CURSOR as in declarations
        private static readonly HashSet<string> TypeWords = new HashSet<string>(SqlVocabulary.TypeNames, StringComparer.OrdinalIgnoreCase) { "cursor", "max", "null" };
        // Methods of the xml, hierarchyid and spatial types: x.value( looks like a schema's function (their case counts)
        private static readonly Regex TypeMethod = new Regex(@"^(value|query|nodes|exist|modify|write|ToString|Parse|GetAncestor|GetDescendant|GetLevel|GetReparentedValue|IsDescendantOf|ST[A-Z][a-z]\w*|MakeValid|Reduce|BufferWithTolerance|Filter)$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
        // The names of the engine's internal tables
        private static readonly HashSet<string> InternalTables = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "CWT", "CWT_PrimaryKey", "CWT_REFRESH", "Worktable" };
        // Attributes that hold a T-SQL text: its names are collected word by word (RegisterFromSql)
        private static readonly HashSet<string> SqlAttributes = new HashSet<string>(StringComparer.Ordinal)
        {
            "StatementText", "ParameterizedText", "QueryStoreStatementHintText", "RemoteQuery"
        };
        // Attributes with SQL or expression text, rewritten by the scanner (RewriteText). The qualified names are here too: registered by QualifiedNameAttributes, rewritten by the scanner
        private static readonly HashSet<string> TextAttributes = new HashSet<string>(SqlAttributes, StringComparer.Ordinal)
        {
            "ScalarString", "ParameterCompiledValue", "ParameterRuntimeValue", "Expression", "ConstValue", "ProcName", "FunctionName", "RemoteObject", "ShuffleColumn"
        };
        // Attributes that hold free text, a script, a path or a whole plan: nothing in them is worth keeping
        private static readonly HashSet<string> MaskedAttributes = new HashSet<string>(StringComparer.Ordinal) { "EdcShowplanXml", "Script", "SBSFileUrl", "ResourceAllocatedCustomMessage" };
        // Attributes that hold one identifier, bracketed as the plan writes it, and the stem of its replacement
        private static readonly Dictionary<string, string> IdentifierAttributes = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Database"] = "Db", ["Schema"] = "Schema", ["Table"] = "Table", ["Index"] = "Index", ["Column"] = "Col", ["Alias"] = "a", ["Server"] = "Server",
            ["Statistics"] = "Stat", ["Filegroup"] = "Fg", ["CursorName"] = "Cursor",
            ["PlanGuideDB"] = "Db", ["PlanGuideName"] = "PlanGuide", ["TemplatePlanGuideDB"] = "Db", ["TemplatePlanGuideName"] = "PlanGuide", ["RemoteSource"] = "Server", ["RemoteDestination"] = "Server",
            ["Assembly"] = "Assembly", ["Class"] = "Class", ["Method"] = "Method", ["Name"] = "Col" // Name: MissingIndex/ColumnGroup/Column
        };
        // Attributes with one object name that may be qualified ("[db].[dbo].[fn_X]"), and the object's stem: every
        // part is registered on its own, as the text rewriter meets them one at a time
        private static readonly Dictionary<string, string> QualifiedNameAttributes = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["ProcName"] = "Proc", ["FunctionName"] = "Fn", ["RemoteObject"] = "Table", ["ShuffleColumn"] = "Col"
        };
        private static readonly Regex QualifiedCall = new Regex(@"(?<![\w\]@#$])((?:\[?[\w$]+\]?\.){1,3}\[?[\w$]+\]?)\s*\(", RegexOptions.Compiled | RegexOptions.CultureInvariant);
        // T-SQL words the shared vocabulary lacks: functions, hints, options. One missing here only gets a neutral name
        private static readonly HashSet<string> OtherWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            // Rowset functions
            "GENERATE_SERIES", "CONTAINSTABLE", "FREETEXTTABLE", "SEMANTICSIMILARITYTABLE", "SEMANTICSIMILARITYDETAILSTABLE", "OPENDATASOURCE", "CHANGETABLE", "PREDICT",
            "VECTOR_SEARCH", "REGEXP_MATCHES", "REGEXP_SPLIT_TO_TABLE", "AI_GENERATE_CHUNKS",
            // Scalar and aggregate functions
            "APPROX_COUNT_DISTINCT", "APPROX_PERCENTILE_CONT", "APPROX_PERCENTILE_DISC", "GREATEST", "LEAST", "DATE_BUCKET", "TIMEFROMPARTS", "SMALLDATETIMEFROMPARTS", "DATETIMEOFFSETFROMPARTS",
            "CURRENT_DATE", "CURRENT_TIMEZONE", "CURRENT_TIMEZONE_ID", "STRING_ESCAPE", "ACOS", "ASIN", "ATAN", "ATN2", "COS", "COT", "SIN", "TAN", "DEGREES", "RADIANS", "LEFT_SHIFT", "RIGHT_SHIFT",
            "BIT_COUNT", "GET_BIT", "SET_BIT", "JSON_PATH_EXISTS", "JSON_OBJECTAGG", "JSON_ARRAYAGG", "JSON_CONTAINS", "OBJECT_DEFINITION", "COL_LENGTH", "TYPE_ID", "TYPEPROPERTY", "STATS_DATE",
            "INDEXKEY_PROPERTY", "FILE_ID", "FILE_IDEX", "FILE_NAME", "FILEGROUP_ID", "FILEGROUP_NAME", "FILEPROPERTY", "FULLTEXTCATALOGPROPERTY", "FULLTEXTSERVICEPROPERTY", "DATABASE_PRINCIPAL_ID",
            "USER_ID", "SUSER_ID", "SUSER_SID", "IS_MEMBER", "IS_ROLEMEMBER", "IS_SRVROLEMEMBER", "PERMISSIONS", "CONTEXT_INFO", "SESSION_CONTEXT", "CONNECTIONPROPERTY", "CURRENT_REQUEST_ID",
            "CURRENT_TRANSACTION_ID", "GETANSINULL", "MIN_ACTIVE_ROWVERSION", "IDENT_SEED", "IDENT_INCR", "PWDCOMPARE", "PWDENCRYPT", "CRYPT_GEN_RANDOM", "ENCRYPTBYPASSPHRASE", "DECRYPTBYPASSPHRASE",
            "ENCRYPTBYKEY", "DECRYPTBYKEY", "KEY_GUID", "KEY_ID", "TEXTPTR", "TEXTVALID", "CURSOR_STATUS", "TRIGGER_NESTLEVEL", "UPDATED", "COLUMNS_UPDATED", "ORIGINAL_DB_NAME", "OBJECT_SCHEMA_ID",
            "PRODUCT", "REGEXP_LIKE", "REGEXP_REPLACE", "REGEXP_SUBSTR", "REGEXP_INSTR", "REGEXP_COUNT", "EDIT_DISTANCE", "EDIT_DISTANCE_SIMILARITY", "JARO_WINKLER_DISTANCE", "JARO_WINKLER_SIMILARITY",
            "BASE64_ENCODE", "BASE64_DECODE", "UNISTR", "VECTOR_DISTANCE", "VECTOR_NORM", "VECTOR_NORMALIZE", "VECTORPROPERTY", "PUBLISHINGSERVERNAME", "NODE_ID_FROM_PARTS", "EDGE_ID_FROM_PARTS",
            // Types
            "ROWVERSION", "TIMESTAMP", "VECTOR", "DEC", "CHARACTER",
            // Join, table and query hints
            "HASH", "LOOP", "REMOTE", "CONCAT", "FAST", "FORCE", "FORCED", "SIMPLE", "HINT", "KEEP", "KEEPFIXED", "KEEPIDENTITY", "KEEPDEFAULTS", "EXPAND", "VIEWS", "MAXRECURSION", "PARAMETERIZATION",
            "ROBUST", "MIN_GRANT_PERCENT", "MAX_GRANT_PERCENT", "QUERYTRACEON", "IGNORE_NONCLUSTERED_COLUMNSTORE_INDEX", "NO_PERFORMANCE_SPOOL", "LABEL", "FORCESCAN", "NOEXPAND", "NOWAIT", "PAGLOCK",
            "READCOMMITTED", "READCOMMITTEDLOCK", "READPAST", "READUNCOMMITTED", "REPEATABLEREAD", "ROWLOCK", "SERIALIZABLE", "SNAPSHOT", "SPATIAL_WINDOW_MAX_CELLS", "TABLOCK", "TABLOCKX", "UPDLOCK",
            "XLOCK", "IGNORE_CONSTRAINTS", "IGNORE_TRIGGERS",
            // Clauses and options
            "ACTION", "AFTER", "ALLOW_PAGE_LOCKS", "ALLOW_ROW_LOCKS", "ANSI_NULLS", "ANSI_PADDING", "ANSI_WARNINGS", "ANSI_NULL_DFLT_ON", "ARITHABORT", "ARITHIGNORE", "AT", "ATOMIC", "AUTO", "BERNOULLI",
            "CALLED", "CALLER", "COLUMNS", "COLUMNSTORE", "COMMITTED", "COMPRESSION_DELAY", "CONCAT_NULL_YIELDS_NULL", "CONTAINED", "CUBE", "DATA", "DATA_COMPRESSION", "DATEFIRST", "DATEFORMAT",
            "DEADLOCK_PRIORITY", "DELAY", "DELAYED_DURABILITY", "DELETED", "DISABLE", "DROP_EXISTING", "DYNAMIC", "EDGE", "ELEMENTS", "ENABLE", "ENCRYPTION", "EXPLICIT", "FAST_FORWARD", "FMTONLY",
            "FORWARD_ONLY", "FULLSCAN", "GENERATED", "GLOBAL", "HIGH", "IGNORE", "IGNORE_DUP_KEY", "IMPLICIT_TRANSACTIONS", "INCLUDE_NULL_VALUES", "INCREMENTAL", "INLINE", "INPUT", "INSERTED",
            "INSTEAD", "IO", "ISOLATION", "JSON", "KEYSET", "LANGUAGE", "LAST", "LEVEL", "LOCAL", "LOCK_TIMEOUT", "LOW", "MARK", "MASKED", "MATCHED", "MAXVALUE", "MEMORY_OPTIMIZED", "MINVALUE", "MODIFY",
            "MOVE", "NATIVE_COMPILATION", "NO", "NOCOUNT", "NODE", "NOEXEC", "NONE", "NORECOMPUTE", "NORMAL", "NULLS", "NUMERIC_ROUNDABORT", "OBJECT", "OPTIMISTIC", "OPTIMIZE_FOR_SEQUENTIAL_KEY", "OUT",
            "OWNER", "PAD_INDEX", "PAGE", "PARSEONLY", "PARTITIONS", "PATH", "PERIOD", "PERSISTED", "PRIOR", "PROFILE", "QUOTED_IDENTIFIER", "RAW", "READONLY", "READ_ONLY", "REPEATABLE", "RESAMPLE",
            "RESPECT", "RESULT", "RESUMABLE", "RETURNS", "ROLLUP", "ROOT", "ROW", "SAMPLE", "SCHEMABINDING", "SCROLL", "SCROLL_LOCKS", "SECONDS", "SELF", "SEQUENCE", "SETS", "SHOWPLAN_ALL", "SHOWPLAN_TEXT",
            "SHOWPLAN_XML", "SORT_IN_TEMPDB", "SOURCE", "SPARSE", "START", "STATIC", "STATISTICS_NORECOMPUTE", "SWITCH", "SYNONYM", "SYSTEM", "SYSTEM_TIME", "SYSTEM_VERSIONING", "TARGET", "TIES", "TYPE",
            "TYPE_WARNING", "UNCOMMITTED", "USING", "VIEW_METADATA", "WINDOW", "WITHOUT", "WITHOUT_ARRAY_WRAPPER", "WORK", "XACT_ABORT", "XMLNAMESPACES", "XMLSCHEMA", "XSINIL", "ZONE"
        };
        // Words a table (or what stands for one: a view, a CTE, a synonym) follows
        private static readonly HashSet<string> BeforeTable = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "FROM", "JOIN", "APPLY", "INTO", "TABLE", "VIEW", "MERGE", "USING", "REFERENCES", "STATISTICS", "SYNONYM"
        };
        // The functions whose first argument is a date part (DATEADD(d, 1, x)), a word an alias may have as well
        private static readonly HashSet<string> DateFunctions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "DATEADD", "DATEDIFF", "DATEDIFF_BIG", "DATEPART", "DATENAME", "DATETRUNC", "DATE_BUCKET"
        };
        private static readonly Regex Bracketed = new Regex(@"\[((?:[^\]]|\]\])+)\]", RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private static readonly Regex Variable = new Regex(@"(?<![\w@#$\]])@[\w$]+", RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private static readonly Regex TempTable = new Regex(@"(?<![\w@#$\]\[])##?[A-Za-z_][\w$]*", RegexOptions.Compiled | RegexOptions.CultureInvariant);

        #endregion

        #region Rewriting the plan

        // Anonymized document as text, indented, or on one line like SQL Server's own when indentation would outweigh the
        // plan: Example_Deep.sqlplan grew 28 times (15 to 865 MB), a plan 1,603 operators deep (37 MB) ran out of memory
        // Throws FormatException for empty text or not well-formed XML, as PlanParser.Parse
        public static string Anonymize(string xml)
        {
            var doc = ShowplanXml.Load(xml);
            Anonymize(doc);
            // Declaration and document into one writer: doc.ToString() plus a concatenation would hold two plan-sized
            // copies at once. The declaration is written as read (an XmlWriter would put its own encoding into it)
            var indent = IndentationChars(doc.Root) <= xml.Length;
            using (var sw = new StringWriter(CultureInfo.InvariantCulture))
            {
                if (doc.Declaration != null) sw.WriteLine(doc.Declaration.ToString());
                using (var xw = XmlWriter.Create(sw, new XmlWriterSettings { OmitXmlDeclaration = true, Indent = indent }))
                    doc.Save(xw);
                return sw.ToString();
            }
        }

        // Spaces indentation would add: two per level for every element. Not recursive: a deep plan nests thousands of levels
        private static long IndentationChars(XElement root)
        {
            long chars = 0;
            var pending = new Stack<(XElement Element, int Depth)>();
            pending.Push((root, 0));
            while (pending.Count > 0)
            {
                var (element, depth) = pending.Pop();
                chars += 2L * depth;
                foreach (var child in element.Elements()) pending.Push((child, depth + 1));
            }
            return chars;
        }

        // Anonymizes the document in place
        public static void Anonymize(XDocument doc)
        {
            if (doc?.Root == null) return;
            var names = new NameMap();

            // Pass 1: identifier attributes in document order (first seen, first numbered), then names only in text
            foreach (var el in doc.Root.DescendantsAndSelf())
                foreach (var a in el.Attributes())
                {
                    var attribute = a.Name.LocalName;
                    if (QualifiedNameAttributes.TryGetValue(attribute, out var objectStem))
                    {
                        if (attribute == "FunctionName" && el.Name.LocalName != "UserDefinedFunction") continue; // Intrinsic/@FunctionName is a built-in (like, substring, ...)
                        RegisterQualified(a.Value, objectStem, names);
                    }
                    else if (IdentifierAttributes.TryGetValue(attribute, out var stem))
                    {
                        if (attribute == "Name" && el.Name.LocalName != "Column" || attribute == "Method" && TypeMethod.IsMatch(a.Value)) continue;
                        names.Register(a.Value, stem);
                    }
                }
            foreach (var el in doc.Root.DescendantsAndSelf())
                foreach (var a in el.Attributes())
                    if (SqlAttributes.Contains(a.Name.LocalName)) RegisterFromSql(a.Value, names);
                    else if (TextAttributes.Contains(a.Name.LocalName) || a.Value.IndexOf('[') >= 0) RegisterFromExpression(a.Value, names);

            // Pass 2, rewrite: identifier attributes by exact value, everything that may carry text by the scanner
            foreach (var el in doc.Root.DescendantsAndSelf())
                foreach (var a in el.Attributes())
                {
                    if (MaskedAttributes.Contains(a.Name.LocalName)) a.Value = "?";
                    else if (IdentifierAttributes.ContainsKey(a.Name.LocalName))
                    {
                        if (a.Name.LocalName == "Name" && el.Name.LocalName != "Column") continue;
                        var repl = names.LookupValue(a.Value);
                        if (repl != null) a.Value = IsBracketed(a.Value) ? "[" + repl + "]" : repl;
                    }
                    else if (TextAttributes.Contains(a.Name.LocalName) || a.Value.IndexOf('[') >= 0 || a.Value.IndexOf('\'') >= 0)
                        a.Value = RewriteText(a.Value, names);
                }
        }

        #endregion

        #region Names found in expressions and text

        // Names that appear only in an expression: bracketed identifiers, schema-qualified function calls, variables
        private static void RegisterFromExpression(string text, NameMap names)
        {
            foreach (Match m in Bracketed.Matches(text))
            {
                var name = m.Groups[1].Value.Replace("]]", "]");
                if (names.Lookup(name) == null) names.Register(name, "Obj");
            }
            foreach (Match m in QualifiedCall.Matches(text))
            {
                var parts = SplitQualified(m.Groups[1].Value);
                if (KeptSchemas.Contains(Unbracket(parts[parts.Count - 2])) || !TypeMethod.IsMatch(Unbracket(parts[parts.Count - 1])))
                    RegisterQualified(m.Groups[1].Value, "Fn", names);
            }
            foreach (Match m in Variable.Matches(text))
                if (names.Lookup(m.Value) == null) names.Register(m.Value, "p"); // Parameters and variables that never reach a ColumnReference
            foreach (Match m in TempTable.Matches(text))
                if (names.Lookup(m.Value) == null) names.Register(m.Value, "Temp"); // A temp table without an Object element
        }

        // Every name of a T-SQL text, by the word before it. Tables and their aliases first: a CTE and an alias are written before the FROM that tells what they are
        private static void RegisterFromSql(string text, NameMap names)
        {
            var tokens = new List<string>();
            var pos = 0;
            while (SqlLexer.Next(text, ref pos, out var start, out var length, out var kind))
                if (kind != LexKind.Whitespace && kind != LexKind.LineComment && kind != LexKind.BlockComment)
                    tokens.Add(kind == LexKind.String ? "''" : text.Substring(start, length));

            RegisterNames(tokens, true, names);
            RegisterNames(tokens, false, names);
        }

        private static void RegisterNames(List<string> tokens, bool tables, NameMap names)
        {
            string At(int index) => index >= 0 && index < tokens.Count ? tokens[index] : "";
            bool Is(int index, string word) => At(index).Equals(word, StringComparison.OrdinalIgnoreCase);
            string Name(string token) => IsBuiltIn(token) ? "" : token; // o.Date, source.Id: a word of T-SQL stays wherever it stands

            var afterTable = -1; // Where the alias of the last table would stand
            var nextTable = -1; // Where the next table of a comma list would stand
            for (var i = 0; i < tokens.Count; i++)
            {
                if (!IsName(At(i)) && !(IsNamePart(At(i)) && At(i + 1) == ".")) continue;
                var parts = new List<string> { Name(At(i)) };
                var end = i + 1;
                while (At(end) == "." && (IsNamePart(At(end + 1)) || At(end + 1) == "."))
                {
                    if (At(end + 1) == ".") { parts.Add(""); end++; continue; } // db..table
                    parts.Add(Name(At(end + 1)));
                    end += 2;
                }
                var first = i;
                i = end - 1;
                var isCall = At(end) == "(";
                var isMethod = isCall && parts.Count > 1 && TypeMethod.IsMatch(At(end - 1)) && !KeptSchemas.Contains(Unbracket(parts[parts.Count - 2]));
                var isTable = !isMethod && (first == nextTable || BeforeTable.Contains(At(first - 1))); // APPLY x.Doc.nodes( is none
                if (isTable || first == afterTable)
                {
                    if (isTable)
                    {
                        afterTable = Is(end, "AS") ? end + 1 : end;
                        nextTable = At(end) == "," ? end + 1 : -1;
                    }
                    else if (At(end) == ",") nextTable = end + 1;
                    if (tables) RegisterParts(parts, !isTable ? "a" : isCall && !Is(first - 1, "INTO") && !Is(first - 1, "TABLE") ? "Fn" : "Table", names);
                    continue;
                }
                if (tables || At(first - 1) == "::" || Is(first - 1, "COLLATE")) continue;

                if (Is(first - 1, "EXEC") || Is(first - 1, "EXECUTE") || Is(first - 1, "PROC") || Is(first - 1, "PROCEDURE")
                    || At(first - 1) == "=" && (Is(first - 3, "EXEC") || Is(first - 3, "EXECUTE"))) RegisterParts(parts, "Proc", names);
                else if (Is(first - 1, "UPDATE") || Is(first - 1, "DELETE")) RegisterParts(parts, "Table", names);
                else if (Is(first - 1, "INDEX") || (At(first - 1) == "(" || At(first - 1) == "=") && Is(first - 2, "INDEX")) RegisterParts(parts, "Index", names);
                else if (isMethod)
                {
                    parts.RemoveAt(parts.Count - 1); // x.value(, t.c.nodes(
                    RegisterColumn(parts, names);
                }
                else if (isCall) RegisterParts(parts, parts.Count == 1 && (Is(first - 1, "AS") || At(first - 1) == ")") ? "a" : "Fn", names);
                else if (At(end) == ".") RegisterParts(parts, "a", names); // o.*
                else if (parts.Count > 1 || !(At(end) == "," && At(first - 1) == "(" && DateFunctions.Contains(At(first - 2)))) RegisterColumn(parts, names);
            }
        }

        // o.Id, dbo.Orders.Id: the part before the column is an alias or, with a schema before it, a table
        private static void RegisterColumn(List<string> parts, NameMap names)
        {
            var last = parts.Count - 1;
            if (last > 0) RegisterParts(parts.GetRange(0, last), last == 1 ? "a" : "Table", names);
            if (last == 0 || !IsSystemSchema(parts[last - 1])) RegisterParts(parts.GetRange(last, 1), "Col", names);
        }

        #endregion

        #region Qualified names

        // A word that can only be a name: T-SQL has no such word
        private static bool IsName(string token) => IsNamePart(token) && !IsBuiltIn(token);

        private static bool IsNamePart(string token) => token.Length > 0 && (token[0] == '[' || token[0] == '"' || SqlText.IsWordStart(token[0]) && token[0] != '$');

        private static bool IsSystemSchema(string part)
        {
            var name = Unbracket(part);
            return name.Equals("sys", StringComparison.OrdinalIgnoreCase) || name.Equals("INFORMATION_SCHEMA", StringComparison.OrdinalIgnoreCase);
        }

        // Registers a name that may be qualified: the last part with stem, the ones before as schema, database, server.
        // Known parts and kept schemas stay, so numbers follow the first sighting
        private static void RegisterQualified(string value, string stem, NameMap names) => RegisterParts(SplitQualified(value), stem, names);

        private static void RegisterParts(List<string> parts, string stem, NameMap names)
        {
            var last = parts.Count - 1;
            for (var i = 0; i < parts.Count; i++)
            {
                var fromEnd = last - i;
                if (fromEnd == 0 && i > 0 && IsSystemSchema(parts[i - 1])) continue; // sys.objects
                names.Register(parts[i], fromEnd == 0 ? stem : fromEnd == 1 ? "Schema" : fromEnd == 2 ? "Db" : "Server");
            }
        }

        // Dot-separated parts of a name; a dot in brackets ("[my.schema]") does not split, "db..obj" has an empty schema
        private static List<string> SplitQualified(string value)
        {
            var parts = new List<string>(3);
            if (string.IsNullOrEmpty(value)) return parts;
            var start = 0;
            var inBracket = false;
            for (var i = 0; i < value.Length; i++)
            {
                var c = value[i];
                if (c == '[') inBracket = true;
                else if (c == ']' && inBracket)
                {
                    if (i + 1 < value.Length && value[i + 1] == ']') i++; // A doubled ] is an escaped one, the name goes on
                    else inBracket = false;
                }
                else if (c == '.' && !inBracket) { parts.Add(value.Substring(start, i - start)); start = i + 1; }
            }
            parts.Add(value.Substring(start));
            return parts;
        }

        #endregion

        #region Name map

        // Original bare name -> replacement, with the per-stem counters
        private sealed class NameMap
        {
            private readonly Dictionary<string, string> _map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            private readonly Dictionary<string, int> _counters = new Dictionary<string, int>(StringComparer.Ordinal);
            private readonly HashSet<string> _notOnlyColumns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            public string Lookup(string bareName) => bareName != null && _map.TryGetValue(bareName, out var r) ? r : null;

            // Whether the name is a column's and nothing else's (a table, an alias, a function)
            public bool IsOnlyColumn(string bareName) => !_notOnlyColumns.Contains(bareName);

            // Attribute value as the plan writes it: a bare name is its own key, only a bracketed or padded value goes
            // through Unbracket (it would allocate for every column of the plan)
            public string LookupValue(string value)
            {
                if (string.IsNullOrEmpty(value)) return null;
                var bare = value[0] != '[' && !char.IsWhiteSpace(value[0]) && !char.IsWhiteSpace(value[value.Length - 1]);
                return Lookup(bare ? value : Unbracket(value));
            }

            public void Register(string value, string stem)
            {
                var name = Unbracket(value);
                if (name.Length == 0) return;
                if (stem != "Col") _notOnlyColumns.Add(name);
                if (_map.ContainsKey(name)) return;
                if (IsKept(name)) return;
                if (!HasLetter(name)) return; // Numbers, punctuation
                string prefix = "";
                if (name.StartsWith("##", StringComparison.Ordinal)) { prefix = "##"; stem = "Temp"; }
                else if (name.StartsWith("#", StringComparison.Ordinal)) { prefix = "#"; stem = "Temp"; }
                else if (name.StartsWith("@@", StringComparison.Ordinal)) return; // @@ROWCOUNT and friends
                else if (name.StartsWith("@", StringComparison.Ordinal)) { prefix = "@"; stem = stem == "Table" ? "TableVar" : "p"; } // Table variable or parameter
                _counters.TryGetValue(stem, out var n);
                _counters[stem] = ++n;
                _map[name] = prefix + stem + n.ToString(CultureInfo.InvariantCulture);
            }
        }

        #endregion

        #region Kept and bracketed names

        // A word of T-SQL: a function, a keyword, a type, an option
        private static bool IsBuiltIn(string word) =>
            SqlVocabulary.Functions.Contains(word) || SqlVocabulary.HighlightKeywords.Contains(word) || OtherWords.Contains(word);

        // A name that is not the owner's: a system schema, a type, the optimizer's or the engine's own
        private static bool IsKept(string name) =>
            KeptSchemas.Contains(name) || TypeWords.Contains(name) || InternalTables.Contains(name) || SqlVocabulary.IsOptimizerName(name)
            || name.StartsWith("Microsoft.SqlServer.", StringComparison.Ordinal);

        private static bool HasLetter(string s)
        {
            foreach (var c in s) if (char.IsLetter(c)) return true;
            return false;
        }

        // True when the value, leading whitespace aside, starts with "[" (the plan's own spelling of an identifier)
        private static bool IsBracketed(string value)
        {
            foreach (var t in value)
                if (!char.IsWhiteSpace(t)) return t == '[';

            return false;
        }

        // A name as the map keys it: trimmed, its brackets or quotes taken off (SqlText.Unquote); "" for none
        private static string Unbracket(string value) => SqlText.Unquote((value ?? "").Trim());

        #endregion

        #region Rewriting a text

        // One pass: literals become '?', comments "-- ?" and "/* ? */", names are looked up in the map. A bare word before
        // "(" keeps its name when it is T-SQL's own or only a column's (DB_NAME() vs db_name), unless after a dot (dbo.fn_X)
        private static string RewriteText(string text, NameMap names)
        {
            if (string.IsNullOrEmpty(text)) return text;
            var sb = new StringBuilder(text.Length);
            string last = null, beforeLast = null; // The tokens before this one, the blanks and comments aside
            var pos = 0;
            while (SqlLexer.Next(text, ref pos, out var start, out var length, out var kind))
            {
                switch (kind)
                {
                    case LexKind.Whitespace: sb.Append(text, start, length); continue;
                    case LexKind.LineComment: sb.Append("-- ?"); continue; // A comment is free text: names, people, numbers
                    case LexKind.BlockComment: sb.Append("/* ? */"); continue;
                    case LexKind.String:
                        if (text[start] != '\'') sb.Append(text[start]); // N'...'
                        sb.Append("'?'");
                        break;
                    case LexKind.QuotedIdentifier: // A name or, with QUOTED_IDENTIFIER off, a literal: what is not known goes
                        var quoted = Unbracket(text.Substring(start, length));
                        sb.Append('"').Append(names.Lookup(quoted) ?? (IsKept(quoted) ? quoted : "?")).Append('"');
                        break;
                    case LexKind.Bracketed:
                        var bracketed = names.Lookup(Unbracket(text.Substring(start, length)));
                        if (text[pos - 1] != ']') sb.Append("[?"); // A text cut inside a name
                        else if (bracketed != null) sb.Append('[').Append(bracketed).Append(']');
                        else sb.Append(text, start, length);
                        break;
                    case LexKind.Word:
                        var word = text.Substring(start, length);
                        var repl = names.Lookup(word);
                        if (repl != null && (last == "(" && DateFunctions.Contains(beforeLast ?? "") // DATEADD(d, 1, x)
                            || last != "." && word[0] != '#' && word[0] != '@' && (IsBuiltIn(word) || names.IsOnlyColumn(word)) && SqlText.FollowedByParen(text, pos)))
                            repl = null;
                        sb.Append(repl ?? word);
                        break;
                    default: sb.Append(text, start, length); break;
                }
                beforeLast = last;
                last = kind == LexKind.Word || kind == LexKind.Operator ? text.Substring(start, length) : "";
            }
            return sb.ToString();
        }

        #endregion
    }
}
