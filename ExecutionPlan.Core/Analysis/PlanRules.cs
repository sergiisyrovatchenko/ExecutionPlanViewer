using ExecutionPlan.Core.Text;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace ExecutionPlan.Core.Analysis
{
    // Rules that read a whole statement and add derived warnings (PlanWarning.Derived) to it or its operators, shown
    // like the server's own. The parser runs them once the statement is complete
    // The statement text is read with comments and literals blanked out (Code)
    internal static partial class PlanRules
    {
        #region Applying the rules

        public static void Apply(PlanStatement stmt)
        {
            // Counter rules first (PlanRules.Counters.cs), in the parser's old order: early abort, every operator's
            // counters, then every operator's share of the cost
            AddEarlyAbortWarning(stmt);
            foreach (var op in stmt.Operators) AddCounterWarnings(op);
            if (stmt.Root != null) foreach (var op in stmt.Operators) AddCostWarnings(op);

            var code = Code(stmt.StatementText);
            MemoryGrant(stmt);
            CompileCpu(stmt);
            UdfTime(stmt);
            LocalVariables(stmt, code);
            OptimizeForUnknown(stmt, code);
            SerialPlan(stmt);
            ParallelNoGain(stmt);
            VariableFromManyRows(stmt, code);
            var notIn = NotInText.IsMatch(code);
            var union = UnionText.IsMatch(code);
            var distinct = DistinctText.IsMatch(code);
            foreach (var op in stmt.Operators)
            {
                LateFilter(op);
                NestedLoopsExecutions(op, notIn);
                TableVariable(op);
                InsertExec(op);
                TableValuedFunction(op);
                TopAboveScan(op);
                NonSargablePredicate(op);
                ScalarUdf(op);
                NotInNullable(op, notIn);
                JoinOrClause(op);
                ManyToManyMerge(op);
                NoDuplicates(op, union, distinct);
                WideRows(op);
            }
            foreach (var w in stmt.MutableWarnings) Complete(w, null);
            foreach (var op in stmt.Operators)
                foreach (var w in op.Warnings) Complete(w, op);
        }

        // Every warning, the server's too: no period at the end, and which figures of the tooltip it comes from
        private static void Complete(PlanWarning w, PlanOperator op)
        {
            w.Message = w.Message?.TrimEnd('.');
            w.Evidence = EvidenceFor(w, op);
        }

        #endregion

        #region The statement

        // A wait for the memory grant, and a large grant with the operators asking for it and how little was used
        // (unless the server said so: MemoryGrantWarning). One grant, one warning: UnusedMemoryGrant when most went unused, else LargeMemoryGrant
        // The operators it names are marked too (LargeMemoryConsumer), with the same problem said
        // Grant from PlanStatement.GrantedMemoryKb: SQL Server 2008 R2 has only QueryPlan/@MemoryGrant
        private static void MemoryGrant(PlanStatement stmt)
        {
            var g = stmt.MemoryGrant;
            var granted = stmt.GrantedMemoryKb ?? 0;
            if (g?.GrantWaitTime >= Thresholds.GrantWaitMs)
                Warn(stmt, "MemoryGrantWait", "The query waited " + Diagram.DiagramText.Ms(g.GrantWaitTime) + " for its memory grant before it could start. Other queries held the workspace memory");
            if (granted < Thresholds.LargeGrantKb) return;
            var consumers = stmt.Operators
                .Where(o => o.PhysicalOp == "Sort" || o.PhysicalOp == "Hash Match" || o.PhysicalOp == "Adaptive Join")
                .OrderByDescending(o => o.EstimateRowsTotal * (o.AvgRowSize ?? 1)).ToList(); // By the estimated size of their data
            var used = g?.MaxUsedMemory ?? 0;
            var noneUsed = g?.MaxUsedMemory != null && used <= 0;
            var unused = g?.MaxUsedMemory != null && (noneUsed || granted >= used * Thresholds.UnusedGrantFactor);
            var largest = consumers.Count > 0 ? (noneUsed ? "." + Environment.NewLine : ". ") + "Largest consumers: " + string.Join(", ", consumers.Take(3).Select(o => o.PhysicalOp + " (node " + o.NodeId + ")")) + (consumers.Count > 3 ? " and " + (consumers.Count - 3) + " more" : "") : "";
            if (unused && !stmt.Warnings.Any(w => w.Type == "MemoryGrantWarning"))
                Warn(stmt, "UnusedMemoryGrant", (noneUsed
                    ? "Granted " + Figures.Size(granted) + " of memory but used none of it: the memory is reserved and unavailable to other queries"
                    : "Granted " + Figures.Size(granted) + " of memory but used only " + Figures.Size(used) + " (" + Number((double)granted / used) + "x more than needed): "
                      + "the rest is reserved and unavailable to other queries. Fix the estimates that size the grant")
                    + largest);
            else
                Warn(stmt, "LargeMemoryGrant", "The query was granted " + Figures.Size(granted) + " of memory" + largest);
            foreach (var op in consumers.Take(3))
                Warn(op, "LargeMemoryConsumer", "One of the largest consumers of the statement's memory grant (" + Figures.Size(granted)
                    + (noneUsed ? ", none of it used" : unused ? ", only " + Figures.Size(used) + " used" : "") + ")"
                    + (op.Counter(ThreadCounter.UsedMemoryGrant) is long usedHere ? ": it used " + Figures.Size(usedHere) : ""));
        }

        // A plan that took a second or more of CPU to compile, before any row was read
        private static void CompileCpu(PlanStatement stmt)
        {
            if (stmt.CompileCpuMs >= Thresholds.CompileCpuMs)
                Warn(stmt, "HighCompileCpu", "Compiling the plan took " + Number(stmt.CompileCpuMs.Value) + " ms of CPU before any data was read. Simplify the query or keep the plan cached");
        }

        // Time spent inside scalar UDFs (QueryTimeStats): they run once per row and keep the plan serial
        private static void UdfTime(PlanStatement stmt)
        {
            if ((stmt.UdfElapsedTimeMs ?? 0) <= 0 && (stmt.UdfCpuTimeMs ?? 0) <= 0) return;
            Warn(stmt, "ScalarUdfTime", "Scalar UDFs took " + Number(stmt.UdfElapsedTimeMs ?? 0) + " ms elapsed, " + Number(stmt.UdfCpuTimeMs ?? 0)
                + " ms CPU in this statement. They run once per row and prevent parallelism. Rewrite query with ITVF functions");
        }

        // Parameters without a compiled value are local variables: not sniffed, estimated from the average density. Only
        // those the query compares with something; not for a cheap statement, one that asks for a recompile, or the
        // parameters a hint tells the optimizer to ignore (OptimizeForUnknown)
        private static void LocalVariables(PlanStatement stmt, string code)
        {
            if (stmt.Parameters.Count == 0 || stmt.SubtreeCost < Thresholds.LocalVariablesMinCost) return;
            if (RecompileText.IsMatch(code) || IgnoresValues(stmt, code, out var ignored) && ignored.Count == 0) return;
            var locals = stmt.Parameters.Where(p => string.IsNullOrEmpty(p.CompiledValue)).Select(p => p.Name)
                .Where(n => !ignored.Contains(n, StringComparer.OrdinalIgnoreCase) && IsCompared(stmt, n)).ToList();
            if (locals.Count == 0) return;
            Warn(stmt, "LocalVariables", "Local variables " + string.Join(", ", locals) + ": their values are not known when the plan is compiled, "
                + "so the estimates come from the average density, not from the values. OPTION (RECOMPILE) or a parameterized procedure lets the optimizer see them");
        }

        private static readonly Regex RecompileText = new Regex(@"\bOPTION\s*\([\s\S]*\bRECOMPILE\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        // The variable is in a predicate, a seek key or a TOP, itself or in a value computed for one (children come first)
        private static bool IsCompared(PlanStatement stmt, string variable)
        {
            var names = new List<string> { "[" + variable + "]" };
            bool Named(string text) => text != null && names.Any(n => Has(text, n, StringComparison.OrdinalIgnoreCase));
            foreach (var op in stmt.Operators)
            {
                if (Named(op.Predicate) || Named(op.SeekPredicate) || Named(op.Residual) || Named(op.ProbeResidual) || Named(op.BuildResidual) || Named(op.TopExpression)) return true;
                foreach (var d in op.DefinedValues)
                {
                    var eq = d.IndexOf(" = ", StringComparison.Ordinal);
                    if (eq > 0 && Named(d.Substring(eq))) names.Add(d.Substring(0, eq));
                }
            }
            return false;
        }

        // OPTIMIZE FOR UNKNOWN: the same density-based estimates on purpose, whatever the values; for all parameters
        // (USE HINT ('DISABLE_PARAMETER_SNIFFING') says the same) or for some: OPTIMIZE FOR (@p UNKNOWN)
        private static readonly Regex OptimizeForText = new Regex(@"\bOPTIMIZE\s+FOR\s*(?:(?<all>UNKNOWN\b)|\((?<list>[^)]*)\))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex UnknownParameter = new Regex(@"(@[\w@#$]+)\s+UNKNOWN\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex UseHintText = new Regex(@"\bUSE\s+HINT\s*\(([^)]*)\)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private const string NoSniffingHint = "DISABLE_PARAMETER_SNIFFING";

        // A hint makes the optimizer ignore the values of these parameters, of all when the list is empty
        private static bool IgnoresValues(PlanStatement stmt, string code, out List<string> parameters)
        {
            var m = OptimizeForText.Match(code);
            parameters = UnknownParameter.Matches(m.Groups["list"].Value).Cast<Match>().Select(p => p.Groups[1].Value).ToList();
            return parameters.Count > 0 || m.Groups["all"].Success || HasNoSniffingHint(stmt, code);
        }

        // The hint's name is a string, blank in code: read from the text at the same place
        private static bool HasNoSniffingHint(PlanStatement stmt, string code) => UseHintText.Matches(code).Cast<Match>()
            .Any(m => Has(stmt.StatementText.Substring(m.Groups[1].Index, m.Groups[1].Length), NoSniffingHint, StringComparison.OrdinalIgnoreCase));

        private static void OptimizeForUnknown(PlanStatement stmt, string code)
        {
            if (IgnoresValues(stmt, code, out var parameters))
                Warn(stmt, "OptimizeForUnknown", (parameters.Count > 0 ? "OPTIMIZE FOR (" + string.Join(", ", parameters.Select(p => p + " UNKNOWN")) + ")"
                        : HasNoSniffingHint(stmt, code) ? "The hint " + NoSniffingHint : "OPTIMIZE FOR UNKNOWN") + " makes the optimizer ignore the parameter values and estimate from the average density: "
                    + "the plan fits the average value, not the skewed ones. Prefer OPTION (RECOMPILE) or OPTIMIZE FOR specific values");
        }

        // Reasons for a serial plan the query or its settings can change (not "the cost was too low"). Not reported
        // under cost 1 (the threshold for parallelism is a whole number), for a trivial plan or one that ran in 0 ms
        private static readonly Dictionary<string, string> SerialReasons = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["MaxDOPSetToOne"] = "MAXDOP is set to 1 (a query hint, or the database / server / Resource Governor setting)",
            ["QueryHintNoParallelSet"] = "the OPTION (MAXDOP 1) hint forces serial execution",
            ["ParallelismDisabledByTraceFlag"] = "parallelism is disabled by a trace flag",
            ["CouldNotGenerateValidParallelPlan"] = "the optimizer could not build a valid parallel plan (scalar UDFs, inserts into table variables and some system functions are common causes)",
            ["TSQLUserDefinedFunctionsNotParallelizable"] = "a T-SQL scalar UDF prevents parallelism (rewrite it as an inline table-valued function, or check UDF inlining on SQL Server 2019+)",
            ["CLRUserDefinedFunctionRequiresDataAccess"] = "a CLR UDF with data access prevents parallelism",
            ["NonParallelizableIntrinsicFunction"] = "a built-in function in the query cannot run in parallel",
            ["TableVariableTransactionsDoNotSupportParallelNestedTransaction"] = "modifying a table variable prevents parallelism (use a #temp table)",
            ["UpdatingWritebackVariable"] = "assigning to a variable in the statement prevents parallelism",
            ["DMLQueryReturnsOutputToClient"] = "an OUTPUT clause returning rows to the client prevents parallelism",
            ["NoParallelCursorFetchByBookmark"] = "a cursor fetch by bookmark cannot run in parallel",
            ["NoParallelDynamicCursor"] = "a dynamic cursor cannot run in parallel",
            ["NoParallelFastForwardCursor"] = "a fast-forward cursor cannot run in parallel",
            ["NoParallelWithRemoteQuery"] = "a remote query cannot run in parallel",
            ["NoRemoteParallelismForMatrix"] = "remote parallelism is not available for this query shape",
        };

        private static void SerialPlan(PlanStatement stmt)
        {
            var reason = stmt.NonParallelPlanReason;
            if (string.IsNullOrEmpty(reason) || !SerialReasons.TryGetValue(reason, out var text)) return;
            if (stmt.SubtreeCost < Thresholds.SerialPlanMinCost || stmt.OptimizationLevel == "TRIVIAL" || stmt.ElapsedTimeMs == 0) return;
            Warn(stmt, "SerialPlan", "The plan is serial: " + text);
        }

        // A parallel plan whose CPU time is its elapsed time: one thread worked at a time, the others were held for nothing.
        // Much less CPU than that is waiting, not a missing gain
        private static void ParallelNoGain(PlanStatement stmt)
        {
            if (!(stmt.DegreeOfParallelism > 1) || !(stmt.ElapsedTimeMs >= Thresholds.ParallelNoGainMs) || !(stmt.CpuTimeMs is long cpu)
                || Math.Abs(cpu - stmt.ElapsedTimeMs.Value) > stmt.ElapsedTimeMs.Value * Thresholds.ParallelNoGainShare) return;
            Warn(stmt, "ParallelNoGain", "The plan ran in parallel (DOP " + stmt.DegreeOfParallelism + ") without a gain: " + Diagram.DiagramText.Ms(cpu) + " of CPU in " + Diagram.DiagramText.Ms(stmt.ElapsedTimeMs)
                + ", as on one thread. The work is in a serial part of the plan or on one of the threads. With MAXDOP 1 it takes as long and leaves the other threads to other queries");
        }

        // SELECT @x = column over many rows: each one is assigned and the last stays. Not when one of the variables gathers
        // the rows: @x += column, @x = @x + column
        private static readonly Regex AssignedVariable = new Regex(
            @"\bSELECT\s+(?:TOP\s*(?:\([^)]*\)|\d+)\s*(?:PERCENT\s+)?(?:WITH\s+TIES\s+)?)?(?<list>(?<name>@[\w@#$]+)\s*[-+*/%&|^]?=[\s\S]*?)(?:\bFROM\b|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly Regex GatheringVariable = new Regex(@"(@[\w@#$]+)\s*(?:[-+*/%&|^]=|=[\s\S]*\1(?![\w@#$]))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static void VariableFromManyRows(PlanStatement stmt, string code)
        {
            if (!(stmt.Root?.ActualRows > 1)) return;
            var m = AssignedVariable.Match(code);
            if (!m.Success || GatheringVariable.IsMatch(m.Groups["list"].Value)) return;
            Warn(stmt, "VariableFromManyRows", "SELECT assigns " + m.Groups["name"].Value + " from " + Rows(stmt.Root.ActualRows.Value) + " rows: all of them are read and only the last one stays. "
                + "Use TOP (1) with an ORDER BY, or a condition that finds one row");
        }

        #endregion

        #region Operators

        // A Filter that throws rows away late: they were read and joined only to be discarded. Not when what is below
        // is trivial (actual: under 128 reads and 10 ms; estimated: cost under 1), nor one that lets every row through, nor
        // a startup filter: that one decides whether its input runs at all
        private static void LateFilter(PlanOperator op)
        {
            if (op.PhysicalOp != "Filter" || op.StartupExpression == true || string.IsNullOrEmpty(op.Predicate) || op.Children.Count == 0) return;
            bool trivial;
            if (op.ActualRows.HasValue)
                trivial = op.Children.Sum(c => SubtreeReads(c)) < Thresholds.LateFilterMinReads
                          && op.Children.Max(c => c.ElapsedCumulativeMs ?? 0) < Thresholds.LateFilterMinElapsedMs;
            else
                trivial = op.Children.Sum(c => c.SubtreeCost) < Thresholds.LateFilterMinCost;
            var input = op.Children[0];
            if (trivial || op.ActualRows >= input.ActualRows || !op.ActualRows.HasValue && op.EstimateRowsTotal >= input.EstimateRowsTotal) return;
            var rows = op.ActualRows.HasValue && input.ActualRows.HasValue
                ? Rows(input.ActualRows.Value) + " rows came in, " + Rows(op.ActualRows.Value) + " went on"
                : "estimated " + Rows(input.EstimateRowsTotal) + " rows in, " + Rows(op.EstimateRowsTotal) + " out";
            Warn(op, "LateFilter", "The Filter discards rows late in the plan: the work below it was done for rows that are thrown away (" + rows
                + "). A predicate the optimizer could not push down is the usual cause");
        }

        // Inner side that ran more than Thresholds.NestedLoopsExecutions times (actual plans: the optimizer's estimate
        // is not second-guessed). Not a lookup with its own ExpensiveLookup: same executions, and its covering index is
        // the advice that fits (a hash join would scan the table), nor the NULL check of a NOT IN (NotInNullable)
        private static void NestedLoopsExecutions(PlanOperator op, bool notIn)
        {
            if (op.PhysicalOp != "Nested Loops" || op.LogicalOp == null || op.LogicalOp.IndexOf("Join", StringComparison.OrdinalIgnoreCase) < 0 || op.Children.Count < 2) return;
            var outer = op.Children[0];
            var inner = op.Children[1];
            if (!(inner.ActualExecutions > Thresholds.NestedLoopsExecutions) || inner.Warnings.Any(w => w.Type == "ExpensiveLookup") || notIn && IsNullCheck(op)) return;
            var text = new StringBuilder("The inner side of the Nested Loops ran " + Rows(inner.ActualExecutions.Value) + " times.");
            var skew = outer.EstimateSkew;
            if (skew >= Thresholds.SkewRatio && !double.IsInfinity(skew.Value))
                text.Append(" The outer input was estimated at " + Rows(outer.EstimateRowsTotal) + " rows and produced " + Rows(outer.ActualRows.Value)
                    + " (" + Number(skew.Value) + "x more): the join was chosen for far fewer rows.");
            var reads = SubtreeReads(inner);
            if (reads > 0) text.Append(" The inner side read " + Rows(reads) + " pages in all.");
            text.Append(op.Statement.Parameters.Count > 0
                ? " A parameter value sniffed for few rows is a common cause; a hash or merge join may suit this row count better"
                : " A hash or merge join may suit this row count better");
            Warn(op, "NestedLoopsExecutions", text.ToString());
        }

        // Modifying a table variable keeps the whole plan serial
        private static void TableVariable(PlanOperator op)
        {
            var table = op.Object?.Table;
            var name = table == null || !op.Modifies ? null : SqlText.Unquote(table);
            if (name == null || !name.StartsWith("@", StringComparison.Ordinal)) return;
            Warn(op, "TableVariable", "Modifying the table variable " + name + " makes the whole plan run on one thread. A #temp table allows a parallel plan");
        }

        // INSERT ... EXEC: the module's rows go to a worktable in tempdb, this scan reads them back for the insert
        private static void InsertExec(PlanOperator op)
        {
            if (op.PhysicalOp != "Parameter Table Scan") return;
            Warn(op, "InsertExec", "INSERT ... EXEC writes the rows twice: first to a worktable in tempdb, then to the target table"
                + (op.ActualRows.HasValue ? " (" + Rows(op.ActualRows.Value) + " rows)" : "") + ". Insert into the table inside the procedure to avoid it");
        }

        // A user's table-valued function (has a database and a schema; STRING_SPLIT, OPENJSON and the DMVs have
        // neither): a multi-statement one has no statistics, its rows are a fixed guess. Not one run before the rest of the
        // plan was compiled (interleaved execution): its rows are known
        private static void TableValuedFunction(PlanOperator op)
        {
            if (op.LogicalOp != "Table-valued function" || op.IsInterleavedExecuted == true || op.Object == null || string.IsNullOrEmpty(op.Object.Database) || string.IsNullOrEmpty(op.Object.Schema)) return;
            Warn(op, "TableValuedFunction", "Table-valued function " + (op.Object.Table ?? op.ObjectName) + ": a multi-statement function has no statistics, "
                + "its rows are a fixed guess (1, or 100 on SQL Server 2014+) whatever it returns. Rewrite it as an inline function, or put its rows in a #temp table first");
        }

        // A Top N Sort straight over a scan: everything is read and sorted for a few rows, an index in the ORDER BY order
        // would stop early. A plain Top stops as soon as it has its rows: only with a predicate that makes the scan read far
        // more (its ResidualIO; an old plan has no rows read to tell by). Worse on the inner side of a join
        private static void TopAboveScan(PlanOperator op)
        {
            var topN = op.LogicalOp == "TopN Sort";
            if (!(op.PhysicalOp == "Top" || topN) || op.Children.Count == 0) return;
            var scan = op.Children[0];
            while ((scan.PhysicalOp == "Compute Scalar" || scan.PhysicalOp == "Parallelism") && scan.Children.Count > 0) scan = scan.Children[0];
            if (!IsScan(scan)) return;
            var readsKnown = scan.ActualRowsRead.HasValue || scan.EstimateRowsReadTotal.HasValue;
            if (!topN && (string.IsNullOrEmpty(scan.Predicate) || readsKnown && !scan.Warnings.Any(w => w.Type == "ResidualIO"))) return;
            var inner = op.Parent != null && op.Parent.PhysicalOp == "Nested Loops" && op.Parent.Children.Count >= 2 && ReferenceEquals(op.Parent.Children[1], op);
            var from = " rows of the " + scan.PhysicalOp + " (node " + scan.NodeId + ")";
            Warn(op, "TopAboveScan", (topN ? "Top N Sort reads all" + from + " to return a few" : "Top may read many" + from + " before enough match the predicate")
                + (inner ? ", again for every outer row of Nested Loops (node " + op.Parent.NodeId + ")" : "")
                + ". An index on the " + (topN ? "ORDER BY" : "predicate") + " columns would let it read fewer");
        }

        // A rowstore scan whose predicate no index can seek on: function over a column, CASE, LIKE with a leading
        // wildcard. An implicit conversion is the server's own warning (PlanAffectingConvert)
        private static readonly Regex LeadingWildcard = new Regex(@"\blike\s+N?'%", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        // What tells a column inside a CASE: names, strings (skipped), CASE and END
        private static readonly Regex CaseParts = new Regex(@"(?<name>(?:\[(?:[^\]]|\]\])+\]\.?)+)|'(?:[^']|'')*'|\b(?<case>CASE)\b|\b(?<end>END)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        // A function whose first name is no parameter: parameters, literals and types before it are skipped, and an
        // implicit conversion around it
        private static readonly Regex FunctionOnColumn = new Regex(
            @"(?<![\w\].])(isnull|coalesce|upper|lower|ltrim|rtrim|trim|substring|left|right|len|datalength|datepart|datename|datediff|dateadd|year|month|day|eomonth|convert|cast|abs|replace|reverse|charindex|patindex|format)\s*\(\s*(?:(?:[^()\[\]]|\([^()]*\)|\[@[^\]]*\])*,\s*)?(?:convert_implicit\s*\(\s*\w+(?:\([^()]*\))?\s*,\s*)*(?<name>\[(?!@))",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        // The name at index is the scan's own column: no parameter, computed value or outer reference; a table
        // variable's column has no table before it
        private static bool IsOwnColumn(PlanOperator scan, int index)
        {
            var m = QueryText.ColumnPattern.Match(scan.Predicate, index);
            if (!m.Success || m.Index != index) return !NotColumn.IsMatch(scan.Predicate, index);
            return "[" + m.Groups["t"].Value + "]" == scan.Object?.Table
                && (!m.Groups["a"].Success || "[" + m.Groups["a"].Value + "]" == scan.Object.Alias);
        }

        private static readonly Regex NotColumn = new Regex(@"\G\[(?:@|Expr\d+\])", RegexOptions.CultureInvariant);

        private static bool HasCaseOnColumn(PlanOperator scan)
        {
            var depth = 0;
            foreach (Match m in CaseParts.Matches(scan.Predicate))
                if (m.Groups["case"].Success) depth++;
                else if (m.Groups["end"].Success) depth--;
                else if (depth > 0 && m.Groups["name"].Success && IsOwnColumn(scan, m.Index)) return true;
            return false;
        }

        // The first function over the scan's column, null for none
        private static string FunctionOnOwnColumn(PlanOperator scan)
        {
            for (var m = FunctionOnColumn.Match(scan.Predicate); m.Success; m = m.NextMatch())
                if (IsOwnColumn(scan, m.Groups["name"].Index)) return m.Groups[1].Value.ToUpperInvariant();
            return null;
        }

        // The scan's column next to an operator: [t].[c]*(2), (1)+[t].[c]
        private static bool HasArithmeticOnColumn(PlanOperator scan)
        {
            bool Arithmetic(int at, int step)
            {
                while (at >= 0 && at < scan.Predicate.Length && scan.Predicate[at] == ' ') at += step;
                return at >= 0 && at < scan.Predicate.Length && "+-*/%&|^".IndexOf(scan.Predicate[at]) >= 0;
            }
            return QueryText.ColumnPattern.Matches(scan.Predicate).Cast<Match>().Any(m => (Arithmetic(m.Index - 1, -1) || Arithmetic(m.Index + m.Length, 1)) && IsOwnColumn(scan, m.Index));
        }

        private static bool Has(string text, string part, StringComparison comparison) => text.IndexOf(part, comparison) >= 0;

        // Why a scan with residual I/O or an expensive scan reads that much: its predicate wraps a column in a function
        // or CASE, calculates with it, or LIKE starts with a wildcard
        // A sentence of that warning, not one of its own: a scan that reads little needs no index, however it is written
        private static void NonSargablePredicate(PlanOperator op)
        {
            if (string.IsNullOrEmpty(op.Predicate) || !IsScan(op) || op.PhysicalOp.Contains("Columnstore") || op.Storage == "ColumnStore") return;
            var scan = op.Warnings.FirstOrDefault(w => w.Type == "ResidualIO" || w.Type == "ExpensiveScan");
            if (scan == null) return;
            string why, function, move = null;
            // Each pattern only where its fixed text is (scanning for it is much cheaper than the pattern): CASE, "'%"
            if (Has(op.Predicate, "CASE", StringComparison.OrdinalIgnoreCase) && HasCaseOnColumn(op)) { why = "a CASE expression over a column"; move = "expression"; }
            else if ((function = FunctionOnOwnColumn(op)) != null) { why = "the function " + function + "() over a column"; move = "function"; }
            else if (HasArithmeticOnColumn(op)) { why = "a calculation over a column"; move = "calculation"; }
            else if (Has(op.Predicate, "'%", StringComparison.Ordinal) && LeadingWildcard.IsMatch(op.Predicate)) why = "a LIKE pattern that starts with a wildcard";
            else return;
            Append(scan, "The " + op.PhysicalOp + " tests every row with " + why + ": no index can seek on that, so the whole "
                + (op.PhysicalOp == "Table Scan" ? "table" : "index") + " is read. "
                + (move != null ? "Compare the bare column (move the " + move + " to the other side, or add a computed column with an index)"
                    : "Search from the start of the value if you can, or use a full-text index"), true);
        }

        // A scalar UDF called by the operator (two- or three-part bracketed name with arguments): runs once per row and
        // keeps the plan serial. Not the server's own aggregates: [sys].[GeographyUnionAggregate](...)
        private static readonly Regex UdfCall = new Regex(@"(?<![\w\].])(?!\[sys\]\.)((?:\[[^\]]+\]\.){1,2}\[[^\]]+\])\(", RegexOptions.CultureInvariant);

        private static void ScalarUdf(PlanOperator op)
        {
            var names = new List<string>();
            // Only where a call can be: a name in brackets right before "(" (most expressions have none)
            foreach (var expr in Expressions(op).Where(e => Has(e, "](", StringComparison.Ordinal)))
                foreach (Match m in UdfCall.Matches(expr))
                    if (!names.Contains(m.Groups[1].Value)) names.Add(m.Groups[1].Value);
            if (names.Count == 0) return;
            Warn(op, "ScalarUdf", "Scalar UDF " + string.Join(", ", names) + ": called once per row and prevents parallelism. "
                + "Rewrite it as an ITVF or check UDF inlining (SQL Server 2019+)");
        }

        // NOT IN (SELECT ...) over a nullable column: anti-semi joins of their own look for the NULLs of either side, at
        // the price of an extra pass over the inner side per outer row. NOT EXISTS has none
        // Said once for joins on top of each other, on the last one or its Row Count Spool
        private static readonly Regex NotInText = new Regex(@"\bNOT\s+IN\s*\([\s(]*SELECT\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static void NotInNullable(PlanOperator op, bool notIn)
        {
            if (!notIn || !IsNullCheck(op) || op.Parent != null && ReferenceEquals(op.Parent.Children[0], op) && IsNullCheck(op.Parent)) return;
            var spool = op.Children[1].PhysicalOp == "Row Count Spool";
            Warn(spool ? op.Children[1] : op, "NotInNullable", "NOT IN over a column that allows NULLs: the server adds " + (spool ? "this spool and " : "") + "an IS NULL check to keep the NULL semantics, "
                + "an extra pass over the inner side for every outer row. NOT EXISTS (or a NOT NULL column) avoids it");
        }

        // An anti-semi join that only looks for NULLs: of the outer side in its predicate, or of the inner side, which
        // then depends on nothing of the outer row
        private static bool IsNullCheck(PlanOperator op)
        {
            if (op.PhysicalOp != "Nested Loops" || op.LogicalOp == null || op.LogicalOp.IndexOf("Anti Semi", StringComparison.OrdinalIgnoreCase) < 0 || op.Children.Count < 2) return false;
            if (!string.IsNullOrEmpty(op.Predicate)) return Has(op.Predicate, "IS NULL", StringComparison.OrdinalIgnoreCase);
            if (op.OuterReferences.Count > 0) return false;
            for (var o = op.Children[1]; ; o = o.Children[0])
            {
                if (o.Predicate != null && Has(o.Predicate, "IS NULL", StringComparison.OrdinalIgnoreCase) || o.SeekPredicate != null && Has(o.SeekPredicate, "= NULL", StringComparison.OrdinalIgnoreCase)) return true;
                if (o.Children.Count != 1) return false;
            }
        }

        // OR in a join condition: turned into one lookup per alternative (Constant Scans, Concatenation, TopN Sort,
        // Merge Interval under Nested Loops), all of them run for every outer row
        // Not for the same shape of an IN list of parameters (nothing of the outer row in it), nor for an IN / NOT IN
        // subquery (a semi join)
        private static readonly Regex BracketedName = new Regex(@"N?'(?:[^']|'')*'|(?<name>\[[^\]]*(?:\]\][^\]]*)*\](?:\.\[[^\]]*(?:\]\][^\]]*)*\])*)(?<call>\s*\()?", RegexOptions.CultureInvariant);

        private static void JoinOrClause(PlanOperator op)
        {
            if (op.PhysicalOp != "Concatenation") return;
            var branches = op.Children.Where(c => c.PhysicalOp == "Constant Scan"
                || (c.PhysicalOp == "Compute Scalar" && c.Children.Any(g => g.PhysicalOp == "Constant Scan"))).ToList();
            if (branches.Count < 2 || !IsOrExpansion(op) || !branches.Any(ReadsAnotherInput)) return;
            Warn(op, "JoinOrClause", "OR in a join condition: the optimizer runs " + branches.Count + " separate lookups, one per alternative, for every outer row, "
                + "and merges what they find. Rewrite the join as a UNION (ALL) of one join per condition, so each can seek on its own");
        }

        // Concatenation -> [Compute Scalar] -> TopN Sort -> Merge Interval -> Nested Loops, not inside a semi join
        private static bool IsOrExpansion(PlanOperator concatenation)
        {
            var p = concatenation.Parent;
            while (p != null && p.PhysicalOp == "Compute Scalar") p = p.Parent;
            if (p == null || p.LogicalOp != "TopN Sort") return false;
            p = p.Parent;
            if (p == null || p.PhysicalOp != "Merge Interval") return false;
            p = p.Parent;
            if (p == null || p.PhysicalOp != "Nested Loops") return false;
            return !(p.Parent?.LogicalOp != null && p.Parent.LogicalOp.Contains("Semi"));
        }

        // A branch whose values come from another input's row: a column or an expression, not only parameters and
        // literals. An empty Constant Scan cannot be told apart and counts
        private static bool ReadsAnotherInput(PlanOperator branch)
        {
            var values = branch.DefinedValues.Select(d => { var eq = d.IndexOf(" = ", StringComparison.Ordinal); return eq >= 0 ? d.Substring(eq + 3) : null; }).Where(v => v != null).ToList();
            if (values.Count == 0) return true;
            foreach (var v in values)
                foreach (Match m in BracketedName.Matches(v))
                {
                    if (!m.Groups["name"].Success || m.Groups["call"].Success) continue; // A string literal, or a function's name
                    var name = m.Groups["name"].Value;
                    if (name.StartsWith("[@", StringComparison.Ordinal) && name.IndexOf("].[", StringComparison.Ordinal) < 0) continue; // A parameter or a variable
                    return true;
                }
            return false;
        }

        // Many-to-many Merge Join: duplicates on both sides, inner rows go to a worktable in tempdb and are replayed.
        // In an actual plan only when the worktable was read
        private static void ManyToManyMerge(PlanOperator op)
        {
            if (!op.ManyToMany || op.PhysicalOp == null || op.PhysicalOp.IndexOf("Merge", StringComparison.OrdinalIgnoreCase) < 0) return;
            var actual = op.ActualRows.HasValue;
            if (actual && !(op.ActualLogicalReads > 0)) return;
            Warn(op, "ManyToManyMerge", "Many-to-many Merge Join: both inputs have duplicate values in the join columns, so the server replays them from a worktable in tempdb"
                + (actual ? " (" + Rows(op.ActualLogicalReads.Value) + " logical reads)" : "") + ". A unique index on one side's join columns "
                + "(or a join on a unique key) makes it one-to-many; otherwise a hash join may be cheaper");
        }

        // A UNION or a DISTINCT that met no duplicates: the sort, hash or merge was for nothing. Not one that only confirms
        // what a first pass below it (one per thread, or per part of the UNION) has already removed
        private static readonly Regex UnionText = new Regex(@"\bUNION\b(?!\s+ALL\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex DistinctText = new Regex(@"\bDISTINCT\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static void NoDuplicates(PlanOperator op, bool union, bool distinct)
        {
            if (!union && !distinct || !RemovesDuplicates(op) || !(op.ActualRows >= Thresholds.DuplicatesMinRows) || Removed(op)) return;
            var above = op.Parent;
            while (above != null && IsPassThrough(above)) above = above.Parent;
            if (above != null && RemovesDuplicates(above)) return;
            var input = op.Children[0];
            while (input.PhysicalOp == "Compute Scalar" || input.PhysicalOp == "Parallelism") input = input.Children[0];
            if (op.PhysicalOp == "Stream Aggregate" && input.PhysicalOp != "Sort") return; // Over rows already in order: next to nothing
            var ofUnion = union && (op.LogicalOp == "Union" || input.PhysicalOp == "Concatenation");
            if (!ofUnion && (!distinct || op.LogicalOp == "Union")) return;
            Warn(op, "NoDuplicates", (ofUnion ? "UNION" : "DISTINCT") + " removed no duplicates: " + Rows(op.ActualRows.Value) + " rows came in and as many went on. "
                + (ofUnion ? "If its parts cannot overlap, UNION ALL returns the same without this work" : "If the rows are unique anyway, the same query without it does less work"));
        }

        // A DISTINCT, a UNION or a GROUP BY that calculates nothing
        private static bool RemovesDuplicates(PlanOperator op) => op.Children.Count > 0
            && (op.LogicalOp == "Distinct Sort" || op.LogicalOp == "Flow Distinct" || op.LogicalOp == "Union"
                || op.LogicalOp == "Aggregate" && op.DefinedValues.All(d => Has(d, " = ANY(", StringComparison.Ordinal)));

        private static bool IsPassThrough(PlanOperator op) => op.Children.Count > 0
            && (op.PhysicalOp == "Compute Scalar" || op.PhysicalOp == "Parallelism" || op.PhysicalOp == "Concatenation" || op.LogicalOp == "Sort");

        // Fewer rows went on than came in, here or in a first pass below
        private static bool Removed(PlanOperator op) =>
            RemovesDuplicates(op) && !(op.ActualRows >= op.Children.Sum(c => c.ActualRows ?? 0)) || (RemovesDuplicates(op) || IsPassThrough(op)) && op.Children.Any(Removed);

        // A Sort or a Hash Match whose memory is sized for wide rows that are not there: a variable-length column counts as
        // half its declared length. Not when the rows themselves were overestimated. A large consumer's warning says it too
        private static void WideRows(PlanOperator op)
        {
            if (op.PhysicalOp != "Sort" && op.PhysicalOp != "Hash Match" || op.Children.Count == 0) return;
            var rows = HoldsBuildInput(op) ? op.Children[0] : op;
            var granted = op.Statement.GrantedMemoryKb;
            var used = op.Statement.MemoryGrant?.MaxUsedMemory;
            if (!(rows.AvgRowSize >= Thresholds.WideRowBytes) || !(granted >= Thresholds.WideRowsGrantKb) || !(granted >= used * Thresholds.WideRowsGrantFactor)
                || !(rows.ActualRows * 2 >= rows.EstimateRowsTotal) || rows.EstimatedDataSize / 1024 < granted * Thresholds.WideRowsGrantShare) return;
            var consumer = op.Warnings.FirstOrDefault(w => w.Type == "LargeMemoryConsumer"); // Has the size of the grant
            var text = "The memory of this " + op.PhysicalOp + " is sized for rows of " + Figures.Bytes(rows.AvgRowSize.Value) + ": a variable-length column counts as half its declared length, whatever is in it. "
                + (consumer == null ? "The statement got " + Figures.Size(granted) + " and used " + Figures.Size(used) + ". " : "")
                + "Declare the columns as long as the data needs, or keep the wide ones out of the " + (op.PhysicalOp == "Sort" ? "sort" : "hash table");
            if (consumer != null) Append(consumer, text, true);
            else Warn(op, "WideRows", text);
        }

        // A hash join keeps the rows of its first input, an aggregate and a sort their own
        private static bool HoldsBuildInput(PlanOperator op) => op.PhysicalOp == "Hash Match" && op.Children.Count > 1;

        #endregion

        #region What a warning rests on

        // Tooltip labels (DiagramData.Tooltip) of the figures a warning comes from: runtime ones in an actual plan,
        // else estimated. None for a warning about the plan's shape
        internal static IReadOnlyList<string> EvidenceFor(PlanWarning w, PlanOperator op)
        {
            var actual = op != null && op.ActualRows.HasValue;
            switch (w.Type)
            {
                case "ResidualIO":
                    {
                        var rows = op?.ActualRowsRead != null && op.ActualRows.HasValue
                            ? new[] { "Actual Rows", "Actual Rows Read" } : new[] { "Estimated Rows", "Estimated Rows To Be Read" };
                        // An expensive scan said in the same warning (AddCostWarnings): its figures too
                        return op != null && ExpensiveScanRows(op).HasValue ? rows.Concat(ScanCost).ToArray() : rows;
                    }
                case "CardinalityEstimate": return new[] { "Actual Rows", "Estimated Rows" };
                case "ThreadSkew": return new[] { "Actual Rows" };
                case "InsertExec": return actual ? new[] { "Actual Rows" } : NoLabels;
                case "NoDuplicates":
                case "IgnoreDupKey": return new[] { "Actual Rows" };
                case "DeepPaging": return new[] { actual ? "Actual Rows" : "Estimated Rows" };
                case "RowGoal": return new[] { "Actual Rows Read" };
                case "WideRows": return op != null && HoldsBuildInput(op) ? NoLabels : new[] { "Estimated Row Size" };
                case "ExpensiveLookup": return new[] { op?.ActualExecutions != null ? "Actual Executions" : "Estimated Executions" };
                case "Spool":
                    return op != null && PoorSpoolCache(op) ? new[] { "Actual Rows", "Actual Executions", "Actual Rebinds", "Actual Rewinds" }
                        : actual ? new[] { "Actual Rows", "Actual Executions" } : new[] { "Estimated Rows", "Estimated Executions" };
                case "LateFilter":
                    return actual ? new[] { "Actual Rows", "Actual Executions" } : new[] { "Estimated Rows", "Estimated Executions" };
                case "ExpensiveScan": return ScanCost;
                case "ManyToManyMerge": return actual ? new[] { "Actual Logical Reads" } : NoLabels;
                case "TableVariable":
                case "TableValuedFunction":
                    return new[] { "Object" };
                case "OptimizerEarlyAbort": return new[] { "Reason For Early Termination" };
                case "HighCompileCpu": return new[] { "Compile CPU" };
                case "ScalarUdfTime": return new[] { "UDF Elapsed Time", "UDF CPU Time" };
                case "SerialPlan": return new[] { "Non-Parallel Plan Reason" };
                case "ParallelNoGain": return new[] { "Degree of Parallelism", "Elapsed Time", "CPU Time" };
                case "UnusedMemoryGrant":
                case "MemoryGrantWarning":
                    return new[] { "Memory Grant", "Granted", "Max Used" };
                case "LargeMemoryGrant": return new[] { "Memory Grant", "Granted" };
                case "LargeMemoryConsumer": return op?.Counter(ThreadCounter.UsedMemoryGrant) != null ? new[] { "Used Memory Grant" } : NoLabels;
                case "MemoryGrantWait": return new[] { "Grant Wait Time" };
                default: return NoLabels;
            }
        }

        private static readonly string[] NoLabels = Array.Empty<string>();
        private static readonly string[] ScanCost = { "Estimated Operator Cost", "Table Cardinality" };

        #endregion

        #region Helpers

        // A scan of a table or an index (not a spool, not a Constant Scan)
        private static bool IsScan(PlanOperator op) =>
            op.PhysicalOp != null && op.PhysicalOp.Contains("Scan") && !op.PhysicalOp.Contains("Spool") && !op.PhysicalOp.Contains("Constant");

        // The logical reads of the operator and everything below it
        private static long SubtreeReads(PlanOperator op)
        {
            long sum = op.ActualLogicalReads ?? 0;
            foreach (var c in op.Children) sum += SubtreeReads(c);
            return sum;
        }

        // The expressions of an operator a UDF call can be in
        private static IEnumerable<string> Expressions(PlanOperator op)
        {
            if (op.Predicate != null) yield return op.Predicate;
            if (op.SeekPredicate != null) yield return op.SeekPredicate;
            foreach (var d in op.DefinedValues) yield return d;
        }

        // The statement text with its comments and string literals blanked out: a word inside them is not code
        internal static string Code(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            var sb = new StringBuilder(text);
            var pos = 0;
            while (SqlLexer.Next(text, ref pos, out var start, out var length, out var kind))
                if (kind == LexKind.LineComment || kind == LexKind.BlockComment || kind == LexKind.String)
                    for (var i = start; i < start + length; i++) if (sb[i] != '\n' && sb[i] != '\r') sb[i] = ' ';
            return sb.ToString();
        }

        private static void Warn(PlanStatement stmt, string type, string message) => stmt.MutableWarnings.Add(new PlanWarning
        {
            Statement = stmt, StatementId = stmt.StatementId, Type = type, Details = message, Message = message, Derived = true
        });

        private static void Warn(PlanOperator op, string type, string message) => op.MutableWarnings.Add(new PlanWarning
        {
            Statement = op.Statement, StatementId = op.Statement.StatementId, NodeId = op.NodeId,
            Type = type, Details = message, Message = message, Derived = true
        });

        // Count of rows, executions or reads as the arrows write it: halves up ("2.5" is 3), thousands separated
        private static string Rows(double rows) => Diagram.DiagramText.Rows(rows);
        private static string Number(double value) => value.ToString(value >= 100 ? "#,0" : "0.#", CultureInfo.InvariantCulture);

        #endregion
    }
}
