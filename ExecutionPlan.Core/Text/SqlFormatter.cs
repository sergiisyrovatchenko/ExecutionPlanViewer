using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace ExecutionPlan.Core.Text
{
    // House style of Samples\Query_01.sql and Query_02.sql: a clause per line, lists and aliases aligned, keywords in upper case; only whitespace and case change
    public static class SqlFormatter
    {
        #region Limits

        private const int Indent = 4;
        private const int InlineLimit = 80; // A subquery or CASE shorter than this stays on one line
        private const int WindowLimit = 120; // An OVER (...) shorter than this stays on one line

        #endregion

        #region Vocabulary

        // The formatter's own word sets; the lists shared with the highlighter and the anonymizer are in SqlVocabulary

        // Reserved words: upper case wherever they appear bare (such a name cannot be a column or an alias)
        private static readonly HashSet<string> Keywords = SqlVocabulary.ReservedWords;
        // Type names: upper case in a type position (after a variable or column name, after AS in CAST, before a length)
        private static readonly HashSet<string> TypeNames = SqlVocabulary.TypeNames;
        // Built-in functions in upper case; any other name before "(" is a user function and keeps its case
        private static readonly HashSet<string> Functions = SqlVocabulary.Functions;
        // JOIN and its qualifiers (INNER, LEFT OUTER, CROSS ...): one clause with the JOIN, one line in the FROM group
        private static readonly HashSet<string> JoinWords = new HashSet<string>(SqlVocabulary.JoinQualifiers, StringComparer.OrdinalIgnoreCase) { "JOIN" };
        // The qualifiers that open a JOIN clause (OUTER only follows one of them); LEFT( and RIGHT( are functions
        private static readonly HashSet<string> JoinPrefixes = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "INNER", "LEFT", "RIGHT", "FULL", "CROSS" };
        // Words that are keywords only next to certain neighbours (a column may be called row, key, level, ...)
        private static readonly HashSet<string> ContextualKeywords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "ROWS", "ROW", "RANGE", "UNBOUNDED", "PRECEDING", "FOLLOWING", "CURRENT", "ONLY", "NEXT", "FIRST", "TIES", "MATCHED", "TARGET", "SOURCE", "USING", "WITHIN",
            "OPEN", "CLOSE", "NOLOCK", "READUNCOMMITTED", "FORCESEEK", "RECOMPILE", "MAXDOP", "OPTIMIZE", "UNKNOWN", "KEY", "LEVEL", "ISOLATION", "READ", "UNCOMMITTED", "COMMITTED",
            "NOCOUNT", "ARITHABORT", "STATISTICS", "IO", "OFF", "CHECK", "MAX", "MIN", "TIME", "GROUP", "ROLLUP", "CUBE", "INCLUDE"
        };
        // Words after which "(" takes a space; after any other word it opens a call or a hint and hugs the word
        private static readonly HashSet<string> SpaceBeforeParen = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "IN", "EXISTS", "AND", "OR", "NOT", "ON", "WHERE", "FROM", "JOIN", "APPLY", "VALUES", "SELECT", "AS", "THEN", "ELSE", "WHEN", "OVER", "BETWEEN", "LIKE", "IS", "HAVING",
            "USING", "IF", "WHILE", "RETURN", "UNION", "EXCEPT", "INTERSECT", "ALL", "=", "<>", "!=", "<", ">", "<=", ">=", "+", "-", "*", "/", ",", "BY", "CURSOR", "PRINT", "SET",
            "INSERT", "UPDATE", "DELETE", "MERGE", "INTO", "TABLE", "INDEX", "GROUP", "CHECK", "WITH", "TOP", "OPTION", "INCLUDE", "KEY", "UNIQUE", "CLUSTERED",
            "NONCLUSTERED", "XMLNAMESPACES"
        };
        // The words that open a constraint in a column block (PRIMARY KEY (a, b)): no column, kept out of the alignment
        private static readonly HashSet<string> ConstraintWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "PRIMARY", "CONSTRAINT", "UNIQUE", "FOREIGN", "CHECK", "INDEX", "PERIOD"
        };
        // Statement starters: a blank line before them, except the first and a SELECT that continues an INSERT / UNION
        private static readonly HashSet<string> StatementStart = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "DECLARE", "CREATE", "DROP", "INSERT", "UPDATE", "DELETE", "MERGE", "IF", "WHILE", "OPEN", "CLOSE", "DEALLOCATE", "FETCH", "EXEC", "EXECUTE", "RETURN", "USE", "TRUNCATE", "ALTER", "PRINT", "SET", "SELECT", "WITH", "GO",
            "COMMIT", "ROLLBACK", "THROW", "RAISERROR", "BEGIN"
        };
        // The openers whose single statement, without BEGIN, sits one step in under them
        private static readonly HashSet<string> ControlWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "IF", "ELSE", "WHILE" };
        // WITH after these opens no CTE: TOP 10 WITH TIES, ALTER TABLE ... WITH CHECK, GROUP BY a WITH ROLLUP, CREATE PROC ... WITH RECOMPILE
        private static readonly HashSet<string> WithNoCte = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "TIES", "CHECK", "NOCHECK", "ROLLUP", "CUBE", "RECOMPILE", "ENCRYPTION", "SCHEMABINDING"
        };
        // The objects of DROP ... IF EXISTS, where IF opens no statement
        private static readonly HashSet<string> DropObjects = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "TABLE", "INDEX", "VIEW", "PROCEDURE", "FUNCTION", "TRIGGER", "SCHEMA"
        };
        private static readonly HashSet<string> ClauseStart = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "SELECT", "FROM", "WHERE", "GROUP", "HAVING", "ORDER", "UNION", "EXCEPT", "INTERSECT", "INSERT", "UPDATE", "DELETE", "MERGE", "SET", "VALUES", "DECLARE", "WITH", "OPTION",
            "CREATE", "DROP", "IF", "ELSE", "WHILE", "BEGIN", "END", "OPEN", "CLOSE", "DEALLOCATE", "FETCH", "EXEC", "EXECUTE", "RETURN", "USE", "TRUNCATE", "ALTER", "PRINT", "GO", "OUTPUT",
            "JOIN", "INNER", "LEFT", "RIGHT", "FULL", "CROSS", "OUTER", "WHEN", "USING", "COMMIT", "ROLLBACK", "THROW", "RAISERROR"
        };

        #endregion

        #region Token tree

        private abstract class Node { }
        private sealed class Tok : Node { public string Text; public bool IsComment => Text.StartsWith("--", StringComparison.Ordinal) || Text.StartsWith("/*", StringComparison.Ordinal); public bool IsLineComment => Text.StartsWith("--", StringComparison.Ordinal); }
        private sealed class Group : Node { public readonly List<Node> Items = new List<Node>(); public bool Closed; }

        private static string Word(Node n) => n is Tok t ? t.Text : null;
        private static bool Is(Node n, string word) => n is Tok t && t.Text.Equals(word, StringComparison.OrdinalIgnoreCase);
        private static bool IsAny(Node n, HashSet<string> set) => n is Tok t && set.Contains(t.Text);

        public static string Format(string sql)
        {
            if (string.IsNullOrWhiteSpace(sql)) return sql ?? "";
            var tokens = Tokenize(sql);
            if (Nesting(tokens) > MaxNesting) return sql;
            var root = BuildTree(tokens);
            var w = new Writer();
            FormatBody(root, 0, w);
            return w.ToString();
        }

        // The layout recurses per parenthesis and CASE: deeper text (a generated one) stays as it is, thousands of
        // levels would overflow the stack and end the process
        private const int MaxNesting = 100;

        private static int Nesting(List<string> tokens)
        {
            int depth = 0, max = 0;
            foreach (var t in tokens)
            {
                if (t == "(" || t.Equals("CASE", StringComparison.OrdinalIgnoreCase)) max = Math.Max(max, ++depth);
                else if (depth > 0 && (t == ")" || t.Equals("END", StringComparison.OrdinalIgnoreCase))) depth--;
            }
            return max;
        }

        // Parentheses become groups; an unmatched ")" stays a token, an unclosed "(" a group without ")": nothing is lost
        private static List<Node> BuildTree(List<string> tokens)
        {
            var root = new List<Node>();
            var stack = new Stack<Group>();
            var top = root;
            foreach (var t in tokens)
            {
                if (t == "(") { var g = new Group(); top.Add(g); stack.Push(g); top = g.Items; }
                else if (t == ")")
                {
                    if (stack.Count > 0) { stack.Pop().Closed = true; top = stack.Count > 0 ? stack.Peek().Items : root; }
                    else top.Add(new Tok { Text = ")" });
                }
                else top.Add(new Tok { Text = t });
            }
            return root;
        }

        #endregion

        #region Lines

        private sealed class Writer
        {
            private readonly StringBuilder _sb = new StringBuilder();
            public bool IsEmpty => _sb.Length == 0;
            // Writes a line or a rendered piece of lines, every line without its trailing spaces
            public void Line(int indent, string text)
            {
                if (_sb.Length > 0) _sb.Append("\r\n");
                text = TrimLineEnds(text);
                if (text.Length > 0) _sb.Append(' ', indent).Append(text);
            }
            private static string TrimLineEnds(string text)
            {
                text = text.TrimEnd();
                if (text.IndexOf(" \r\n", StringComparison.Ordinal) < 0) return text;
                var sb = new StringBuilder(text.Length);
                var lineStart = 0;
                for (var i = 0; i <= text.Length; i++)
                {
                    if (i < text.Length && text[i] != '\n') continue;
                    var end = i;
                    if (end > lineStart && text[end - 1] == '\r') end--;
                    while (end > lineStart && text[end - 1] == ' ') end--;
                    sb.Append(text, lineStart, end - lineStart);
                    if (i < text.Length) sb.Append("\r\n");
                    lineStart = i + 1;
                }
                return sb.ToString();
            }
            // Ends the last line with a blank one, unless the text is empty or already ends so
            public void Blank()
            {
                var n = _sb.Length;
                if (n == 0 || n >= 4 && _sb[n - 1] == '\n' && _sb[n - 2] == '\r' && _sb[n - 3] == '\n' && _sb[n - 4] == '\r') return;
                _sb.Append("\r\n");
            }
            // Appends to the last line (BEGIN after WHILE / IF)
            public void AppendToLastLine(string text) => _sb.Append(text);
            public override string ToString() => _sb.ToString();
        }

        #endregion

        #region Statements and clauses

        // A body (a statement, a subquery, a CTE, a BEGIN block) split into clauses and laid out clause by clause
        private static void FormatBody(List<Node> nodes, int indent, Writer w)
        {
            var clauses = SplitClauses(nodes);
            string prevKind = null;
            var prevEndsWithLineComment = false; // "IF ... -- note" must not get " BEGIN" appended into the comment
            var fromGroup = new List<string>(); // Consecutive FROM / JOIN lines, aligned on " AS " before they are written
            var fromIndent = indent;
            var blockIndent = indent;
            var single = 0; // The step of the statement under IF / ELSE / WHILE without BEGIN

            void FlushFrom()
            {
                if (fromGroup.Count == 0) return;
                AlignSources(fromGroup);
                foreach (var l in fromGroup) w.Line(fromIndent, l);
                fromGroup.Clear();
            }

            for (var c = 0; c < clauses.Count; c++)
            {
                var clause = clauses[c];
                if (clause.Count == 0) continue;
                var lead = clause.Count > 1 && Is(clause[0], ";") ? 1 : 0; // ";WITH": the ";" opens the clause
                var kind = (Word(clause[lead]) ?? "").ToUpperInvariant(); // "" when the clause opens with a group ("(SELECT ...) UNION ALL ..."): rendered by the default branch
                var isJoin = JoinWords.Contains(kind);
                if (!isJoin && kind != "FROM") FlushFrom();

                var startsNew = prevKind != null && StartsNewStatement(kind, prevKind, clause);
                if (startsNew) w.Blank();
                if (ControlWords.Contains(prevKind ?? "") && kind != "BEGIN") single += Indent;
                else if (kind == "ELSE") single = Math.Max(0, single - Indent);
                else if (startsNew) single = 0;
                var at = blockIndent + single;

                switch (kind)
                {
                    case "SELECT": SelectClause(clause, at, w); break;
                    case "FROM":
                    case "JOIN": case "INNER": case "LEFT": case "RIGHT": case "FULL": case "CROSS": case "OUTER": case "USING":
                        {
                            var line = SourceClause(clause, at, out var multiLine);
                            var apply = clause.Count > 1 && Is(clause[1], "APPLY"); // APPLY and USING stand apart from the aligned FROM / JOIN lines
                            if (multiLine || apply || kind == "USING") { FlushFrom(); w.Line(at, line); }
                            else { if (fromGroup.Count == 0) fromIndent = at; fromGroup.Add(line); }
                            break;
                        }
                    case "WHERE": case "HAVING": ConditionClause(clause, at, w); break;
                    case "GROUP": case "ORDER": ListAfterHeader(clause, 2, at, w); break;
                    case "INSERT": InsertClause(clause, at, w); break;
                    case "CREATE": CreateClause(clause, at, w); break;
                    case "DECLARE": DeclareClause(clause, at, w); break;
                    case "SET":
                        if (prevKind == "UPDATE") ListAfterHeader(clause, 1, at, w);
                        else w.Line(at, Render(clause, at, true));
                        break;
                    case "WITH": CteClause(clause, at, w); break;
                    case "WHEN": MergeWhen(clause, at, w); break;
                    case "BEGIN":
                        if (clause.Count > 1 && (Is(clause[1], "TRAN") || Is(clause[1], "TRANSACTION") || Is(clause[1], "DISTRIBUTED")))
                        {
                            w.Line(at, Render(clause, at, true)); // BEGIN TRAN is a statement, not a block
                            kind = "BEGIN TRAN"; // So the next statement gets its blank line
                            break;
                        }
                        if (!w.IsEmpty && !prevEndsWithLineComment && ControlWords.Contains(prevKind ?? "")) w.AppendToLastLine(" BEGIN");
                        else w.Line(blockIndent, "BEGIN");
                        if (clause.Count > 1) w.AppendToLastLine(" " + Render(clause.Skip(1).ToList(), blockIndent, true).TrimEnd()); // BEGIN TRY / BEGIN CATCH
                        blockIndent += Indent;
                        break;
                    case "END":
                        blockIndent = Math.Max(indent, blockIndent - Indent);
                        w.Line(blockIndent, Render(clause, blockIndent, true));
                        break;
                    default:
                        w.Line(at, Render(clause, at, true));
                        break;
                }
                prevKind = JoinWords.Contains(kind) ? "JOIN" : kind;
                prevEndsWithLineComment = clause[clause.Count - 1] is Tok last && last.IsLineComment;
            }
            FlushFrom();
        }

        // True when a blank line goes before this clause: it starts a statement and no exception applies
        private static bool StartsNewStatement(string kind, string prevKind, List<Node> clause)
        {
            if (!StatementStart.Contains(kind)) return false;
            // The SELECT that feeds an INSERT or a UNION continues that statement, and the statement a CTE is for
            if (kind == "SELECT" && (prevKind == "INSERT" || prevKind == "UNION" || prevKind == "EXCEPT" || prevKind == "INTERSECT")) return false;
            if (prevKind == "WITH" && (kind == "SELECT" || kind == "INSERT" || kind == "UPDATE" || kind == "DELETE" || kind == "MERGE")) return false;
            // UPDATE ... SET is one statement
            if (kind == "SET" && prevKind == "UPDATE") return false;
            // A run of SET or DECLARE statements is one block
            if (kind == prevKind && (kind == "SET" || kind == "DECLARE")) return false;
            // ELSE belongs to its IF
            if (kind == "ELSE") return false;
            // The first statement of a block, or the single statement of IF / ELSE / WHILE, sits right under its opener
            if (prevKind == "BEGIN" || ControlWords.Contains(prevKind)) return false;
            // BEGIN CATCH follows its END TRY directly
            if (kind == "BEGIN" && clause.Count > 1 && Is(clause[1], "CATCH")) return false;
            return true;
        }

        // Top-level nodes cut at clause keywords (CASE ... END and hints are not clauses)
        private static List<List<Node>> SplitClauses(List<Node> nodes)
        {
            var result = new List<List<Node>>();
            var current = new List<Node>();
            var caseDepth = 0;
            for (var i = 0; i < nodes.Count; i++)
            {
                var n = nodes[i];
                var word = Word(n);
                var starts = false;
                if (word != null)
                {
                    var w = word.ToUpperInvariant();
                    if (w == "CASE") caseDepth++;
                    else if (w == "END" && caseDepth > 0) { caseDepth--; current.Add(n); continue; }
                    if (caseDepth == 0 && ClauseStart.Contains(w))
                    {
                        var prev = i > 0 ? nodes[i - 1] : null;
                        var next = i + 1 < nodes.Count ? nodes[i + 1] : null;
                        var head = current.Count > 0 ? (Word(current[0]) ?? "").ToUpperInvariant() : "";
                        starts = OpensClause(w, head, prev, next) && !(current.Count == 1 && Is(current[0], ";") && w == "WITH"); // ";WITH": opened at its ";"
                    }
                    else if (caseDepth == 0 && w == ";" && i + 1 < nodes.Count && Is(nodes[i + 1], "WITH")
                             && OpensClause("WITH", "", n, i + 2 < nodes.Count ? nodes[i + 2] : null))
                        starts = true; // The ";" a CTE is written with goes to its line
                }
                if (starts && current.Count > 0) { result.Add(current); current = new List<Node>(); }
                current.Add(n);
            }
            if (current.Count > 0) result.Add(current);
            return result;
        }

        // Whether the clause word opens a clause here or stays inside the clause of head (FETCH NEXT, WITH TIES, ...)
        private static bool OpensClause(string w, string head, Node prev, Node next)
        {
            if (head == "FETCH" && w != "FETCH") return false; // FETCH NEXT FROM cur INTO @x
            switch (w)
            {
                case "FETCH": return !(Is(prev, "ROWS") || Is(prev, "ROW")); // OFFSET n ROWS FETCH NEXT m ROWS ONLY
                case "WITH": return !(next is Group) && !IsAny(next, WithNoCte); // WITH (NOLOCK) is a hint
                case "ALTER": return !Is(prev, "OR"); // CREATE OR ALTER PROCEDURE
                case "GROUP": return !Is(prev, "WITHIN"); // STRING_AGG(...) WITHIN GROUP (...)
                case "OUTPUT": return head != "EXEC" && head != "EXECUTE" && head != "DECLARE" && head != "CREATE" && head != "ALTER"; // EXEC p @x OUTPUT
                case "UPDATE": case "INSERT": case "DELETE": case "SET": case "VALUES": return head != "WHEN"; // MERGE: WHEN MATCHED THEN UPDATE SET ...
                case "USING": return head == "MERGE";
                case "OUTER": return Is(next, "APPLY") || Is(next, "JOIN"); // LEFT OUTER JOIN: OUTER is inside
                case "INNER": case "LEFT": case "RIGHT": case "FULL": case "CROSS": return Is(next, "JOIN") || Is(next, "OUTER") || Is(next, "APPLY"); // LEFT(...) the function
                case "JOIN": return !(IsAny(prev, JoinPrefixes) || Is(prev, "OUTER")); // LEFT JOIN is one clause
                case "IF": return !IsAny(prev, DropObjects); // DROP TABLE IF EXISTS
                default: return true;
            }
        }

        #endregion

        #region Clause layouts

        // SELECT [DISTINCT] [TOP (n)], the first item on its line, the others under it comma first, "=" or AS aligned
        private static void SelectClause(List<Node> clause, int indent, Writer w)
        {
            var i = 1;
            while (i < clause.Count && (Is(clause[i], "DISTINCT") || Is(clause[i], "ALL") || Is(clause[i], "TOP") || Is(clause[i], "PERCENT") || Is(clause[i], "WITH") || Is(clause[i], "TIES")
                                        || (clause[i] is Group && Is(clause[i - 1], "TOP")) || (Word(clause[i]) != null && char.IsDigit(Word(clause[i])[0]) && Is(clause[i - 1], "TOP"))))
                i++;
            var header = Render(clause.Take(i).ToList(), indent, false); // Rendered together, so WITH TIES gets its case from its neighbours
            var items = SplitCommas(clause.Skip(i).ToList());
            if (items.Count == 0) { w.Line(indent, header); return; }
            if (!EndsWithLineBreak(header)) { ListUnderHeader(header, items, indent, w, aliases: true); return; }

            w.Line(indent, header);
            var rendered = items.Select(it => Render(it, indent + Indent + 2, true)).ToList();
            AlignAliases(rendered, indent + Indent + 2);
            WriteItems(rendered, indent + Indent, w);
        }

        // The items a line each, comma first, the first one shifted by the width of the comma
        private static void WriteItems(List<string> items, int indent, Writer w)
        {
            for (var k = 0; k < items.Count; k++) w.Line(indent, (k == 0 ? "  " : ", ") + items[k]);
        }

        // FROM x AS a / JOIN y AS b ON ... on a line each, a long subquery expanded, a short one inline; further ON
        // conditions under it, AND right-aligned under ON
        private static string SourceClause(List<Node> clause, int indent, out bool multiLine)
        {
            var sb = new StringBuilder();
            multiLine = false;
            var count = clause.Count;
            List<Node> condition = null;
            for (var k = 1; k < clause.Count; k++)
            {
                if (!Is(clause[k], "ON")) continue;
                var rest = clause.Skip(k + 1).ToList();
                if (HasBoolean(rest)) { condition = rest; count = k + 1; } // Render up to and including ON, then the lines
                break;
            }
            // Nodes between the subquery sources rendered as one segment, so the case, unary sign and comment rules see
            // their neighbours (b.x = -1, CONVERT(DATETIME, ...))
            var segment = new List<Node>();
            void FlushSegment() { if (segment.Count > 0) { Append(sb, Render(segment, indent, true, sourceList: true)); segment.Clear(); } }
            for (var i = 0; i < count; i++)
            {
                var n = clause[i];
                if (n is Group g && IsSubquery(g) && Longer(g.Items, InlineLimit, indent, null, out _))
                {
                    FlushSegment();
                    var inner = new Writer();
                    FormatBody(g.Items, indent + Indent, inner);
                    Append(sb, "(");
                    sb.Append("\r\n").Append(inner);
                    if (g.Closed) sb.Append("\r\n").Append(' ', indent).Append(")"); // A text cut inside the subquery stays cut
                    multiLine = true;
                    continue;
                }
                segment.Add(n);
            }
            FlushSegment();
            if (condition != null)
            {
                // Column of ON: past the indent on the first line, as it stands on a later one (") AS s ON")
                var eol = sb.ToString().LastIndexOf('\n');
                var on = (eol < 0 ? indent + sb.Length : sb.Length - eol - 1) - 2;
                var lines = ConditionLines(condition, on + 3, on - 1);
                Append(sb, lines[0].Text);
                for (var k = 1; k < lines.Count; k++)
                {
                    var or = lines[k].Indent == on - 1 && lines[k].Text.StartsWith("OR ", StringComparison.Ordinal) ? 1 : 0; // OR right-aligned too
                    sb.Append("\r\n").Append(' ', lines[k].Indent + or).Append(lines[k].Text);
                }
            }
            return sb.ToString();
        }

        // Aligns the aliases of consecutive FROM / JOIN lines; the conditions continued under an ON move with it
        private static void AlignSources(List<string> lines)
        {
            int OnAt(string l) => TopLevelIndexOf(FirstLine(l), " ON ", caseAware: true);
            var before = lines.Select(OnAt).ToList();
            AlignOn(lines, " AS ");
            for (var k = 0; k < lines.Count; k++)
            {
                var shift = OnAt(lines[k]) - before[k];
                if (before[k] >= 0 && shift > 0) lines[k] = lines[k].Replace("\r\n", "\r\n" + new string(' ', shift));
            }
        }

        // WHERE / HAVING: the first condition on the header line, the rest laid out by ConditionLines one step in
        private static void ConditionClause(List<Node> clause, int indent, Writer w)
        {
            var header = Render(new List<Node> { clause[0] }, indent, false);
            var lines = ConditionLines(clause.Skip(1).ToList(), indent, indent + Indent);
            if (lines.Count == 0) { w.Line(indent, header); return; }
            w.Line(indent, header + " " + lines[0].Text);
            for (var k = 1; k < lines.Count; k++) w.Line(lines[k].Indent, lines[k].Text);
        }

        #endregion

        #region Conditions (WHERE / HAVING / ON)

        private struct ConditionLine
        {
            public int Indent;
            public string Text;
        }

        // Condition's lines: AND binds before OR, a group with AND / OR opens on its own line (its ORs too, unlike the
        // tooltip's predicates); the first line goes after the clause word, the rest at baseIndent
        private static List<ConditionLine> ConditionLines(List<Node> nodes, int firstIndent, int baseIndent)
        {
            var lines = new List<ConditionLine>();
            if (nodes.Count > 0) LayoutCondition(nodes, 0, "", firstIndent, baseIndent, lines);
            return lines;
        }

        private static void LayoutCondition(List<Node> nodes, int level, string prefix, int firstIndent, int baseIndent, List<ConditionLine> lines, bool group = false)
        {
            var ors = SplitConditions(nodes, "OR");
            if (ors.Count > 1 && group)
            {
                // In a parenthesised group: OR on a line of its own, the alternatives one step in
                for (var i = 0; i < ors.Count; i++)
                {
                    if (i > 0) lines.Add(new ConditionLine { Indent = baseIndent + level * Indent, Text = "OR" });
                    var ands = SplitConditions(ors[i], "AND");
                    ConditionAtom(ands[0], level + 1, "", firstIndent, baseIndent, lines);
                    for (var j = 1; j < ands.Count; j++) ConditionAtom(ands[j], level + 2, "AND ", firstIndent, baseIndent, lines);
                }
                return;
            }
            var step = ors.Count > 1 ? 1 : 0; // The AND terms of an OR alternative sit under its first term
            for (var i = 0; i < ors.Count; i++)
            {
                var ands = SplitConditions(ors[i], "AND");
                ConditionAtom(ands[0], level, i == 0 ? prefix : "OR ", firstIndent, baseIndent, lines);
                for (var j = 1; j < ands.Count; j++) ConditionAtom(ands[j], level + step, "AND ", firstIndent, baseIndent, lines);
            }
        }

        // One term: a group with AND / OR inside is laid out recursively, anything else is one line
        private static void ConditionAtom(List<Node> nodes, int level, string prefix, int firstIndent, int baseIndent, List<ConditionLine> lines)
        {
            var levelIndent = baseIndent + level * Indent;
            var lineIndent = lines.Count == 0 ? firstIndent : levelIndent;
            var not = nodes.Count == 2 && Is(nodes[0], "NOT") && nodes[1] is Group;
            var group = nodes.Count == 1 ? nodes[0] as Group : not ? (Group)nodes[1] : null;
            if (group != null && HasBoolean(group.Items))
            {
                lines.Add(new ConditionLine { Indent = lineIndent, Text = prefix + (not ? "NOT (" : "(") });
                LayoutCondition(group.Items, level + 1, "", firstIndent, baseIndent, lines, group: true);
                if (group.Closed) lines.Add(new ConditionLine { Indent = levelIndent, Text = ")" }); // A text cut inside the group stays cut
                return;
            }
            lines.Add(new ConditionLine { Indent = lineIndent, Text = prefix + Render(nodes, lineIndent, true) });
        }

        // True when a top-level AND / OR connects the nodes (not BETWEEN's AND, nor inside CASE ... END)
        private static bool HasBoolean(List<Node> nodes) => SplitConditions(nodes, "OR").Count > 1 || SplitConditions(nodes, "AND").Count > 1;

        #endregion

        #region Lists and column blocks

        // GROUP BY a / DECLARE @a T / SET a = 1: the first item after the header, the others under it comma first
        private static void ListAfterHeader(List<Node> clause, int headerWords, int indent, Writer w, bool definitions = false)
        {
            var header = Render(clause.Take(headerWords).ToList(), indent, false);
            var items = SplitCommas(clause.Skip(headerWords).ToList());
            if (items.Count == 0) { w.Line(indent, header); return; }
            ListUnderHeader(header, items, indent, w, definitions: definitions);
        }

        // Items after the header: definitions in columns (names, types, values), aliases by "=" or AS, or "=" aligned
        private static void ListUnderHeader(string header, List<List<Node>> items, int indent, Writer w, bool aliases = false, bool definitions = false)
        {
            var itemIndent = indent + header.Length + 1;
            var rendered = items.Select(it => Render(it, itemIndent, true)).ToList();
            if (definitions) AlignDefinitions(rendered);
            else if (aliases) AlignAliases(rendered, itemIndent);
            else AlignOn(rendered, " = ");
            w.Line(indent, header + " " + rendered[0]);
            for (var k = 1; k < rendered.Count; k++) w.Line(itemIndent - 2, ", " + rendered[k]);
        }

        // INSERT INTO name, then the column list as a column block
        private static void InsertClause(List<Node> clause, int indent, Writer w)
        {
            var i = FirstGroup(clause);
            w.Line(indent, Render(clause.Take(i).ToList(), indent, false));
            if (i < clause.Count) ColumnBlock((Group)clause[i], indent, w, definitions: false);
            if (i + 1 < clause.Count) w.Line(indent, Render(clause.Skip(i + 1).ToList(), indent, true)); // e.g. DEFAULT VALUES / OUTPUT
        }

        // CREATE TABLE name (col type, ...) as the same block, the types aligned
        private static void CreateClause(List<Node> clause, int indent, Writer w)
        {
            var i = FirstGroup(clause);
            var head = clause.Take(i).ToList();
            var isTable = head.Count > 1 && Is(head[1], "TABLE");
            if (!isTable || i >= clause.Count) { w.Line(indent, Render(clause, indent, true, indexTarget: head.Any(n => Is(n, "INDEX")))); return; }
            w.Line(indent, Render(head, indent, false));
            ColumnBlock((Group)clause[i], indent, w, definitions: true);
            if (i + 1 < clause.Count) w.Line(indent, Render(clause.Skip(i + 1).ToList(), indent, true));
        }

        // Column block: "(" at the statement, items one step in with the first shifted by two, ")" back at the statement
        private static void ColumnBlock(Group cols, int indent, Writer w, bool definitions)
        {
            var items = SplitCommas(cols.Items);
            w.Line(indent, "(");
            // The CREATE TABLE block (the aligned one) holds column definitions: "a int" is a name and its type
            var rendered = items.Select(it => Render(it, indent + Indent + 2, true, columnDefinitions: definitions)).ToList();
            if (definitions) AlignDefinitions(rendered);
            WriteItems(rendered, indent + Indent, w);
            if (cols.Closed) w.Line(indent, ")"); // Plans often carry the statement text cut short: no ")" is invented
        }

        // DECLARE @a INT, @b ... with names, types and values in columns; DECLARE @t TABLE (...) with its column block
        private static void DeclareClause(List<Node> clause, int indent, Writer w)
        {
            if (clause.Count >= 4 && Is(clause[2], "TABLE") && clause[3] is Group cols)
            {
                w.Line(indent, Render(clause.Take(3).ToList(), indent, false));
                ColumnBlock(cols, indent, w, definitions: true);
                if (clause.Count > 4) w.Line(indent, Render(clause.Skip(4).ToList(), indent, true));
                return;
            }
            ListAfterHeader(clause, 1, indent, w, definitions: true);
        }

        // MERGE's WHEN ... THEN on its line, the action one step in: UPDATE SET with its list, INSERT and VALUES a line each
        private static void MergeWhen(List<Node> clause, int indent, Writer w)
        {
            int then = -1, depth = 0;
            for (var k = 0; k < clause.Count && then < 0; k++)
            {
                if (Is(clause[k], "CASE")) depth++;
                else if (Is(clause[k], "END") && depth > 0) depth--;
                else if (depth == 0 && Is(clause[k], "THEN")) then = k;
            }
            if (then < 0 || then == clause.Count - 1) { w.Line(indent, Render(clause, indent, true)); return; }
            w.Line(indent, Render(clause.Take(then + 1).ToList(), indent, true));
            var action = clause.Skip(then + 1).ToList();
            var at = indent + Indent;
            if (action.Count > 2 && Is(action[0], "UPDATE") && Is(action[1], "SET")) { ListAfterHeader(action, 2, at, w); return; }
            var values = action.FindIndex(n => Is(n, "VALUES"));
            if (Is(action[0], "INSERT") && values > 0)
            {
                w.Line(at, Render(action.Take(values).ToList(), at, true));
                w.Line(at, Render(action.Skip(values).ToList(), at, true));
                return;
            }
            w.Line(at, Render(action, at, true));
        }

        // WITH a AS (...), b AS (...): every CTE body one step in, ")" back at the clause
        private static void CteClause(List<Node> clause, int indent, Writer w)
        {
            var lead = Is(clause[0], ";") ? ";" : ""; // ";WITH"
            var items = SplitCommas(clause.Skip(lead.Length + 1).ToList());
            if (items.Count == 0) { w.Line(indent, lead + "WITH"); return; } // The text ends right after WITH (cut short)
            for (var k = 0; k < items.Count; k++)
            {
                var item = items[k];
                var body = item.LastOrDefault() as Group;
                var headNodes = (body != null ? item.Take(item.Count - 1) : item).ToList();
                var head = headNodes.Count > 1 && headNodes[0] is Tok && headNodes[1] is Group
                    ? Render(headNodes.Take(1).ToList(), indent, false) + " " + Render(headNodes.Skip(1).ToList(), indent, false) // cte (a, b): a column list, not a call
                    : Render(headNodes, indent, false);
                var prefix = k == 0 ? lead + "WITH " : ", ";
                if (body == null || Is(item[0], "XMLNAMESPACES")) { w.Line(indent, prefix + (body == null ? head : Render(item, indent, false))); continue; }
                if (EndsWithLineBreak(head)) { w.Line(indent, prefix + head); w.Line(indent, "("); } // "x AS -- note": the "(" cannot follow the comment on its line
                else w.Line(indent, prefix + head + " (");
                FormatBody(body.Items, indent + Indent, w);
                if (body.Closed) w.Line(indent, ")");
            }
        }

        #endregion

        #region Splitting

        // A window's parts: PARTITION BY ..., ORDER BY ..., ROWS / RANGE ...
        private static List<List<Node>> WindowParts(List<Node> nodes)
        {
            var parts = new List<List<Node>>();
            var current = new List<Node>();
            foreach (var n in nodes)
            {
                if (current.Count > 0 && (Is(n, "PARTITION") || Is(n, "ORDER") || Is(n, "ROWS") || Is(n, "RANGE"))) { parts.Add(current); current = new List<Node>(); }
                current.Add(n);
            }
            if (current.Count > 0) parts.Add(current);
            return parts;
        }

        // The index of the first group, the count when there is none
        private static int FirstGroup(List<Node> nodes)
        {
            var i = nodes.FindIndex(n => n is Group);
            return i < 0 ? nodes.Count : i;
        }

        private static List<List<Node>> SplitCommas(List<Node> nodes)
        {
            var items = new List<List<Node>>();
            var current = new List<Node>();
            foreach (var n in nodes)
            {
                if (Is(n, ",")) { items.Add(current); current = new List<Node>(); continue; }
                current.Add(n);
            }
            if (current.Count > 0 || items.Count > 0) items.Add(current); // A trailing "," (text cut short) keeps its empty item: the comma is written, nothing is lost
            return items;
        }

        // Terms around top-level AND or OR (not BETWEEN's AND, nor inside CASE ... END); a leading connector (text cut short) gives an empty first term
        private static List<List<Node>> SplitConditions(List<Node> nodes, string connector)
        {
            var parts = new List<List<Node>>();
            var current = new List<Node>();
            var betweenPending = false;
            var caseDepth = 0;
            foreach (var n in nodes)
            {
                if (Is(n, "CASE")) caseDepth++;
                else if (Is(n, "END") && caseDepth > 0) caseDepth--;
                if (caseDepth == 0 && Is(n, "BETWEEN")) betweenPending = true;
                if (caseDepth == 0 && Is(n, "AND") && betweenPending) { betweenPending = false; current.Add(n); continue; }
                if (caseDepth == 0 && Is(n, connector))
                {
                    parts.Add(current);
                    current = new List<Node>();
                    continue;
                }
                current.Add(n);
            }
            parts.Add(current);
            return parts;
        }

        #endregion

        #region Expressions

        // Renders nodes inline with the case and spacing rules; with expand a long subquery, CASE or window takes
        // further lines. The flags name the context: column definitions, a FROM / JOIN list, a CREATE INDEX
        private static string Render(List<Node> nodes, int lineIndent, bool expand, Node owner = null, bool columnDefinitions = false, bool sourceList = false, bool indexTarget = false)
        {
            var sb = new StringBuilder();
            var glue = false; // After a unary sign: "-7", not "- 7"
            for (var i = 0; i < nodes.Count; i++)
            {
                var n = nodes[i];
                if (glue)
                {
                    glue = false;
                    if (n is Tok gt && !gt.IsComment) { sb.Append(gt.Text); continue; }
                }
                if (n is Group g)
                {
                    var subquery = IsSubquery(g);
                    var close = g.Closed ? ")" : ""; // An unclosed "(" in the source stays unclosed
                    var before = i > 0 ? nodes[i - 1] : null; // The word before "(" decides the case of the first item (CONVERT(datetime, ...)); TABLE ( opens column definitions
                    string inner = null;
                    var expandSubquery = subquery && expand && Longer(g.Items, InlineLimit, lineIndent, before, out inner);
                    if (expandSubquery)
                    {
                        var body = new Writer();
                        FormatBody(g.Items, lineIndent + 2 * Indent, body);
                        Append(sb, "(");
                        sb.Append("\r\n").Append(body);
                        if (g.Closed) sb.Append("\r\n").Append(' ', lineIndent + Indent).Append(")");
                        continue;
                    }
                    // Long window: PARTITION BY, ORDER BY and the frame a line each, one step in, ")" back at the line
                    if (expand && Is(before, "OVER") && Longer(g.Items, WindowLimit - 2, lineIndent, before, out inner))
                    {
                        Append(sb, "(");
                        foreach (var part in WindowParts(g.Items))
                            sb.Append("\r\n").Append(' ', lineIndent + Indent).Append(Render(part, lineIndent + Indent, true).TrimEnd());
                        if (g.Closed) sb.Append("\r\n").Append(' ', lineIndent).Append(")");
                        continue;
                    }
                    if (indexTarget && i >= 2 && Is(nodes[i - 2], "ON")) sb.Append(' '); // CREATE INDEX ... ON #t (a): columns, not a call
                    Append(sb, "(" + (inner ?? Render(g.Items, lineIndent, false, before, Is(before, "TABLE"))) + close);
                    continue;
                }
                var t = (Tok)n;
                if (Is(t, "CASE") && expand)
                {
                    var end = MatchingEnd(nodes, i);
                    if (end > i && Longer(nodes.GetRange(i, end - i + 1), InlineLimit, lineIndent, null, out _))
                    {
                        Append(sb, ExpandCase(nodes.GetRange(i + 1, end - i - 1), lineIndent));
                        i = end;
                        continue;
                    }
                }
                var text = t.Text;
                var next = i + 1 < nodes.Count ? nodes[i + 1] : null;
                var prevNode = i > 0 ? nodes[i - 1] : owner;
                var afterColumnName = columnDefinitions && i >= 1 && (i == 1 || Is(nodes[i - 2], ",")); // The second word of a definition
                if (!t.IsComment) text = Cased(text, prevNode, next, afterColumnName, allowTypes: !sourceList);
                if ((text == "-" || text == "+") && next is Tok && !(i > 0 && IsOperand(nodes[i - 1])))
                {
                    Append(sb, text); // Unary: the sign hugs its number
                    glue = true;
                    continue;
                }
                Append(sb, text);
                // A line comment always ends its line: what the caller appends must not land inside it. A break nothing follows is trimmed by Writer.Line
                if (t.IsLineComment) sb.Append("\r\n").Append(' ', lineIndent);
            }
            return sb.ToString();
        }

        // True when the rendered piece ends with a line comment's break: whatever comes next starts a new line
        private static bool EndsWithLineBreak(string rendered) => rendered.TrimEnd(' ').EndsWith("\n", StringComparison.Ordinal);

        private static string ExpandCase(List<Node> body, int lineIndent)
        {
            var sb = new StringBuilder("CASE");
            var line = new List<Node>();
            var depth = 0;
            void Flush() { if (line.Count > 0) { sb.Append("\r\n").Append(' ', lineIndent + Indent).Append(Render(line, lineIndent + Indent, true).TrimEnd()); line.Clear(); } } // A WHEN line ending in a comment: no blank line before the next
            foreach (var n in body)
            {
                if (Is(n, "CASE")) depth++;
                else if (Is(n, "END")) depth--;
                if (depth == 0 && (Is(n, "WHEN") || Is(n, "ELSE"))) Flush();
                line.Add(n);
            }
            Flush();
            sb.Append("\r\n").Append(' ', lineIndent).Append("END");
            return sb.ToString();
        }

        // A group that holds a query: (SELECT ...), (WITH ...)
        private static bool IsSubquery(Group g) => g.Items.Count > 0 && (Is(g.Items[0], "SELECT") || Is(g.Items[0], "WITH"));

        // True when the nodes inline exceed the limit; tokens already longer skip the render, else it is kept in inline
        private static bool Longer(List<Node> nodes, int limit, int lineIndent, Node owner, out string inline)
        {
            inline = null;
            if (TextLength(nodes) > limit) return true;
            inline = Render(nodes, lineIndent, false, owner);
            return inline.Length > limit;
        }

        // The characters of the tokens, parentheses counted: a lower bound of any rendering of them
        private static int TextLength(List<Node> nodes)
        {
            var total = 0;
            foreach (var n in nodes) total += n is Group g ? 1 + TextLength(g.Items) + (g.Closed ? 1 : 0) : ((Tok)n).Text.Length;
            return total;
        }

        private static int MatchingEnd(List<Node> nodes, int caseIndex)
        {
            var depth = 0;
            for (var i = caseIndex; i < nodes.Count; i++)
            {
                if (Is(nodes[i], "CASE")) depth++;
                else if (Is(nodes[i], "END")) { depth--; if (depth == 0) return i; }
            }
            return -1;
        }

        // Appends a rendered piece with the spacing rules: nothing before "," and ")", nothing after "(", "a." hugs "b"
        private static void Append(StringBuilder sb, string piece)
        {
            if (piece.Length == 0) return;
            if (sb.Length > 0)
            {
                var last = sb[sb.Length - 1];
                var noSpace = last == '(' || last == '.' || last == ' ' || last == '\n'
                              || piece[0] == ',' || piece[0] == ')' || piece[0] == '.' || piece[0] == ';'
                              || (piece[0] == '(' && !EndsWithSpaceBeforeParenWord(sb));
                if (!noSpace) sb.Append(' ');
            }
            sb.Append(piece);
        }

        // True when the text ends with a word after which "(" takes a space; false after a function name or a type
        private static bool EndsWithSpaceBeforeParenWord(StringBuilder sb)
        {
            var end = sb.Length;
            var start = end;
            while (start > 0 && !char.IsWhiteSpace(sb[start - 1]) && sb[start - 1] != '(' && sb[start - 1] != ',') start--;
            var word = sb.ToString(start, end - start);
            if (word.Length == 0) return true;
            if (word.EndsWith(")", StringComparison.Ordinal) || word.EndsWith("]", StringComparison.Ordinal)) return true; // "... ) ("  or "[name] (" are not calls
            return SpaceBeforeParen.Contains(word);
        }

        private static bool IsBareName(string t) => t.Length > 0 && (char.IsLetter(t[0]) || t[0] == '_') && t.IndexOf('.') < 0 && t.IndexOf('[') < 0;

        // Case of a bare word: reserved words upper, built-in functions before "(", type names in a type position,
        // contextual words only where neighbours make them syntax (a column named row keeps its case)
        private static string Cased(string text, Node prev, Node next, bool afterColumnName = false, bool allowTypes = true)
        {
            if (!IsBareName(text)) return text;
            if (Keywords.Contains(text)) return text.ToUpperInvariant();
            if (next is Group && Functions.Contains(text)) return text.ToUpperInvariant();
            if (allowTypes && TypeNames.Contains(text) && (IsTypePosition(prev, next) || afterColumnName && IsBareName(Word(prev) ?? ""))) return text.ToUpperInvariant();
            if (ContextualKeywords.Contains(text) && IsSyntaxPosition(text, prev, next)) return text.ToUpperInvariant();
            return text;
        }

        private static bool IsTypePosition(Node prev, Node next)
        {
            if (next is Group) return true; // NVARCHAR(256)
            var p = Word(prev);
            if (p == null) return false;
            if (p.StartsWith("@", StringComparison.Ordinal) || p.StartsWith("[", StringComparison.Ordinal)) return true; // DECLARE @x INT, ([col] INT)
            return p.Equals("AS", StringComparison.OrdinalIgnoreCase) || p.Equals("TABLE", StringComparison.OrdinalIgnoreCase) // CAST(x AS INT), DECLARE @t TABLE
                   || p.Equals("CONVERT", StringComparison.OrdinalIgnoreCase) || p.Equals("TRY_CONVERT", StringComparison.OrdinalIgnoreCase); // CONVERT(DATETIME, x): the word before the "("
        }

        private static bool IsSyntaxPosition(string word, Node prev, Node next)
        {
            string p = Word(prev)?.ToUpperInvariant() ?? "", n = Word(next)?.ToUpperInvariant() ?? "";
            switch (word.ToUpperInvariant())
            {
                case "ROWS": case "ROW": return p == "UNBOUNDED" || p == "CURRENT" || n == "ONLY" || n == "FETCH" || n == "BETWEEN" || n == "UNBOUNDED" || p == "OFFSET" || char.IsDigit(p.Length > 0 ? p[0] : 'x');
                case "RANGE": case "UNBOUNDED": case "PRECEDING": case "FOLLOWING": return p == "ROWS" || p == "RANGE" || p == "UNBOUNDED" || n == "PRECEDING" || n == "FOLLOWING" || p == "AND" || n == "BETWEEN";
                case "CURRENT": return n == "ROW";
                case "ONLY": return p == "ROWS" || p == "ROW";
                case "NEXT": case "FIRST": return p == "FETCH";
                case "TIES": case "ROLLUP": case "CUBE": return p == "WITH";
                case "MATCHED": case "TARGET": case "SOURCE": return p == "WHEN" || p == "NOT" || p == "BY";
                case "USING": return true;
                case "WITHIN": return n == "GROUP";
                case "GROUP": return p == "WITHIN";
                case "OPEN": case "CLOSE": return prev == null; // A statement of its own (OPEN cur); elsewhere a name
                case "NOLOCK": case "READUNCOMMITTED": case "FORCESEEK": case "RECOMPILE": case "MAXDOP": case "OPTIMIZE": case "UNKNOWN": return true;
                case "KEY": return p == "PRIMARY" || p == "FOREIGN" || p == "UNIQUE";
                case "LEVEL": return p == "ISOLATION";
                case "ISOLATION": return p == "TRAN" || p == "TRANSACTION";
                case "READ": return p == "LEVEL" || n == "UNCOMMITTED" || n == "COMMITTED";
                case "UNCOMMITTED": case "COMMITTED": return p == "READ";
                case "NOCOUNT": case "ARITHABORT": case "STATISTICS": return p == "SET";
                case "IO": return p == "STATISTICS";
                case "OFF": return p == "NOCOUNT" || p == "ARITHABORT" || p == "IO" || p == "TIME" || p == "XML" || p == "PROFILE";
                case "TIME": return p == "STATISTICS" || p == "IO" || p == ",";
                case "CHECK": return p == "WITH" || p == "CONSTRAINT" || next is Group; // WITH CHECK, CONSTRAINT ck CHECK (...), CHECK (a > 0)
                case "MAX": case "MIN": return next is Group || TypeNames.Contains(p); // MAX(x) (a call), NVARCHAR(MAX): the type is the word before the "("
                case "INCLUDE": return next is Group; // CREATE INDEX ... INCLUDE (a, b)
                default: return false;
            }
        }

        // A node a binary operator can follow: a value, a name, a closing group; not a keyword, an operator or a comma
        private static bool IsOperand(Node n)
        {
            if (n is Group) return true;
            var t = Word(n);
            if (string.IsNullOrEmpty(t)) return false;
            if (Keywords.Contains(t)) return false;
            var c = t[0];
            return char.IsLetterOrDigit(c) || c == '_' || c == '@' || c == '#' || c == '[' || c == '\'' || c == '"' || c == ']' || c == ')';
        }

        #endregion

        #region Alignment

        // Definitions in columns: names, types, then what follows them (NULL, = value); a constraint stays as it is
        private static void AlignDefinitions(List<string> lines)
        {
            var cols = lines.Select(l =>
            {
                var first = FirstLine(l);
                if (ConstraintWords.Contains(first.Split(' ')[0])) return (Name: -1, Type: -1, Tail: false);
                var name = TopLevelIndexOf(first, " ", caseAware: false);
                if (name <= 0) return (Name: -1, Type: -1, Tail: false);
                var type = TopLevelIndexOf(first.Substring(name + 1), " ", caseAware: false);
                return (Name: name, Type: type < 0 ? first.Length - name - 1 : type, Tail: type >= 0);
            }).ToList();
            if (cols.Count(c => c.Name > 0) < 2) return;
            var nameWidth = cols.Max(c => c.Name);
            var typeWidth = cols.Max(c => c.Type);
            for (var k = 0; k < lines.Count; k++)
            {
                var c = cols[k];
                if (c.Name <= 0) continue;
                var l = lines[k];
                var typed = l.Substring(0, c.Name).PadRight(nameWidth) + " " + l.Substring(c.Name + 1, c.Type);
                lines[k] = c.Tail ? typed.PadRight(nameWidth + 1 + typeWidth) + l.Substring(c.Name + 1 + c.Type) : typed + l.Substring(c.Name + 1 + c.Type);
            }
        }

        // SELECT list's "=" aligned, else its AS, on an item's last line: an alias after an expanded CASE lines up too
        private static void AlignAliases(List<string> items, int itemIndent)
        {
            if (AlignOn(items, " = ")) return;
            var at = items.Select(r =>
            {
                var start = r.LastIndexOf("\r\n", StringComparison.Ordinal);
                var p = TopLevelIndexOf(r.Substring(start < 0 ? 0 : start + 2), " AS ", caseAware: true, last: true);
                return (Start: start < 0 ? 0 : start + 2, Pos: p, Col: p < 0 ? -1 : start < 0 ? itemIndent + p : p);
            }).ToList();
            if (at.Count(a => a.Pos >= 0) < 2) return;
            var width = at.Max(a => a.Col);
            for (var k = 0; k < items.Count; k++)
                if (at[k].Pos >= 0 && at[k].Col < width) items[k] = items[k].Insert(at[k].Start + at[k].Pos, new string(' ', width - at[k].Col));
        }

        // Pads the text before the first top-level marker into one column, lines without it stay; false, changing nothing, when fewer than two have it
        private static bool AlignOn(List<string> lines, string marker)
        {
            var pos = lines.Select(l => TopLevelIndexOf(FirstLine(l), marker, caseAware: true)).ToList();
            if (pos.Count(p => p > 0) < 2) return false;
            var width = pos.Max();
            for (var k = 0; k < lines.Count; k++)
                if (pos[k] > 0 && pos[k] < width) lines[k] = lines[k].Substring(0, pos[k]) + new string(' ', width - pos[k]) + lines[k].Substring(pos[k]);
            return true;
        }

        // First marker outside parentheses, brackets and quotes (caseAware: and CASE ... END); last: the last one at
        // the depth the line ends at (") AS x"). -1 when none or something is left open
        private static int TopLevelIndexOf(string line, string marker, bool caseAware, bool last = false)
        {
            var depth = 0;
            List<(int At, int Depth)> hits = null;
            for (var i = 0; i < line.Length; i++)
            {
                var c = line[i];
                if (c == '(') depth++;
                else if (c == ')') depth--;
                else if (c == '[') { var e = line.IndexOf(']', i + 1); if (e < 0) return -1; i = e; }
                else if (c == '\'') { var e = line.IndexOf('\'', i + 1); if (e < 0) return -1; i = e; }
                else if (caseAware && IsWordAt(line, i, "CASE")) { depth++; i += 3; }
                else if (caseAware && IsWordAt(line, i, "END")) { depth--; i += 2; }
                else if ((last || depth == 0) && string.Compare(line, i, marker, 0, marker.Length, StringComparison.OrdinalIgnoreCase) == 0)
                {
                    if (!last) return i;
                    (hits ?? (hits = new List<(int At, int Depth)>())).Add((i, depth));
                }
            }
            if (hits == null) return -1;
            var hit = hits.LastOrDefault(h => h.Depth == depth);
            return hit.At > 0 ? hit.At : -1;
        }

        private static string FirstLine(string text)
        {
            var eol = text.IndexOf("\r\n", StringComparison.Ordinal);
            return eol < 0 ? text : text.Substring(0, eol);
        }

        private static bool IsWordAt(string line, int i, string word)
        {
            if (i + word.Length > line.Length || string.Compare(line, i, word, 0, word.Length, StringComparison.OrdinalIgnoreCase) != 0) return false;
            var before = i == 0 ? ' ' : line[i - 1];
            var after = i + word.Length < line.Length ? line[i + word.Length] : ' ';
            return !(char.IsLetterOrDigit(before) || before == '_' || before == '@' || before == '#' || before == '[' || before == '.') && !(char.IsLetterOrDigit(after) || after == '_' || after == ']');
        }

        #endregion

        #region Tokens

        // Tokens without whitespace, a qualified name as one (s.[plan_id], dbo.Table, db..table, "t." before "*")
        private static List<string> Tokenize(string sql)
        {
            var list = new List<string>();
            var pos = 0;
            var nameStart = -1; // Start of the qualified name being glued, -1 when none
            var nameEnd = -1;
            while (SqlLexer.Next(sql, ref pos, out var start, out var length, out var kind))
            {
                if (kind == LexKind.Whitespace) { if (nameStart >= 0) { list.Add(sql.Substring(nameStart, nameEnd - nameStart)); nameStart = -1; } continue; }
                var isName = kind == LexKind.Word || kind == LexKind.Bracketed || kind == LexKind.QuotedIdentifier;
                if (nameStart >= 0)
                {
                    // Touching the name: a "." or another name or number extends it (the "5" of t.5 is not a literal)
                    var touches = start == nameEnd && (isName || kind == LexKind.Number || (kind == LexKind.Operator && length == 1 && sql[start] == '.'));
                    if (touches) { nameEnd = start + length; continue; }
                    list.Add(sql.Substring(nameStart, nameEnd - nameStart));
                    nameStart = -1;
                }
                if (isName) { nameStart = start; nameEnd = start + length; continue; }
                list.Add(sql.Substring(start, length));
            }
            if (nameStart >= 0) list.Add(sql.Substring(nameStart, nameEnd - nameStart));
            return list;
        }

        #endregion
    }
}
