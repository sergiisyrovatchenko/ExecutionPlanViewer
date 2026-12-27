using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using ExecutionPlan.Core.Text;

namespace ExecutionPlan.Core.Analysis
{
    // What a TextAnchor points at
    public enum AnchorKind
    {
        // A table reference in FROM / JOIN / APPLY / INTO / UPDATE: "dbo.tblQAEvents AS market"
        TableReference,
        // One condition of a WHERE / ON / HAVING clause: "market.TopLevelEventID = CONVERT(...)"
        Condition,
        // A whole clause: ORDER BY ... / GROUP BY ....
        Clause,
        // A TOP expression: "TOP (1000)"
        TopExpression,
        // Column a lookup fetches: "market.IsOpen", or "IsOpen" without an alias; the "*" of SELECT * when not spelled out
        Column,
        // Operator's index in a table hint: WITH (INDEX(IX_Name)), INDEX = IX_Name, FORCESEEK (IX_Name (...))
        IndexHint
    }

    // A range of the statement text an operator corresponds to
    public sealed class TextAnchor
    {
        // Character offset in the text that was searched
        public int Start { get; internal set; }
        public int Length { get; internal set; }
        public AnchorKind Kind { get; internal set; }
        // True when the alias or every column matched; false for a weaker match (a bare column, a table without its alias)
        public bool Exact { get; internal set; }
        public override string ToString() => Kind + (Exact ? "" : "?") + " @" + Start + "+" + Length;
    }

    // Where an operator shows in the text of its statement. Showplan has no text positions, so what the operator says
    // is matched against the tokens: its object against table references, predicate and join columns against WHERE / ON
    // / HAVING, sort and group columns against ORDER BY / GROUP BY, TOP against TOP
    // Heuristic: TextAnchor.Exact when the alias or every column matched, else a plausible guess; nothing for operators
    // with nothing textual (Parallelism, spools, Constant Scan)
    // With many operators over one text keep a QueryText
    public static class QueryTextAnchor
    {
        // Anchors of op in text (any text of the statement, as written or formatted; comments are skipped)
        public static IReadOnlyList<TextAnchor> Find(PlanOperator op, string text) => new QueryText(text).Find(op);
    }

    // A statement text prepared for the search (tokens with paren depth, clauses, qualified names) once, so Find for
    // every operator does not scan the text again
    public sealed class QueryText
    {
        #region The text and its anchors

        private readonly List<Token> _tokens;
        private readonly List<Clause> _clauses;
        private readonly List<NamePath> _paths; // Every qualified name of the text, in text order
        private readonly int[] _clauseOf; // Per token, the index of the innermost clause that contains it; -1 outside every clause

        // Any text of the statement: as written or formatted; comments are skipped. Null or empty anchors nothing
        public QueryText(string text)
        {
            _tokens = Tokenize(text ?? "");
            _clauses = Clauses(_tokens);
            _paths = Paths(_tokens, 0, _tokens.Count - 1);
            _clauseOf = new int[_tokens.Count];
            for (var i = 0; i < _clauseOf.Length; i++) _clauseOf[i] = -1;
            for (var c = 0; c < _clauses.Count; c++)
                for (var i = _clauses[c].First; i <= _clauses[c].Last; i++)
                    if (_clauseOf[i] < 0 || _clauses[_clauseOf[i]].Depth < _clauses[c].Depth) _clauseOf[i] = c; // A clause inside parentheses is inside the clause around them
        }

        // The anchors of op in the text, in text order. Empty when nothing anchors
        public IReadOnlyList<TextAnchor> Find(PlanOperator op)
        {
            var result = new List<TextAnchor>();
            if (op == null || _tokens.Count == 0) return result;

            if (op.Object != null && !string.IsNullOrEmpty(op.Object.Table)) result.AddRange(TableReferences(op.Object));
            if (op.Lookup && op.OutputList.Count > 0) result.AddRange(Columns(op.OutputList, op.Object)); // What the lookup is there for: the columns the index did not have
            if (!string.IsNullOrEmpty(op.Object?.Index)) result.AddRange(IndexHints(op.Object));

            var predicateRefs = ColumnRefs(op.Predicate).Concat(ColumnRefs(op.Residual)).Concat(ColumnRefs(op.ProbeResidual)).Concat(op.SeekPredicateLines.SelectMany(ColumnRefs)).ToList();
            var joinRefs = op.HashKeysBuild.Concat(op.HashKeysProbe).Concat(op.OuterReferences).SelectMany(ColumnRefs).ToList();
            var conditionRefs = Distinct(WithAlias(predicateRefs.Concat(joinRefs), op.Object));
            if (conditionRefs.Count > 0) result.AddRange(Conditions(conditionRefs));

            if (op.OrderBy.Count > 0) AddClause(result, "order", Distinct(op.OrderBy.SelectMany(ColumnRefs)));
            if (op.GroupBy.Count > 0) AddClause(result, "group", Distinct(op.GroupBy.SelectMany(ColumnRefs)));
            else if (op.LogicalOp == "Aggregate" && op.HashKeysBuild.Count > 0) AddClause(result, "group", Distinct(op.HashKeysBuild.SelectMany(ColumnRefs))); // Hash Match (Aggregate): the group columns are the build keys
            if (!string.IsNullOrEmpty(op.TopExpression)) result.AddRange(Tops(op.TopExpression));

            return result.OrderBy(a => a.Start).ToList();
        }

        #endregion

        #region Tokens

        private sealed class Token
        {
            public int Start, Length, Depth;
            public string Text, Norm; // Norm: the bare name in lower case for names, the text itself otherwise
            public bool IsName;
            // True when the token is the name word (lower case), or that piece of punctuation
            public bool Is(string word) => Norm == word;
        }

        // Tokens without comments and whitespace, names normalized. "(" keeps the outer depth; the tokens inside and
        // ")" carry the inner one
        private static List<Token> Tokenize(string text)
        {
            var list = new List<Token>();
            var depth = 0;
            SqlSyntax.ScanSql(text, (start, length, kind) =>
            {
                if (kind == TokenKind.Comment || char.IsWhiteSpace(text[start])) return;
                var t = text.Substring(start, length);
                var tok = new Token { Start = start, Length = length, Text = t, Depth = depth };
                if (kind == TokenKind.Identifier) { tok.Norm = Normalize(t); tok.IsName = true; }
                else if (kind == TokenKind.Variable || (kind != TokenKind.String && kind != TokenKind.Number && kind != TokenKind.Operator && SqlText.IsWordStart(t[0]))) { tok.Norm = t.ToLowerInvariant(); tok.IsName = true; }
                else tok.Norm = t; // Literals, numbers and punctuation: part of the ranges, never a name
                list.Add(tok);
                if (t == "(") depth++;
                else if (t == ")") depth = Math.Max(0, depth - 1);
            });
            return list;
        }

        // Name as the plan or the text spells it, comparable: no brackets or quotes ([a]]b] is a]b), trimmed, lower case
        private static string Normalize(string name) => name == null ? null : SqlText.Unquote(name.Trim()).Trim().ToLowerInvariant();

        // A qualified name in the text: the token indexes of its parts (name . name . name)
        private sealed class NamePath
        {
            public int First, Last; // Token indexes
            public List<string> Parts = new List<string>();
        }

        private static List<NamePath> Paths(List<Token> tokens, int from, int to)
        {
            var paths = new List<NamePath>();
            for (var i = from; i <= to; i++)
            {
                if (!tokens[i].IsName) continue;
                var p = new NamePath { First = i, Last = i };
                p.Parts.Add(tokens[i].Norm);
                while (p.Last + 2 <= to && tokens[p.Last + 1].Text == "." && tokens[p.Last + 2].IsName)
                {
                    p.Last += 2;
                    p.Parts.Add(tokens[p.Last].Norm);
                }
                paths.Add(p);
                i = p.Last;
            }
            return paths;
        }

        // Precomputed paths within tokens[from..to] (they are in text order: a binary search finds the first)
        private IEnumerable<NamePath> PathsIn(int from, int to)
        {
            int lo = 0, hi = _paths.Count;
            while (lo < hi)
            {
                var mid = (lo + hi) / 2;
                if (_paths[mid].First < from) lo = mid + 1; else hi = mid;
            }
            for (var i = lo; i < _paths.Count && _paths[i].First <= to; i++)
                if (_paths[i].Last <= to) yield return _paths[i];
        }

        private TextAnchor Anchor(int first, int last, AnchorKind kind, bool exact) => new TextAnchor
        {
            Start = _tokens[first].Start,
            Length = _tokens[last].Start + _tokens[last].Length - _tokens[first].Start,
            Kind = kind,
            Exact = exact
        };

        #endregion

        #region Table references

        // Words a table reference follows: clause words that introduce sources and targets, and the "," of a FROM list
        private static readonly HashSet<string> BeforeTable = new HashSet<string>(StringComparer.Ordinal) { "from", "join", "apply", "into", "update", "delete", "merge", "using", "," };

        private IEnumerable<TextAnchor> TableReferences(PlanObject obj)
        {
            var table = Normalize(obj.Table);
            var alias = Normalize(obj.Alias);
            var exact = new List<TextAnchor>();
            var likely = new List<TextAnchor>();
            foreach (var p in _paths)
            {
                if (p.Parts[p.Parts.Count - 1] != table || !IsSourcePosition(p)) continue;
                // Alias after the name: "t AS a" or "t a"; a reserved or clause word there (MERGE dbo.T USING ...) is not one
                var next = p.Last + 1;
                if (next < _tokens.Count && _tokens[next].Is("as")) next++;
                var aliasTok = next < _tokens.Count && _tokens[next].IsName && !SqlVocabulary.ReservedWords.Contains(_tokens[next].Norm) && !NotAnAlias.Contains(_tokens[next].Norm) ? next : -1;
                if (alias != null && aliasTok >= 0 && _tokens[aliasTok].Norm == alias)
                    exact.Add(Anchor(p.First, aliasTok, AnchorKind.TableReference, true));
                else if (alias == null || aliasTok < 0)
                {
                    // No alias to compare: a reference is one that follows FROM / JOIN / ... or is schema-qualified
                    var before = p.First > 0 ? _tokens[p.First - 1] : null;
                    if (p.Parts.Count > 1 || (before != null && BeforeTable.Contains(before.Norm)))
                        likely.Add(Anchor(p.First, aliasTok >= 0 ? aliasTok : p.Last, AnchorKind.TableReference, alias == null && p.Parts.Count > 1));
                }
            }
            return exact.Count > 0 ? exact : likely;
        }

        // Where a table can be referenced: FROM / JOIN / APPLY, the head of a statement before its first clause (INSERT
        // INTO t, UPDATE t, MERGE t USING s), or right after INTO / UPDATE anywhere (SELECT ... INTO #t)
        // A qualified name in a SELECT list or a condition is a column (o.Status)
        private bool IsSourcePosition(NamePath p)
        {
            var c = _clauseOf[p.First];
            if (c < 0) return true;
            var kind = _clauses[c].Kind;
            if (kind == "from" || kind == "join" || kind == "apply") return true;
            var before = p.First > 0 ? _tokens[p.First - 1] : null;
            return before != null && before.IsName && BeforeTable.Contains(before.Norm);
        }

        #endregion

        #region Index hints

        // The operator's index in a hint: INDEX(name[, name]), INDEX = name, FORCESEEK (name (columns)); a number names
        // nothing. Exact when its table or alias stands shortly before, else plausible (index names repeat across tables)
        private IEnumerable<TextAnchor> IndexHints(PlanObject obj)
        {
            var index = Normalize(obj.Index);
            var table = Normalize(obj.Table);
            var alias = Normalize(obj.Alias);
            var found = new List<TextAnchor>();
            for (var i = 0; i + 1 < _tokens.Count; i++)
            {
                if (!_tokens[i].IsName || !(_tokens[i].Is("index") || _tokens[i].Is("forceseek"))) continue;
                var candidates = new List<int>();
                if (_tokens[i + 1].Text == "=" && i + 2 < _tokens.Count) candidates.Add(i + 2);
                else if (_tokens[i + 1].Text == "(")
                {
                    var inner = _tokens[i + 1].Depth + 1; // The "(" keeps the outer depth; its content and its ")" are one deeper
                    for (var j = i + 2; j < _tokens.Count && !(_tokens[j].Text == ")" && _tokens[j].Depth == inner); j++)
                        if (_tokens[j].Depth == inner) candidates.Add(j); // The names right inside; FORCESEEK (name (columns)) has its columns one deeper
                }
                foreach (var c in candidates)
                {
                    if (!_tokens[c].IsName || _tokens[c].Norm != index) continue;
                    var owned = false;
                    // 12 tokens back: a qualified name, its alias and WITH (
                    for (var k = Math.Max(0, i - 12); k < i && !owned; k++) owned = _tokens[k].IsName && (_tokens[k].Norm == table || (alias != null && _tokens[k].Norm == alias));
                    found.Add(Anchor(c, c, AnchorKind.IndexHint, owned));
                }
            }
            return found;
        }

        #endregion

        #region Columns fetched by a lookup

        // Every place the text names a column of outputList: qualified by the alias or the table (exact) or bare
        // (plausible, also for a column the text never qualifies). An output alias (COUNT(*) AS Location) is not the column
        // None spelled out: the "*" of SELECT * (or alias.*) stands for them
        private IEnumerable<TextAnchor> Columns(IReadOnlyList<string> outputList, PlanObject obj)
        {
            var table = Normalize(obj?.Table);
            var alias = Normalize(obj?.Alias);
            var qualifier = alias ?? table;
            var columns = new HashSet<string>(StringComparer.Ordinal);
            foreach (var o in outputList)
            {
                var dot = o.LastIndexOf('.');
                var c = Normalize(dot < 0 ? o : o.Substring(dot + 1));
                if (c.Length == 0 || SqlVocabulary.IsOptimizerName(c)) continue;
                columns.Add(c);
            }
            var found = new List<TextAnchor>();
            if (columns.Count == 0) return found;
            var bare = new List<KeyValuePair<string, TextAnchor>>();
            var qualifiedColumns = new HashSet<string>(StringComparer.Ordinal);
            foreach (var p in _paths)
            {
                var n = p.Parts.Count;
                var col = p.Parts[n - 1];
                if (!columns.Contains(col)) continue;
                var next = p.Last + 1;
                if (next < _tokens.Count && _tokens[next].Text == "(") continue; // A function, not a column
                if (n >= 2)
                {
                    if (qualifier != null && p.Parts[n - 2] == qualifier) { found.Add(Anchor(p.First, p.Last, AnchorKind.Column, true)); qualifiedColumns.Add(col); }
                }
                else if (!SqlVocabulary.ReservedWords.Contains(col) && !SqlVocabulary.TypeNames.Contains(col) && !IsOutputAlias(p))
                    bare.Add(new KeyValuePair<string, TextAnchor>(col, Anchor(p.First, p.Last, AnchorKind.Column, false)));
            }
            // A bare name counts when the table has no alias, or when the text never qualifies that column
            foreach (var b in bare)
                if (alias == null || !qualifiedColumns.Contains(b.Key)) found.Add(b.Value);
            if (found.Count > 0) return found;
            for (var i = 1; i < _tokens.Count; i++)
            {
                if (_tokens[i].Text != "*") continue;
                var prev = _tokens[i - 1];
                if (prev.Is("select") || prev.Is("distinct") || prev.Text == ",") found.Add(Anchor(i, i, AnchorKind.Column, false));
                else if (prev.Text == "." && i >= 2 && qualifier != null && _tokens[i - 2].Norm == qualifier) found.Add(Anchor(i - 2, i, AnchorKind.Column, true));
            }
            return found;
        }

        // True when the bare name is the alias of a select-list item: "expr AS name", or "name = expr" opening the item
        private bool IsOutputAlias(NamePath p)
        {
            var before = p.First > 0 ? _tokens[p.First - 1] : null;
            if (before != null && before.Is("as")) return true;
            var after = p.Last + 1 < _tokens.Count ? _tokens[p.Last + 1] : null;
            return after != null && after.Text == "=" && before != null && (before.Text == "," || before.Is("select") || before.Is("distinct"));
        }

        #endregion

        #region Column references of the operator

        private sealed class ColumnRef
        {
            public string Qualifier, Column; // Alias when the plan gives one, else the table; both lower case, unbracketed
            public override string ToString() => Qualifier + "." + Column;
        }

        // [db].[schema].[table].[column] as [alias]        (FullColumn: hash keys, outer references, order / group by)
        // [db].[schema].[table].[column] as [alias].[col]  (ScalarString of predicates)
        // [table].[column], [alias].[column]
        // a bracketed name is [ ... ] with "]]" allowed inside
        internal static readonly Regex ColumnPattern = new Regex(
            @"(?:\[(?:[^\]]|\]\])+\]\.){0,2}\[(?<t>(?:[^\]]|\]\])+)\]\.\[(?<c>(?:[^\]]|\]\])+)\](?:\s+as\s+\[(?<a>(?:[^\]]|\]\])+)\](?:\.\[(?:[^\]]|\]\])+\])?)?",
            RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

        private static IEnumerable<ColumnRef> ColumnRefs(string expression)
        {
            if (string.IsNullOrEmpty(expression)) yield break;
            foreach (Match m in ColumnPattern.Matches(expression))
            {
                var column = Normalize(m.Groups["c"].Value.Replace("]]", "]"));
                if (SqlVocabulary.IsOptimizerName(column)) continue;
                var qualifier = Normalize((m.Groups["a"].Success ? m.Groups["a"].Value : m.Groups["t"].Value).Replace("]]", "]"));
                yield return new ColumnRef { Qualifier = qualifier, Column = column };
            }
        }

        private static List<ColumnRef> Distinct(IEnumerable<ColumnRef> refs)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            return refs.Where(r => seen.Add(r.ToString())).ToList();
        }

        // The plan qualifies an operator's own columns by table while the text says et.ID: a ref on the operator's own
        // table takes its alias as qualifier
        private static IEnumerable<ColumnRef> WithAlias(IEnumerable<ColumnRef> refs, PlanObject obj)
        {
            var table = Normalize(obj?.Table);
            var alias = Normalize(obj?.Alias);
            if (table == null || alias == null) return refs;
            return refs.Select(r => r.Qualifier == table ? new ColumnRef { Qualifier = alias, Column = r.Column } : r);
        }

        // Per ref: 2 for qualifier.column, 1 for the bare column, 0 for nothing. With lenient another qualifier also
        // counts 1: ORDER BY / GROUP BY name view aliases, the plan the base table
        private int[] Score(int from, int to, List<ColumnRef> refs, bool lenient = false)
        {
            var quality = new int[refs.Count];
            var paths = PathsIn(from, to).ToList();
            for (var i = 0; i < refs.Count; i++)
            {
                var r = refs[i];
                foreach (var p in paths)
                {
                    var n = p.Parts.Count;
                    if (n >= 2 && p.Parts[n - 1] == r.Column && p.Parts[n - 2] == r.Qualifier) { quality[i] = 2; break; }
                    if ((n == 1 || lenient) && p.Parts[n - 1] == r.Column) quality[i] = Math.Max(quality[i], 1);
                }
            }
            return quality;
        }

        private static int Hits(int[] quality) => quality.Count(q => q > 0);
        private static int Total(int[] quality) => quality.Sum();

        #endregion

        #region Clauses and conditions

        private sealed class Clause
        {
            public string Kind; // Where, on, having, order, group, select, from, join, apply
            public int First, Last; // Token indexes; First is the keyword
            public int Depth;
        }

        private static readonly HashSet<string> ClauseWords = new HashSet<string>(StringComparer.Ordinal)
        {
            "select", "from", "where", "on", "having", "group", "order", "join", "apply", "union", "except", "intersect", "values", "set", "output", "option"
        };

        // Words after a table name that are not its alias: clause words, join qualifiers, words a table follows (USING, INTO)
        private static readonly HashSet<string> NotAnAlias = new HashSet<string>(ClauseWords.Concat(SqlVocabulary.JoinQualifiers.Select(w => w.ToLowerInvariant())).Concat(BeforeTable), StringComparer.Ordinal);

        // Whether the token opens a clause: GROUP / ORDER only with BY, a join qualifier only before JOIN / OUTER /
        // APPLY (LEFT( is a function); a name after "." is a member (t.order)
        private static bool IsClauseStart(List<Token> tokens, int i)
        {
            var t = tokens[i];
            if (!t.IsName || (i > 0 && tokens[i - 1].Text == ".")) return false;
            var next = i + 1 < tokens.Count ? tokens[i + 1] : null;
            if (t.Norm == "group" || t.Norm == "order") return next != null && next.Is("by");
            if (SqlVocabulary.JoinQualifiers.Contains(t.Norm)) return next != null && (next.Is("join") || next.Is("outer") || next.Is("apply"));
            return ClauseWords.Contains(t.Norm);
        }

        // Clauses at every depth: from the keyword to the next one at the same or a shallower depth, or the ")" closing it
        private static List<Clause> Clauses(List<Token> tokens)
        {
            var list = new List<Clause>();
            for (var i = 0; i < tokens.Count; i++)
            {
                if (!IsClauseStart(tokens, i)) continue;
                var t = tokens[i];
                var c = new Clause { Kind = SqlVocabulary.JoinQualifiers.Contains(t.Norm) ? "join" : t.Norm, First = i, Depth = t.Depth, Last = tokens.Count - 1 };
                for (var j = i + 1; j < tokens.Count; j++)
                {
                    var u = tokens[j];
                    if (u.Depth < c.Depth || (u.Text == ")" && u.Depth == c.Depth)) { c.Last = j - 1; break; }
                    if (u.Depth == c.Depth && IsClauseStart(tokens, j) && !(c.Kind == "join" && (u.Is("join") || u.Is("outer") || u.Is("apply")) && j == i + 1))
                    { c.Last = j - 1; break; }
                }
                list.Add(c);
            }
            return list;
        }

        private sealed class Candidate
        {
            public int First, Last;
            public int[] Quality;
            public string Text; // Normalized tokens, to recognize the same condition written twice (a subquery repeated in the text)
        }

        // Conditions of WHERE / ON / HAVING (split at AND / OR) with the operator's columns. The innermost win over the ones
        // around them; of those the fewest that cover every matched column, best first, plus repeats of a kept one elsewhere
        private IEnumerable<TextAnchor> Conditions(List<ColumnRef> refs)
        {
            var found = new List<Candidate>();
            foreach (var c in _clauses.Where(c => c.Kind == "where" || c.Kind == "on" || c.Kind == "having"))
            {
                var start = c.First + 1;
                for (var i = c.First + 1; i <= c.Last + 1; i++)
                {
                    var atEnd = i > c.Last;
                    var splits = !atEnd && _tokens[i].Depth == c.Depth && (_tokens[i].Is("and") || _tokens[i].Is("or")) && !BetweenBefore(i, start);
                    if (!atEnd && !splits) continue;
                    var end = i - 1;
                    if (end >= start)
                    {
                        var quality = Score(start, end, refs);
                        if (Hits(quality) > 0)
                            found.Add(new Candidate { First = start, Last = end, Quality = quality, Text = string.Join(" ", _tokens.Skip(start).Take(end - start + 1).Select(t => t.Norm)) });
                    }
                    start = i + 1;
                }
            }
            if (found.Count == 0) return Enumerable.Empty<TextAnchor>();

            // Innermost wins: drop a condition that contains another matching one
            var leaves = found.Where(f => !found.Any(g => g != f && g.First >= f.First && g.Last <= f.Last && (g.First > f.First || g.Last < f.Last))).ToList();

            // Greedy cover: best first, keep what still covers an uncovered column
            var covered = new bool[refs.Count];
            var chosen = new List<Candidate>();
            foreach (var f in leaves.OrderByDescending(f => Total(f.Quality)).ThenBy(f => f.Last - f.First))
            {
                var adds = false;
                for (var i = 0; i < refs.Count; i++) if (f.Quality[i] > 0 && !covered[i]) { adds = true; covered[i] = true; }
                if (adds) chosen.Add(f);
            }
            // The same condition written again elsewhere (the text repeats a subquery): light it up too
            var texts = new HashSet<string>(chosen.Select(f => f.Text), StringComparer.Ordinal);
            foreach (var f in leaves) if (!chosen.Contains(f) && texts.Contains(f.Text)) chosen.Add(f);

            return chosen.Select(f => Anchor(f.First, f.Last, AnchorKind.Condition, Total(f.Quality) == 2 * Hits(f.Quality)));
        }

        // True when the AND at i belongs to a BETWEEN in the same condition
        private bool BetweenBefore(int i, int conditionStart)
        {
            if (!_tokens[i].Is("and")) return false;
            for (var j = i - 1; j >= conditionStart; j--)
            {
                if (_tokens[j].Depth != _tokens[i].Depth) continue;
                if (_tokens[j].Is("between")) return true;
                if (_tokens[j].Is("and") || _tokens[j].Is("or")) return false;
            }
            return false;
        }

        // The ORDER BY / GROUP BY clause that contains the most of the refs (whole clause, keyword included)
        private void AddClause(List<TextAnchor> result, string kind, List<ColumnRef> refs)
        {
            if (refs.Count == 0) return;
            Clause bestClause = null;
            var bestScore = 0;
            var bestHits = 0;
            foreach (var c in _clauses.Where(c => c.Kind == kind))
            {
                var quality = Score(c.First, c.Last, refs, lenient: true);
                var hits = Hits(quality);
                var score = Total(quality);
                if (hits > 0 && score > bestScore) { bestScore = score; bestClause = c; bestHits = hits; }
            }
            if (bestClause != null) result.Add(Anchor(bestClause.First, bestClause.Last, AnchorKind.Clause, bestHits == refs.Count && bestScore == 2 * refs.Count));
        }

        private static readonly Regex TopNoise = new Regex(@"[\s()]", RegexOptions.Compiled | RegexOptions.CultureInvariant);

        // TOP with its expression: the one that matches the plan's when there are several, else all of them
        private IEnumerable<TextAnchor> Tops(string topExpression)
        {
            var wanted = TopNoise.Replace(topExpression, "").ToLowerInvariant();
            var all = new List<TextAnchor>();
            var matching = new List<TextAnchor>();
            for (var i = 0; i < _tokens.Count - 1; i++)
            {
                if (!_tokens[i].Is("top")) continue;
                var last = i + 1;
                if (_tokens[last].Text == "(")
                {
                    // The "(" keeps the outer depth: its ")" is the first one at the depth inside
                    var inner = _tokens[last].Depth + 1;
                    while (last + 1 < _tokens.Count && !(_tokens[last + 1].Text == ")" && _tokens[last + 1].Depth == inner)) last++;
                    if (last + 1 < _tokens.Count) last++;
                }
                if (last + 1 < _tokens.Count && _tokens[last + 1].Is("percent")) last++;
                var anchor = Anchor(i, last, AnchorKind.TopExpression, false);
                all.Add(anchor);
                var text = string.Concat(_tokens.Skip(i + 1).Take(last - i).Select(t => t.Norm)).Replace("(", "").Replace(")", "");
                if (text == wanted) { anchor.Exact = true; matching.Add(anchor); }
            }
            return matching.Count > 0 ? matching : all;
        }

        #endregion
    }
}
