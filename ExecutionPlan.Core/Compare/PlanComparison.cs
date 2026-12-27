using ExecutionPlan.Core.Text;
using System;
using System.Collections.Generic;
using System.Linq;

namespace ExecutionPlan.Core.Compare
{
    // How a statement of plan A found its counterpart in plan B (PlanComparison)
    public enum StatementMatch
    {
        // The same query: the same QueryHash, or the same text where there is no hash (DECLARE, SET, IF)
        Same,
        // Another text of the same work: the most alike of the statements left (their words and the tables they read)
        Rewritten,
        // One statement of A became several of B (an OR split into two SELECTs)
        Split,
        // Several statements of A became one of B
        Merged,
        // Only in A: removed
        OnlyA,
        // Only in B: added
        OnlyB
    }

    // A statement of A and its counterpart in B: several on a side when split or merged, none when removed or added.
    // Compared by duration when both plans are actual, else by estimated cost
    public sealed class StatementPair
    {
        internal StatementPair(List<PlanStatement> a, List<PlanStatement> b, StatementMatch match, double similarity)
        {
            MutableA = a;
            MutableB = b;
            Match = match;
            Similarity = similarity;
        }

        internal readonly List<PlanStatement> MutableA, MutableB;

        public IReadOnlyList<PlanStatement> A => MutableA;
        public IReadOnlyList<PlanStatement> B => MutableB;
        public StatementMatch Match { get; internal set; }
        // How alike the texts are, 0..1 (1 for the same query)
        public double Similarity { get; }
        // The pair is out of the order of the others: a statement moved to another place in the batch
        public bool Moved { get; internal set; }
        // Duration in ms (both plans actual) or estimated cost, summed over the side's statements; null without
        // statements or a figure
        public double? ValueA { get; internal set; }
        public double? ValueB { get; internal set; }
        // B less A: a side without statements counts as 0, so a removed one is all saved and an added one all spent
        public double? Delta => ValueA.HasValue || ValueB.HasValue ? (ValueB ?? 0) - (ValueA ?? 0) : (double?)null;

        // "B5 → A5 + A6", "B6", "A7": 1-based places in the plans, the first plan's (Before) ahead of the second's (After)
        public string Caption =>
            A.Count == 0 ? Names(false, B) : B.Count == 0 ? Names(true, A) : Names(true, A) + " → " + Names(false, B);

        // The letter a plan's statements are named by: B the first plan (Before), A the second (After), as they read
        public static string Letter(bool ofA) => ofA ? "B" : "A";

        // "B3": a statement of the first plan (ofA) or the second by its 1-based place in its plan
        public static string Name(bool ofA, PlanStatement statement) => Letter(ofA) + (statement.Index + 1);

        // "A5 + A6": the statements of a plan
        public static string Names(bool ofA, IEnumerable<PlanStatement> statements) =>
            string.Join(" + ", statements.Select(s => Name(ofA, s)));
    }

    // Two plans of a batch statement by statement, whatever their order: which statement of B is which of A, and what
    // each pair gained or lost; a split or merged statement is one pair
    // Paired by the same QueryHash, then the same text (DECLARE, SET, IF have no plan), then the most alike from
    // RewrittenSimilarity; a leftover as alike as PartSimilarity joins a rewritten one. Repeats of one QueryHash pair in order
    // A wrong guess is changed by hand (Link, Unlink), the sides swapped (Swapped): each a comparison of its own
    public sealed class PlanComparison
    {
        #region The comparison

        // How alike two texts must be to be the same work rewritten (see Similarity)
        public const double RewrittenSimilarity = 0.5;
        // How alike a leftover must be to join a pair (split, merged): higher than a rewrite's, or a debug COUNT(*) would join any statement on its table
        public const double PartSimilarity = 0.7;

        public PlanDocument A { get; private set; }
        public PlanDocument B { get; private set; }
        // True when both plans are actual: the pairs compare durations (ms); otherwise estimated costs
        public bool ByDuration { get; private set; }
        // Every statement of both in exactly one pair: in A's order, one only in B after the B statement before it
        public IReadOnlyList<StatementPair> Pairs { get; private set; }

        public static PlanComparison Of(PlanDocument a, PlanDocument b)
        {
            if (a == null) throw new ArgumentNullException(nameof(a));
            if (b == null) throw new ArgumentNullException(nameof(b));
            return Build(a, b, Pair(a.Statements.Select(Statement.Of).ToList(), b.Statements.Select(Statement.Of).ToList()));
        }

        // The pairs' figures, the ones out of order and the order they are listed in
        private static PlanComparison Build(PlanDocument a, PlanDocument b, List<StatementPair> pairs)
        {
            var c = new PlanComparison { A = a, B = b, ByDuration = a.IsActual && b.IsActual };
            foreach (var p in pairs)
            {
                p.ValueA = Sum(p.A.Select(c.Value));
                p.ValueB = Sum(p.B.Select(c.Value));
                p.Moved = false;
            }
            MarkMoved(pairs);
            c.Pairs = InOrder(pairs);
            return c;
        }

        private double? Value(PlanStatement st) => ByDuration ? st.DurationMs : st.Root != null ? st.SubtreeCost : (double?)null;

        private static double? Sum(IEnumerable<double?> values) => values.Aggregate((double?)null, Figures.Add);

        #endregion

        #region Changed by hand

        // B against A: the same pairs, their sides swapped (a split is a merge, a removed statement an added one)
        public PlanComparison Swapped() =>
            Build(B, A, Pairs.Select(p => new StatementPair(p.MutableB.ToList(), p.MutableA.ToList(), Mirror(p.Match), p.Similarity)).ToList());

        private static StatementMatch Mirror(StatementMatch m) =>
            m == StatementMatch.Split ? StatementMatch.Merged : m == StatementMatch.Merged ? StatementMatch.Split
            : m == StatementMatch.OnlyA ? StatementMatch.OnlyB : m == StatementMatch.OnlyB ? StatementMatch.OnlyA : m;

        // A and b paired by hand, each taken out of its pair (which stays a pair while both its sides have a statement,
        // else falls apart). join: the pair the other one joins, a split or merge made by hand; null for the two alone
        public PlanComparison Link(PlanStatement a, PlanStatement b, StatementPair join = null)
        {
            var pairs = Copy(out var copyOf);
            var target = join == null ? null : copyOf[join];
            if (target == null || !target.MutableA.Contains(a)) Take(pairs, a, true);
            if (target == null || !target.MutableB.Contains(b)) Take(pairs, b, false);
            if (target == null)
            {
                Statement sa = Statement.Of(a), sb = Statement.Of(b);
                var same = a.QueryHash != null ? a.QueryHash == b.QueryHash : sa.Text != null && sa.Text == sb.Text;
                pairs.Add(new StatementPair(new List<PlanStatement> { a }, new List<PlanStatement> { b },
                    same ? StatementMatch.Same : StatementMatch.Rewritten, same ? 1 : Similarity(sa, sb)));
            }
            else
            {
                if (!target.MutableA.Contains(a)) target.MutableA.Add(a);
                if (!target.MutableB.Contains(b)) target.MutableB.Add(b);
                target.MutableA.Sort((x, y) => x.Index.CompareTo(y.Index));
                target.MutableB.Sort((x, y) => x.Index.CompareTo(y.Index));
                Recount(target);
            }
            return Build(A, B, pairs);
        }

        // The statement (of A when ofA) out of its pair, alone: removed or added. The rest stays a pair while both sides have a statement
        public PlanComparison Unlink(PlanStatement statement, bool ofA)
        {
            var pairs = Copy(out _);
            Take(pairs, statement, ofA);
            pairs.Add(ofA ? Alone(statement, null) : Alone(null, statement));
            return Build(A, B, pairs);
        }

        // The pairs anew, each the old one's copy
        private List<StatementPair> Copy(out Dictionary<StatementPair, StatementPair> copyOf)
        {
            copyOf = Pairs.ToDictionary(p => p, p => new StatementPair(p.MutableA.ToList(), p.MutableB.ToList(), p.Match, p.Similarity));
            return copyOf.Values.ToList();
        }

        // A statement out of its pair; a pair left with one side only falls apart into its statements, alone
        private static void Take(List<StatementPair> pairs, PlanStatement statement, bool ofA)
        {
            var pair = pairs.First(p => (ofA ? p.MutableA : p.MutableB).Contains(statement));
            (ofA ? pair.MutableA : pair.MutableB).Remove(statement);
            pairs.Remove(pair);
            if (pair.MutableA.Count > 0 && pair.MutableB.Count > 0)
            {
                Recount(pair);
                pairs.Add(pair);
                return;
            }
            foreach (var a in pair.MutableA) pairs.Add(Alone(a, null));
            foreach (var b in pair.MutableB) pairs.Add(Alone(null, b));
        }

        private static StatementPair Alone(PlanStatement a, PlanStatement b) =>
            a != null ? new StatementPair(new List<PlanStatement> { a }, new List<PlanStatement>(), StatementMatch.OnlyA, 0)
                : new StatementPair(new List<PlanStatement>(), new List<PlanStatement> { b }, StatementMatch.OnlyB, 0);

        // Pair's kind from its sides: several of B a split, several of A a merge; one to one is Same or Rewritten
        private static void Recount(StatementPair p)
        {
            if (p.B.Count > 1) p.Match = StatementMatch.Split;
            else if (p.A.Count > 1) p.Match = StatementMatch.Merged;
            else if (p.Match != StatementMatch.Same) p.Match = StatementMatch.Rewritten;
        }

        #endregion

        #region Pairing

        private static List<StatementPair> Pair(List<Statement> a, List<Statement> b)
        {
            var pairs = new List<StatementPair>();
            var pairOf = new Dictionary<Statement, StatementPair>();
            void Add(StatementPair p, IEnumerable<Statement> side)
            {
                foreach (var s in side) pairOf[s] = p;
            }
            void PairSame(Func<Statement, string> key)
            {
                foreach (var sa in a.Where(s => !pairOf.ContainsKey(s) && key(s) != null))
                {
                    var sb = b.FirstOrDefault(s => !pairOf.ContainsKey(s) && key(s) == key(sa));
                    if (sb == null) continue;
                    var p = new StatementPair(new List<PlanStatement> { sa.Plan }, new List<PlanStatement> { sb.Plan }, StatementMatch.Same, 1);
                    pairs.Add(p);
                    Add(p, new[] { sa, sb });
                }
            }
            PairSame(s => s.Plan.QueryHash);
            PairSame(s => s.Plan.QueryHash == null ? s.Text : null);

            // The most alike first; of two as alike, the closer in the batch
            var candidates =
                from sa in a where !pairOf.ContainsKey(sa)
                from sb in b where !pairOf.ContainsKey(sb)
                let score = Similarity(sa, sb)
                where score >= RewrittenSimilarity
                orderby score descending, Math.Abs(sa.Plan.Index - sb.Plan.Index)
                select new { sa, sb, score };
            foreach (var x in candidates.ToList())
            {
                if (pairOf.ContainsKey(x.sa) || pairOf.ContainsKey(x.sb)) continue;
                var p = new StatementPair(new List<PlanStatement> { x.sa.Plan }, new List<PlanStatement> { x.sb.Plan }, StatementMatch.Rewritten, x.score);
                pairs.Add(p);
                Add(p, new[] { x.sa, x.sb });
            }

            // A leftover alike enough to one of a rewritten pair (never of a Same one): the other side was split or merged
            JoinLeftOver(b, a, pairOf, p => p.MutableB, p => p.MutableA, StatementMatch.Split);
            JoinLeftOver(a, b, pairOf, p => p.MutableA, p => p.MutableB, StatementMatch.Merged);

            foreach (var sa in a.Where(s => !pairOf.ContainsKey(s)))
                pairs.Add(new StatementPair(new List<PlanStatement> { sa.Plan }, new List<PlanStatement>(), StatementMatch.OnlyA, 0));
            foreach (var sb in b.Where(s => !pairOf.ContainsKey(s)))
                pairs.Add(new StatementPair(new List<PlanStatement>(), new List<PlanStatement> { sb.Plan }, StatementMatch.OnlyB, 0));
            return pairs;
        }

        private static void JoinLeftOver(List<Statement> side, List<Statement> other, Dictionary<Statement, StatementPair> pairOf,
            Func<StatementPair, List<PlanStatement>> sideOf, Func<StatementPair, List<PlanStatement>> otherOf, StatementMatch match)
        {
            foreach (var s in side.Where(x => !pairOf.ContainsKey(x)).ToList())
            {
                var best = other
                    .Where(o => pairOf.TryGetValue(o, out var p) && otherOf(p).Count == 1 && (p.Match == StatementMatch.Rewritten || p.Match == match))
                    .Select(o => new { o, score = Similarity(s, o) })
                    .Where(x => x.score >= PartSimilarity)
                    .OrderByDescending(x => x.score).FirstOrDefault();
                if (best == null) continue;
                var pair = pairOf[best.o];
                sideOf(pair).Add(s.Plan);
                sideOf(pair).Sort((x, y) => x.Index.CompareTo(y.Index));
                pair.Match = match;
                pairOf[s] = pair;
            }
        }

        // How alike two statements are, 0..1: shared words of the texts, literals aside, and the tables when both read some (a rewrite keeps its tables more than its words)
        private static double Similarity(Statement a, Statement b)
        {
            var text = Dice(a, b);
            if (a.Tables.Count == 0 || b.Tables.Count == 0) return text;
            var common = a.Tables.Count(t => b.Tables.Contains(t));
            var tables = (double)common / (a.Tables.Count + b.Tables.Count - common);
            return 0.7 * text + 0.3 * tables;
        }

        // 2 |A ∩ B| / (|A| + |B|) over words with counts. Every pair of the batches is scored, so the totals are kept and the smaller side is walked
        private static double Dice(Statement a, Statement b)
        {
            var total = a.WordCount + b.WordCount;
            if (total == 0) return 0;
            var (few, many) = a.Words.Count <= b.Words.Count ? (a.Words, b.Words) : (b.Words, a.Words);
            var common = 0;
            foreach (var kv in few)
                if (many.TryGetValue(kv.Key, out var n)) common += Math.Min(kv.Value, n);
            return 2.0 * common / total;
        }

        #endregion

        #region Order

        // Pairs whose B statements are out of A's order: the fewest that, put aside, leave the others in order (all but the longest run in order)
        private static void MarkMoved(List<StatementPair> pairs)
        {
            var both = pairs.Where(p => p.A.Count > 0 && p.B.Count > 0).OrderBy(p => p.A[0].Index).ToList();
            var keys = both.Select(p => p.B[0].Index).ToList();
            var inOrder = LongestIncreasing(keys);
            for (var i = 0; i < both.Count; i++) both[i].Moved = !inOrder.Contains(i);
        }

        // The positions of a longest strictly increasing subsequence (O(n log n))
        private static HashSet<int> LongestIncreasing(List<int> keys)
        {
            var tails = new List<int>(); // Positions: the smallest tail of a run of each length
            var previous = new int[keys.Count];
            for (var i = 0; i < keys.Count; i++)
            {
                int lo = 0, hi = tails.Count;
                while (lo < hi)
                {
                    var mid = (lo + hi) / 2;
                    if (keys[tails[mid]] < keys[i]) lo = mid + 1; else hi = mid;
                }
                previous[i] = lo > 0 ? tails[lo - 1] : -1;
                if (lo == tails.Count) tails.Add(i); else tails[lo] = i;
            }
            var run = new HashSet<int>();
            for (var i = tails.Count > 0 ? tails[tails.Count - 1] : -1; i >= 0; i = previous[i]) run.Add(i);
            return run;
        }

        // In A's order; a pair only in B after the pair of the B statement before it and after the statements removed there, as a diff shows them
        private static List<StatementPair> InOrder(List<StatementPair> pairs)
        {
            var ordered = pairs.Where(p => p.A.Count > 0).OrderBy(p => p.A[0].Index).ToList();
            foreach (var added in pairs.Where(p => p.A.Count == 0).OrderBy(p => p.B[0].Index))
            {
                var index = added.B[0].Index;
                var at = ordered.FindIndex(p => p.B.Any(s => s.Index == index - 1)) + 1;
                while (at < ordered.Count && ordered[at].Match == StatementMatch.OnlyA) at++;
                ordered.Insert(at, added);
            }
            return ordered;
        }

        #endregion

        #region A statement as it is compared

        private sealed class Statement
        {
            public PlanStatement Plan;
            // The text's words, literals as "?", names unquoted, upper case; null without a text
            public string Text;
            public Dictionary<string, int> Words;
            // The words in all, repeats counted (the sum of Words)
            public int WordCount;
            // The tables its operators read or write ([schema].[table], upper case)
            public HashSet<string> Tables;

            public static Statement Of(PlanStatement st)
            {
                var words = new List<string>();
                var text = st.StatementText;
                if (text != null)
                {
                    var pos = 0;
                    while (SqlLexer.Next(text, ref pos, out var start, out var length, out var kind))
                    {
                        switch (kind)
                        {
                            case LexKind.Whitespace:
                            case LexKind.LineComment:
                            case LexKind.BlockComment:
                                continue;
                            case LexKind.String:
                            case LexKind.Number:
                                words.Add("?");
                                break;
                            case LexKind.Bracketed:
                            case LexKind.QuotedIdentifier:
                                words.Add(SqlText.Unquote(text.Substring(start, length)).ToUpperInvariant());
                                break;
                            default:
                                words.Add(text.Substring(start, length).ToUpperInvariant());
                                break;
                        }
                    }
                }
                var counts = new Dictionary<string, int>();
                foreach (var w in words) counts[w] = counts.TryGetValue(w, out var n) ? n + 1 : 1;
                return new Statement
                {
                    Plan = st,
                    Text = text == null ? null : string.Join(" ", words),
                    Words = counts,
                    WordCount = words.Count,
                    Tables = new HashSet<string>(st.Operators.Where(o => o.Object?.Table != null)
                        .Select(o => (o.Object.Schema + "." + o.Object.Table).ToUpperInvariant())),
                };
            }
        }

        #endregion
    }
}
