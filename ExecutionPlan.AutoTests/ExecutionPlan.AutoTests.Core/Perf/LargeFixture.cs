using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;

namespace ExecutionPlan.Tests
{
    // Generates Samples\Example_Large.sqlplan: a synthetic actual plan big enough to measure parsing, rendering and
    // memory (the largest real sample has 2,002 operators). Seeded PRNG: the same arguments give the same file, byte
    // for byte. Trees of the common shapes: Gather Streams over Hash Match / Merge Join / Nested Loops (Index Seek +
    // Key Lookup), Sort, Filter, Compute Scalar, Stream Aggregate, Top, scans. Counters are per thread (DOP 8 on
    // parallel branches); spills, implicit conversions, missing statistics, 10x estimate skew and one overloaded thread
    // feed the warnings and colouring rules. Random sequence of the JavaScript generator it replaced (mulberry32, the
    // same order of draws): the same plan
    internal sealed class LargeFixture
    {
        #region The file

        public const string FileName = "Example_Large.sqlplan";

        // Stress plan of the samples folder (Samples.PathOf): 10,000 operators in 40 statements, about 24 MB. Whole at once:
        // the test projects run side by side, another may ask for it, or write the same one, meanwhile
        public static void WriteDefault(string path)
        {
            var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                Write(temp, 10000, 40);
                File.Move(temp, path);
            }
            catch (IOException) when (File.Exists(path)) { }
            finally { File.Delete(temp); }
        }

        // Writes a plan of about that many operators; returns how many it wrote
        public static int Write(string path, int operators, int statements)
        {
            var g = new LargeFixture();
            var xml = g.Document(operators, statements, out var written);
            File.WriteAllText(path, xml, new UTF8Encoding(false));
            return written;
        }

        #endregion

        #region Deterministic PRNG (mulberry32, 32-bit arithmetic that wraps)

        private int _seed = 0x5eed1234;

        private double Rnd()
        {
            unchecked
            {
                _seed += 0x6D2B79F5;
                var s = _seed;
                var t = (int)((uint)(s ^ (int)((uint)s >> 15)) * (uint)(1 | s));
                t = (t + (int)((uint)(t ^ (int)((uint)t >> 7)) * (uint)(61 | t))) ^ t;
                return (uint)(t ^ (int)((uint)t >> 14)) / 4294967296.0;
            }
        }

        private T Pick<T>(params T[] list) => list[(int)Math.Floor(Rnd() * list.Length)];
        private double Between(double a, double b) => a + Rnd() * (b - a);
        // Nearest integer, halves up
        private static double Round(double x) => Math.Floor(x + 0.5);
        // Integer-valued figure as text
        private static string I(double x) => ((long)x).ToString(CultureInfo.InvariantCulture);

        // At most that many decimals, trailing zeros dropped. Rounded on the exact binary value (halves up), which
        // ToString("F6") of .NET Framework does not do beyond 15 digits
        internal static string Fmt(double value, int decimals = 6)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) throw new ArgumentOutOfRangeException(nameof(value));
            var bits = BitConverter.DoubleToInt64Bits(value);
            var negative = bits < 0;
            var exponent = (int)((bits >> 52) & 0x7FF);
            var mantissa = bits & 0xFFFFFFFFFFFFFL;
            if (exponent == 0) exponent = 1; else mantissa |= 1L << 52;
            exponent -= 1075; // value = mantissa * 2^exponent
            var scaled = new BigInteger(mantissa) * BigInteger.Pow(10, decimals);
            BigInteger n;
            if (exponent >= 0) n = scaled * BigInteger.Pow(2, exponent);
            else
            {
                var divisor = BigInteger.Pow(2, -exponent);
                n = (scaled * 2 + divisor) / (divisor * 2); // floor(x + 1/2)
            }
            var digits = n.ToString(CultureInfo.InvariantCulture).PadLeft(decimals + 1, '0');
            var text = digits.Substring(0, digits.Length - decimals) + "." + digits.Substring(digits.Length - decimals);
            text = text.TrimEnd('0').TrimEnd('.');
            return negative && n.Sign != 0 ? "-" + text : text;
        }

        #endregion

        #region The tables the plan reads

        private sealed class Table
        {
            public string Db, Schema, Name, Pk, Ix;
            public string[] Cols;
            public double Rows;
        }

        private static readonly Table[] Tables =
        {
            new Table { Db = "[DB]", Schema = "[dbo]", Name = "[Orders]", Pk = "[PK_Orders]", Ix = "[IX_Orders_CustomerId]", Cols = new[] { "OrderId", "CustomerId", "OrderDate", "Amount", "Status" }, Rows = 48000000 },
            new Table { Db = "[DB]", Schema = "[dbo]", Name = "[OrderLines]", Pk = "[PK_OrderLines]", Ix = "[IX_OrderLines_ProductId]", Cols = new[] { "OrderLineId", "OrderId", "ProductId", "Qty", "Price" }, Rows = 210000000 },
            new Table { Db = "[DB]", Schema = "[dbo]", Name = "[Customers]", Pk = "[PK_Customers]", Ix = "[IX_Customers_Email]", Cols = new[] { "CustomerId", "Email", "Name", "Country", "CreatedAt" }, Rows = 3200000 },
            new Table { Db = "[DB]", Schema = "[dbo]", Name = "[Products]", Pk = "[PK_Products]", Ix = "[IX_Products_Sku]", Cols = new[] { "ProductId", "Sku", "Name", "CategoryId", "ListPrice" }, Rows = 850000 },
            new Table { Db = "[DB]", Schema = "[sales]", Name = "[Payments]", Pk = "[PK_Payments]", Ix = "[IX_Payments_OrderId]", Cols = new[] { "PaymentId", "OrderId", "PaidAt", "Amount", "Method" }, Rows = 61000000 },
            new Table { Db = "[DB]", Schema = "[audit]", Name = "[Events]", Pk = null, Ix = null, Cols = new[] { "EventId", "OrderId", "Kind", "At", "Payload" }, Rows = 9000000 }
        };

        private static string ColRef(Table t, string column, string alias) =>
            "<ColumnReference Database=\"" + t.Db + "\" Schema=\"" + t.Schema + "\" Table=\"" + t.Name + "\"" + (alias != null ? " Alias=\"[" + alias + "]\"" : "") + " Column=\"" + column + "\" />";
        private static string OutputList(Table t, string alias, int n) => "<OutputList>" + string.Concat(t.Cols.Take(n).Select(c => ColRef(t, c, alias))) + "</OutputList>";
        private static string Scalar(string s) => "<ScalarOperator ScalarString=\"" + s + "\"><Identifier><ColumnReference Column=\"Expr1000\" /></Identifier></ScalarOperator>";
        private static string Inner(string bracketed) => bracketed.Substring(1, bracketed.Length - 2);

        #endregion

        #region Operator tree

        private sealed class Node
        {
            public string Name, Logical, Element, Attrs, ElementAttrs, Body, Alias, Warnings;
            public double Rows, RowSize, Io, Cpu, ActualFactor = 1, Subtree;
            public double? RowsRead, Execs;
            public bool Parallel, Memory;
            public int OutCols = 3;
            public Table Table;
            public List<Node> Kids = new List<Node>();
        }

        private Node Leaf(bool parallel, bool forceScan)
        {
            var t = Pick(Tables);
            var alias = "T" + (int)Math.Floor(Rnd() * 9);
            var kind = forceScan ? (t.Pk != null ? "cscan" : "tscan") : (t.Pk != null ? Pick("cscan", "seek", "seek", "cscan") : Pick("tscan", "tscan"));
            string Object(string index, string indexKind) =>
                "<Object Database=\"" + t.Db + "\" Schema=\"" + t.Schema + "\" Table=\"" + t.Name + "\"" + (index != null ? " Index=\"" + index + "\"" : "") + " Alias=\"[" + alias + "]\"" + (indexKind != null ? " IndexKind=\"" + indexKind + "\"" : "") + " Storage=\"RowStore\" />";
            var badStats = Rnd() < 0.06;
            if (kind == "tscan" || kind == "cscan")
            {
                var rows = Round(Between(1000, 400000));
                var rowsRead = Round(rows * Between(1, 40));
                var scan = new Node
                {
                    Name = kind == "tscan" ? "Table Scan" : "Clustered Index Scan", Logical = kind == "tscan" ? "Table Scan" : "Clustered Index Scan",
                    Element = kind == "tscan" ? "TableScan" : "IndexScan", Rows = rows, RowSize = 60 + t.Cols.Length * 8,
                    Io = rowsRead / 1350 * 0.003125, Cpu = 0.0001581 + rowsRead * 0.0000011, Parallel = parallel,
                    Attrs = " EstimatedRowsRead=\"" + I(rowsRead) + "\" TableCardinality=\"" + I(t.Rows) + "\""
                };
                scan.Body = Object(kind == "cscan" ? t.Pk : null, kind == "cscan" ? "Clustered" : null)
                    + "<Predicate>" + Scalar(t.Name + ".[" + t.Cols[3] + "] as [" + alias + "].[" + t.Cols[3] + "]&gt;(" + (int)Math.Floor(Rnd() * 1000) + ")") + "</Predicate>";
                scan.ElementAttrs = " Ordered=\"0\" ForcedIndex=\"0\" ForceScan=\"0\" NoExpandHint=\"0\" Storage=\"RowStore\"";
                scan.Table = t; scan.Alias = alias; scan.OutCols = 4; scan.RowsRead = rowsRead;
                scan.ActualFactor = Rnd() < 0.08 ? Between(12, 40) : Between(0.7, 1.4);
                scan.Warnings = badStats ? "<Warnings><ColumnsWithNoStatistics>" + ColRef(t, t.Cols[3], alias) + "</ColumnsWithNoStatistics></Warnings>" : "";
                return scan;
            }
            // Index Seek + Key Lookup under a Nested Loops: 3 operators
            var seekRows = Round(Between(50, 30000));
            var seek = new Node
            {
                Name = "Index Seek", Logical = "Index Seek", Element = "IndexScan", Rows = seekRows, RowSize = 23, Io = 0.003125 + seekRows / 1350 * 0.00074, Cpu = 0.0001581 + seekRows * 0.0000011,
                Parallel = parallel, Attrs = " EstimatedRowsRead=\"" + I(seekRows) + "\"", ElementAttrs = " Ordered=\"1\" ScanDirection=\"FORWARD\" ForcedIndex=\"0\" ForceSeek=\"0\" ForceScan=\"0\" NoExpandHint=\"0\" Storage=\"RowStore\"",
                Body = Object(t.Ix, "NonClustered") + "<SeekPredicates><SeekPredicateNew><SeekKeys><Prefix ScanType=\"EQ\"><RangeColumns>" + ColRef(t, t.Cols[1], alias) + "</RangeColumns><RangeExpressions>" + Scalar("[@p1]") + "</RangeExpressions></Prefix></SeekKeys></SeekPredicateNew></SeekPredicates>",
                Table = t, Alias = alias, OutCols = 2, RowsRead = seekRows
            };
            seek.ActualFactor = Between(0.8, 1.3);
            var lookup = new Node
            {
                Name = "Clustered Index Seek", Logical = "Clustered Index Seek", Element = "IndexScan", Rows = 1, RowSize = 60 + t.Cols.Length * 8, Io = 0.003125, Cpu = 0.0001581,
                Parallel = parallel, Attrs = " EstimateRebinds=\"" + I(seekRows - 1) + "\" EstimateRewinds=\"0\" EstimatedRowsRead=\"1\"", ElementAttrs = " Lookup=\"1\" Ordered=\"1\" ScanDirection=\"FORWARD\" ForcedIndex=\"0\" ForceSeek=\"0\" ForceScan=\"0\" NoExpandHint=\"0\" Storage=\"RowStore\"",
                Body = Object(t.Pk, "Clustered") + "<SeekPredicates><SeekPredicateNew><SeekKeys><Prefix ScanType=\"EQ\"><RangeColumns>" + ColRef(t, t.Cols[0], alias) + "</RangeColumns><RangeExpressions>"
                    + Scalar("[" + Inner(t.Db) + "].[" + Inner(t.Schema) + "]." + t.Name + ".[" + t.Cols[0] + "] as [" + alias + "].[" + t.Cols[0] + "]") + "</RangeExpressions></Prefix></SeekKeys></SeekPredicateNew></SeekPredicates>",
                Table = t, Alias = alias, OutCols = 3, Execs = seekRows, ActualFactor = 1
            };
            var loops = new Node
            {
                Name = "Nested Loops", Logical = "Inner Join", Element = "NestedLoops", Rows = seekRows, RowSize = 80, Io = 0, Cpu = seekRows * 0.00000418, Parallel = parallel,
                ElementAttrs = " Optimized=\"0\" WithUnorderedPrefetch=\"1\"",
                Body = "<OuterReferences>" + ColRef(t, t.Cols[0], alias) + "<ColumnReference Column=\"Expr1002\" /></OuterReferences>",
                Table = t, Alias = alias, OutCols = 5
            };
            loops.Kids.Add(seek); loops.Kids.Add(lookup);
            loops.ActualFactor = Between(0.8, 1.3);
            return loops;
        }

        private Node Unary(Node child, bool parallel)
        {
            var kind = Pick("Filter", "Compute Scalar", "Sort", "Stream Aggregate", "Top", "Repartition Streams");
            Table t = child.Table; var alias = child.Alias;
            Node n;
            switch (kind)
            {
                case "Filter":
                    n = new Node { Name = "Filter", Logical = "Filter", Element = "Filter", Rows = Math.Max(1, Round(child.Rows * Between(0.05, 0.6))), RowSize = child.RowSize, Io = 0, Cpu = child.Rows * 0.00000048, Parallel = parallel,
                        ElementAttrs = " StartupExpression=\"0\"", Body = "<Predicate>" + Scalar("[" + alias + "].[" + t.Cols[4] + "]=N'X'") + "</Predicate>", OutCols = child.OutCols };
                    n.ActualFactor = Rnd() < 0.1 ? Between(0.02, 0.08) : Between(0.8, 1.2);
                    break;
                case "Compute Scalar":
                {
                    var convert = Rnd() < 0.07;
                    // Expression is numbered while the tree is built, before the operators get their ids: always Expr1000
                    n = new Node { Name = "Compute Scalar", Logical = "Compute Scalar", Element = "ComputeScalar", Rows = child.Rows, RowSize = child.RowSize + 8, Io = 0, Cpu = child.Rows * 0.0000001, Parallel = parallel,
                        Body = "<DefinedValues><DefinedValue><ColumnReference Column=\"Expr1000\" />" + Scalar(convert ? "CONVERT_IMPLICIT(nvarchar(50),[" + alias + "].[" + t.Cols[1] + "],0)" : "[" + alias + "].[" + t.Cols[3] + "]*(1.1)") + "</DefinedValue></DefinedValues>",
                        OutCols = child.OutCols, ActualFactor = 1,
                        Warnings = convert ? "<Warnings><PlanAffectingConvert ConvertIssue=\"Cardinality Estimate\" Expression=\"CONVERT_IMPLICIT(nvarchar(50),[" + alias + "].[" + t.Cols[1] + "],0)\" /></Warnings>" : "" };
                    break;
                }
                case "Sort":
                {
                    var spill = Rnd() < 0.12;
                    n = new Node { Name = "Sort", Logical = "Sort", Element = "Sort", Rows = child.Rows, RowSize = child.RowSize, Io = 0.0112613 + child.Rows / 1000 * 0.0009, Cpu = 0.0001 + child.Rows * Log2(Math.Max(2, child.Rows)) * 0.0000012, Parallel = parallel,
                        ElementAttrs = " Distinct=\"0\"", Body = "<OrderBy><OrderByColumn Ascending=\"1\">" + ColRef(t, t.Cols[2], alias) + "</OrderByColumn></OrderBy>", OutCols = child.OutCols, ActualFactor = 1, Memory = true };
                    n.Warnings = spill
                        ? "<Warnings><SpillToTempDb SpillLevel=\"1\" SpilledThreadCount=\"" + (parallel ? 8 : 1) + "\" /><SortSpillDetails GrantedMemoryKb=\"" + I(Round(Between(1024, 65536))) + "\" UsedMemoryKb=\"" + I(Round(Between(1024, 65536)))
                          + "\" WritesToTempDb=\"" + I(Round(Between(100, 20000))) + "\" ReadsFromTempDb=\"" + I(Round(Between(100, 20000))) + "\" /></Warnings>"
                        : "";
                    break;
                }
                case "Stream Aggregate":
                    n = new Node { Name = "Stream Aggregate", Logical = "Aggregate", Element = "StreamAggregate", Rows = Math.Max(1, Round(child.Rows * Between(0.01, 0.2))), RowSize = 19, Io = 0, Cpu = child.Rows * 0.0000006, Parallel = parallel,
                        Body = "<DefinedValues><DefinedValue><ColumnReference Column=\"Expr1000\" /><ScalarOperator ScalarString=\"COUNT(*)\"><Aggregate AggType=\"countstar\" Distinct=\"0\" /></ScalarOperator></DefinedValue></DefinedValues><GroupBy>" + ColRef(t, t.Cols[1], alias) + "</GroupBy>", OutCols = 2 };
                    n.ActualFactor = Between(0.5, 1.5);
                    break;
                case "Top":
                    n = new Node { Name = "Top", Logical = "Top", Element = "Top", Rows = Math.Min(child.Rows, 100), RowSize = child.RowSize, Io = 0, Cpu = 0.00001, Parallel = parallel,
                        ElementAttrs = " RowCount=\"0\" IsPercent=\"0\" WithTies=\"0\"", Body = "<TopExpression>" + Scalar("(100)") + "</TopExpression>", OutCols = child.OutCols, ActualFactor = 1 };
                    break;
                default:
                    n = new Node { Name = "Parallelism", Logical = "Repartition Streams", Element = "Parallelism", Rows = child.Rows, RowSize = child.RowSize, Io = 0, Cpu = 0.0285 + child.Rows * 0.00000074, Parallel = true,
                        ElementAttrs = " PartitioningType=\"Hash\"", Body = "<PartitionColumns>" + ColRef(t, t.Cols[1], alias) + "</PartitionColumns>", OutCols = child.OutCols, ActualFactor = 1 };
                    break;
            }
            n.Table = t; n.Alias = alias; n.Kids.Add(child);
            return n;
        }

        private static double Log2(double x) => Math.Log(x) / Math.Log(2);

        private Node Binary(Node left, Node right, bool parallel)
        {
            var kind = Pick("Hash Match", "Hash Match", "Merge Join", "Nested Loops");
            Table t = left.Table; var alias = left.Alias;
            var rows = Math.Max(1, Round(Math.Min(left.Rows, right.Rows) * Between(0.3, 1.5)));
            var spill = kind == "Hash Match" && Rnd() < 0.1;
            Node n;
            if (kind == "Hash Match")
            {
                n = new Node { Name = "Hash Match", Logical = "Inner Join", Element = "Hash", Rows = rows, RowSize = left.RowSize + right.RowSize, Io = 0, Cpu = 0.0177 + (left.Rows + right.Rows) * 0.0000146, Parallel = parallel,
                    ElementAttrs = " BitmapCreator=\"0\"", Body = "<HashKeysBuild>" + ColRef(t, t.Cols[0], alias) + "</HashKeysBuild><HashKeysProbe>" + ColRef(right.Table, right.Table.Cols[1], right.Alias) + "</HashKeysProbe>", OutCols = 5, Memory = true };
                n.ActualFactor = Between(0.6, 1.6);
                n.Warnings = spill
                    ? "<Warnings><SpillToTempDb SpillLevel=\"" + Pick(1, 2) + "\" SpilledThreadCount=\"" + (parallel ? 8 : 1) + "\" /><HashSpillDetails GrantedMemoryKb=\"" + I(Round(Between(2048, 262144))) + "\" UsedMemoryKb=\"" + I(Round(Between(2048, 262144)))
                      + "\" WritesToTempDb=\"" + I(Round(Between(1000, 50000))) + "\" ReadsFromTempDb=\"" + I(Round(Between(1000, 50000))) + "\" /></Warnings>"
                    : "";
            }
            else if (kind == "Merge Join")
            {
                n = new Node { Name = "Merge Join", Logical = "Inner Join", Element = "Merge", Rows = rows, RowSize = left.RowSize + right.RowSize, Io = 0, Cpu = 0.0056 + (left.Rows + right.Rows) * 0.0000044, Parallel = parallel,
                    ElementAttrs = " ManyToMany=\"0\"", Body = "<InnerSideJoinColumns>" + ColRef(right.Table, right.Table.Cols[1], right.Alias) + "</InnerSideJoinColumns><OuterSideJoinColumns>" + ColRef(t, t.Cols[0], alias) + "</OuterSideJoinColumns><Residual>"
                        + Scalar("[" + alias + "].[" + t.Cols[0] + "]=[" + right.Alias + "].[" + right.Table.Cols[1] + "]") + "</Residual>", OutCols = 5 };
                n.ActualFactor = Between(0.7, 1.4);
            }
            else
            {
                var noPredicate = Rnd() < 0.04;
                n = new Node { Name = "Nested Loops", Logical = "Inner Join", Element = "NestedLoops", Rows = rows, RowSize = left.RowSize + right.RowSize, Io = 0, Cpu = left.Rows * right.Rows * 0.00000000418 + left.Rows * 0.00000418, Parallel = parallel,
                    ElementAttrs = " Optimized=\"0\"", Body = noPredicate ? "" : "<Predicate>" + Scalar("[" + alias + "].[" + t.Cols[0] + "]=[" + right.Alias + "].[" + right.Table.Cols[1] + "]") + "</Predicate>", OutCols = 5,
                    Warnings = noPredicate ? "<Warnings NoJoinPredicate=\"1\" />" : "" };
                n.ActualFactor = Between(0.7, 1.4);
            }
            n.Table = t; n.Alias = alias; n.Kids.Add(left); n.Kids.Add(right);
            return n;
        }

        // Subtree of about budget operators
        private Node Build(int budget, bool parallel)
        {
            if (budget <= 3) return budget >= 3 && Rnd() < 0.5 ? Leaf(parallel, false) : Leaf(parallel, true);
            if (Rnd() < 0.45) return Unary(Build(budget - 1, parallel), parallel);
            var leftBudget = (int)Math.Max(1, Round((budget - 1) * Between(0.3, 0.7)));
            var left = Build(leftBudget, parallel);
            var right = Build(budget - 1 - leftBudget, parallel);
            return Binary(left, right, parallel);
        }

        private static int Count(Node n) => 1 + n.Kids.Sum(Count);

        // Estimated subtree cost of every operator: its own I/O and CPU plus its inputs' subtrees (inputs first)
        private static double Cost(Node n)
        {
            double inputs = 0;
            foreach (var k in n.Kids) inputs += Cost(k);
            return n.Subtree = n.Io + n.Cpu + inputs;
        }

        #endregion

        #region XML

        private const string Ns = "http://schemas.microsoft.com/sqlserver/2004/07/showplan";
        private int _nodeId;
        private bool _skewThreadUsed;

        private void RelOp(StringBuilder sb, Node n)
        {
            var id = _nodeId++;
            var execs = n.Execs ?? 1;
            var subtree = n.Subtree;
            var rows = n.Rows;
            var actualRows = Math.Max(0, Round(rows * execs * n.ActualFactor));
            var threads = n.Parallel ? 8 : 0;

            var perThread = new List<KeyValuePair<int, double>>(); // Thread, rows
            if (threads > 0)
            {
                // Rows spread over 8 workers; once per file one thread gets most of the work (thread skew)
                var remaining = actualRows;
                var skew = !_skewThreadUsed && actualRows > 200000 && n.Name == "Clustered Index Scan";
                if (skew) _skewThreadUsed = true;
                for (var th = 1; th <= threads; th++)
                {
                    var share = th == threads ? remaining : Round(actualRows * (skew ? (th == 1 ? 0.6 : 0.4 / 7) : Between(0.9, 1.1) / threads));
                    remaining -= share;
                    perThread.Add(new KeyValuePair<int, double>(th, Math.Max(0, share)));
                }
                perThread.Insert(0, new KeyValuePair<int, double>(0, 0));
            }
            else perThread.Add(new KeyValuePair<int, double>(0, actualRows));
            var elapsed = Round(Math.Max(1, subtree * 1000 * Between(0.5, 2)));

            var rti = new StringBuilder("<RunTimeInformation>");
            var isLeafScan = n.Element == "IndexScan" || n.Element == "TableScan";
            var read = n.RowsRead ?? rows;
            foreach (var p in perThread)
            {
                var coordinator = p.Key == 0 && threads > 0; // Thread 0 of a parallel operator only coordinates
                var reads = isLeafScan
                    ? " ActualRowsRead=\"" + I(Round(read * execs * (p.Value / Math.Max(1, actualRows)))) + "\" ActualLogicalReads=\"" + I(Round((read / 50 + 3) * (execs > 1 ? execs : 1) * (threads > 0 ? 1.0 / threads : 1)))
                      + "\" ActualPhysicalReads=\"" + I(Round(Rnd() * 100)) + "\" ActualReadAheads=\"0\" ActualLobLogicalReads=\"0\" ActualLobPhysicalReads=\"0\" ActualLobReadAheads=\"0\""
                    : "";
                var rebinds = execs > 1 ? " ActualRebinds=\"" + I(Round(execs / (threads > 0 ? threads : 1))) + "\" ActualRewinds=\"0\"" : "";
                rti.Append("<RunTimeCountersPerThread Thread=\"").Append(p.Key).Append("\" ActualRows=\"").Append(I(p.Value)).Append('"').Append(rebinds)
                   .Append(" Batches=\"0\" ActualEndOfScans=\"").Append(coordinator ? "0" : I(execs))
                   .Append("\" ActualExecutions=\"").Append(coordinator ? "0" : I(Math.Max(1, Round(execs / (threads > 0 ? threads : 1)))))
                   .Append("\" ActualExecutionMode=\"Row\" ActualElapsedms=\"").Append(coordinator ? "0" : I(elapsed))
                   .Append("\" ActualCPUms=\"").Append(coordinator ? "0" : I(Round(elapsed * Between(0.2, 0.9)))).Append('"');
                if (isLeafScan) rti.Append(" ActualScans=\"").Append(coordinator ? "0" : I(execs)).Append('"');
                rti.Append(reads).Append(" />");
            }
            rti.Append("</RunTimeInformation>");

            var ownRebinds = n.Attrs != null && n.Attrs.Contains("EstimateRebinds");
            sb.Append("<RelOp NodeId=\"").Append(id).Append("\" PhysicalOp=\"").Append(n.Name).Append("\" LogicalOp=\"").Append(n.Logical)
              .Append("\" EstimateRows=\"").Append(Fmt(rows, 2)).Append("\" EstimateIO=\"").Append(Fmt(n.Io)).Append("\" EstimateCPU=\"").Append(Fmt(n.Cpu))
              .Append("\" AvgRowSize=\"").Append(I(n.RowSize)).Append("\" EstimatedTotalSubtreeCost=\"").Append(Fmt(subtree)).Append("\" Parallel=\"").Append(n.Parallel ? 1 : 0).Append('"')
              .Append(n.Attrs ?? "").Append(ownRebinds ? "" : " EstimateRebinds=\"0\" EstimateRewinds=\"0\"").Append(" EstimatedExecutionMode=\"Row\">")
              .Append(OutputList(n.Table, n.Alias, n.OutCols)).Append(n.Warnings ?? "").Append(n.Memory ? "<MemoryFractions Input=\"1\" Output=\"1\" />" : "").Append(rti)
              .Append('<').Append(n.Element).Append(n.ElementAttrs ?? "").Append('>').Append(n.Body ?? "");
            foreach (var k in n.Kids) RelOp(sb, k);
            sb.Append("</").Append(n.Element).Append("></RelOp>");
        }

        private string Statement(int i, int budget, out int operators)
        {
            _nodeId = 0;
            var parallel = Rnd() < 0.6;
            var tree = Build(Math.Max(3, budget - (parallel ? 1 : 0)), parallel);
            if (parallel)
            {
                var gather = new Node { Name = "Parallelism", Logical = "Gather Streams", Element = "Parallelism", Rows = tree.Rows, RowSize = tree.RowSize, Io = 0, Cpu = 0.0285 + tree.Rows * 0.00000074, Parallel = true, Table = tree.Table, Alias = tree.Alias, OutCols = tree.OutCols, ActualFactor = 1 };
                gather.Kids.Add(tree);
                tree = gather;
            }
            operators = Count(tree);
            var cost = Cost(tree);
            var body = new StringBuilder();
            RelOp(body, tree);
            var text = "SELECT TOP (100) o.OrderId, o.CustomerId, SUM(l.Qty * l.Price) AS Total\r\nFROM dbo.Orders AS o\r\nJOIN dbo.OrderLines AS l ON l.OrderId = o.OrderId\r\nWHERE o.OrderDate &gt;= @from AND o.Status = N'X' -- statement " + i + ", " + operators + " operators\r\nGROUP BY o.OrderId, o.CustomerId\r\nORDER BY Total DESC;";
            var grant = Round(Between(1024, 4000000));
            var sb = new StringBuilder();
            sb.Append("<StmtSimple StatementCompId=\"").Append(i).Append("\" StatementEstRows=\"").Append(Fmt(tree.Rows, 2)).Append("\" StatementId=\"").Append(i)
              .Append("\" StatementOptmLevel=\"FULL\" StatementOptmEarlyAbortReason=\"TimeOut\" CardinalityEstimationModelVersion=\"150\" StatementSubTreeCost=\"").Append(Fmt(cost))
              .Append("\" StatementText=\"").Append(text).Append("\" StatementType=\"SELECT\" QueryHash=\"0x").Append(((uint)((ulong)i * 2654435761UL)).ToString("x16", CultureInfo.InvariantCulture))
              .Append("\" QueryPlanHash=\"0x").Append(((uint)((ulong)i * 40503UL)).ToString("x16", CultureInfo.InvariantCulture)).Append("\" RetrievedFromCache=\"true\" SecurityPolicyApplied=\"false\">")
              .Append("<StatementSetOptions QUOTED_IDENTIFIER=\"true\" ARITHABORT=\"true\" CONCAT_NULL_YIELDS_NULL=\"true\" ANSI_NULLS=\"true\" ANSI_PADDING=\"true\" ANSI_WARNINGS=\"true\" NUMERIC_ROUNDABORT=\"false\" />")
              .Append("<QueryPlan DegreeOfParallelism=\"").Append(parallel ? 8 : 1).Append("\" MemoryGrant=\"").Append(I(grant)).Append("\" CachedPlanSize=\"").Append(I(Round(operators * 3.5)))
              .Append("\" CompileTime=\"").Append(I(Round(Between(20, 900)))).Append("\" CompileCPU=\"").Append(I(Round(Between(20, 800)))).Append("\" CompileMemory=\"").Append(I(Round(Between(500, 60000)))).Append("\">")
              .Append("<MemoryGrantInfo SerialRequiredMemory=\"1024\" SerialDesiredMemory=\"").Append(I(Round(grant * 1.5))).Append("\" RequiredMemory=\"").Append(I(Round(grant * 0.01)))
              .Append("\" DesiredMemory=\"").Append(I(Round(grant * 1.2))).Append("\" RequestedMemory=\"").Append(I(grant)).Append("\" GrantWaitTime=\"0\" GrantedMemory=\"").Append(I(grant))
              .Append("\" MaxUsedMemory=\"").Append(I(Round(grant * Between(0.05, 1)))).Append("\" MaxQueryMemory=\"8000000\" />")
              .Append("<OptimizerHardwareDependentProperties EstimatedAvailableMemoryGrant=\"8000000\" EstimatedPagesCached=\"2000000\" EstimatedAvailableDegreeOfParallelism=\"8\" MaxCompileMemory=\"60000000\" />")
              .Append("<WaitStats><Wait WaitType=\"SOS_SCHEDULER_YIELD\" WaitTimeMs=\"").Append(I(Round(Between(1, 500)))).Append("\" WaitCount=\"").Append(I(Round(Between(10, 5000))))
              .Append("\" /><Wait WaitType=\"PAGEIOLATCH_SH\" WaitTimeMs=\"").Append(I(Round(Between(1, 3000)))).Append("\" WaitCount=\"").Append(I(Round(Between(10, 9000))))
              .Append("\" /><Wait WaitType=\"CXPACKET\" WaitTimeMs=\"").Append(I(Round(Between(1, 9000)))).Append("\" WaitCount=\"").Append(I(Round(Between(10, 9000)))).Append("\" /></WaitStats>")
              .Append("<QueryTimeStats CpuTime=\"").Append(I(Round(cost * 800))).Append("\" ElapsedTime=\"").Append(I(Round(cost * 1100))).Append("\" />")
              .Append(body)
              .Append("<ParameterList><ColumnReference Column=\"@from\" ParameterDataType=\"datetime2(7)\" ParameterCompiledValue=\"'2026-01-01 00:00:00.0000000'\" ParameterRuntimeValue=\"'2026-06-01 00:00:00.0000000'\" /></ParameterList>")
              .Append("</QueryPlan></StmtSimple>");
            return sb.ToString();
        }

        // Build spends its budget only approximately (leaves are 1 or 3 operators): each statement's budget is
        // corrected by the ratio so far, the total lands within a few percent of totalOperators
        private string Document(int totalOperators, int statements, out int written)
        {
            var parts = new List<string>();
            double opsTotal = 0, budgetTotal = 0;
            for (var i = 1; i <= statements; i++)
            {
                var remaining = Math.Max(3, totalOperators - opsTotal);
                var correction = opsTotal > 0 ? budgetTotal / opsTotal : 1;
                var budget = (int)Math.Max(3, Round(remaining / (statements - i + 1) * correction));
                parts.Add(Statement(i, budget, out var operators));
                budgetTotal += budget;
                opsTotal += operators;
            }
            written = (int)opsTotal;
            return "<?xml version=\"1.0\" encoding=\"utf-16\"?>\r\n<ShowPlanXML xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\" xmlns:xsd=\"http://www.w3.org/2001/XMLSchema\" Version=\"1.539\" Build=\"15.0.4470.1\" xmlns=\"" + Ns + "\">\r\n<BatchSequence><Batch><Statements>\r\n"
                + string.Join("\r\n", parts) + "\r\n</Statements></Batch></BatchSequence></ShowPlanXML>\r\n";
        }

        #endregion
    }
}
