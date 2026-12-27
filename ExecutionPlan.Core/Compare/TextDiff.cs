using ExecutionPlan.Core.Text;
using System;
using System.Collections.Generic;
using System.Linq;

namespace ExecutionPlan.Core.Compare
{
    // What a text comparison (TextDiff) does not count as a difference; none by default
    [Flags]
    public enum DiffIgnore
    {
        None = 0,
        WhiteSpace = 1, // Spaces, tabs, blank lines
        LineBreaks = 4, // A line break is a space: the same code laid out on other lines is the same
        Case = 8, // SELECT and select
    }

    public enum DiffRowKind { Same, Changed, Removed, Added }

    // Line of A and line of B side by side (-1: none there, the other's is removed or added) and what became of it
    public readonly struct DiffRow
    {
        public DiffRow(int lineA, int lineB, DiffRowKind kind) { LineA = lineA; LineB = lineB; Kind = kind; }
        public readonly int LineA, LineB;
        public readonly DiffRowKind Kind;
        public override string ToString() => Kind + " " + LineA + ":" + LineB;
    }

    // Two T-SQL texts side by side, as a code compare tool: lines matched by the longest common sequence as DiffIgnore reads them, in rows that differ the very tokens (ChangedA, ChangedB)
    // With line breaks ignored the tokens of the whole texts are matched, each side keeps its lines. Tabs count and show as four spaces
    public sealed class TextDiff
    {
        #region The result

        // Above this many cells of the longest-common-sequence table (about 2,000 by 2,000 tokens or lines between the common start and end) the middle is taken as changed whole
        private const long MaxCells = 4_000_000;

        public string A { get; private set; }
        public string B { get; private set; }
        public IReadOnlyList<int> LineStartsA { get; private set; }
        public IReadOnlyList<int> LineStartsB { get; private set; }
        public IReadOnlyList<DiffRow> Rows { get; private set; }
        // Per character of A and of B: part of a difference
        public bool[] ChangedA { get; private set; }
        public bool[] ChangedB { get; private set; }

        public int LineCountA => LineStartsA.Count;
        public int LineCountB => LineStartsB.Count;

        // The text of a line (without its line break)
        public string LineA(int line) => Line(A, LineStartsA, line);
        public string LineB(int line) => Line(B, LineStartsB, line);

        public static TextDiff Of(string a, string b, DiffIgnore ignore = DiffIgnore.None)
        {
            var d = new TextDiff
            {
                A = (a ?? "").Replace("\t", "    "),
                B = (b ?? "").Replace("\t", "    "),
            };
            d.LineStartsA = LineStarts(d.A);
            d.LineStartsB = LineStarts(d.B);
            var tokensA = Tokens(d.A, ignore);
            var tokensB = Tokens(d.B, ignore);
            d.ChangedA = new bool[d.A.Length];
            d.ChangedB = new bool[d.B.Length];

            // The tokens: those not in the longest common sequence are the changes
            var matched = Common(tokensA.Select(t => t.Key).ToList(), tokensB.Select(t => t.Key).ToList());
            for (var i = 0; i < tokensA.Count; i++) if (!matched.A[i]) Mark(d.ChangedA, tokensA[i]);
            for (var i = 0; i < tokensB.Count; i++) if (!matched.B[i]) Mark(d.ChangedB, tokensB[i]);

            d.Rows = (ignore & DiffIgnore.LineBreaks) != 0 ? d.RowsByPlace() : d.RowsByLines(tokensA, tokensB, ignore);
            return d;
        }

        #endregion

        #region Rows

        // Line breaks ignored: each side keeps its lines, row by row; a row differs where a line has a change
        private List<DiffRow> RowsByPlace()
        {
            var rows = new List<DiffRow>();
            for (var i = 0; i < Math.Max(LineCountA, LineCountB); i++)
            {
                int la = i < LineCountA ? i : -1, lb = i < LineCountB ? i : -1;
                bool ca = la >= 0 && HasChange(ChangedA, LineStartsA, A.Length, la), cb = lb >= 0 && HasChange(ChangedB, LineStartsB, B.Length, lb);
                var kind = !ca && !cb ? DiffRowKind.Same : la >= 0 && lb >= 0 ? DiffRowKind.Changed : la >= 0 ? DiffRowKind.Removed : DiffRowKind.Added;
                rows.Add(new DiffRow(la, lb, kind));
            }
            return rows;
        }

        // Lines matched by their text; between two matches the others stand side by side while both sides have some
        // (changed), then removed or added. A blank line is no difference when white space is ignored
        private List<DiffRow> RowsByLines(List<Token> tokensA, List<Token> tokensB, DiffIgnore ignore)
        {
            var upper = (ignore & DiffIgnore.Case) != 0;
            var keysA = LineKeys(A, LineStartsA, tokensA, upper);
            var keysB = LineKeys(B, LineStartsB, tokensB, upper);
            var matched = Common(keysA, keysB);
            bool Blank(List<string> keys, int line) => keys[line].Length == 0 && (ignore & DiffIgnore.WhiteSpace) != 0;
            var rows = new List<DiffRow>();
            int ia = 0, ib = 0;
            while (ia < keysA.Count || ib < keysB.Count)
            {
                if (ia < keysA.Count && ib < keysB.Count && matched.A[ia] && matched.B[ib])
                {
                    rows.Add(new DiffRow(ia++, ib++, DiffRowKind.Same));
                    continue;
                }
                // The run of unmatched lines on each side up to the next matched pair
                int ea = ia, eb = ib;
                while (ea < keysA.Count && !matched.A[ea]) ea++;
                while (eb < keysB.Count && !matched.B[eb]) eb++;
                for (var k = 0; k < Math.Max(ea - ia, eb - ib); k++)
                {
                    int la = ia + k < ea ? ia + k : -1, lb = ib + k < eb ? ib + k : -1;
                    var blank = (la < 0 || Blank(keysA, la)) && (lb < 0 || Blank(keysB, lb));
                    var kind = blank ? DiffRowKind.Same : la >= 0 && lb >= 0 ? DiffRowKind.Changed : la >= 0 ? DiffRowKind.Removed : DiffRowKind.Added;
                    rows.Add(new DiffRow(la, lb, kind));
                }
                ia = ea;
                ib = eb;
            }
            foreach (var r in rows.Where(r => r.Kind == DiffRowKind.Same))
            {
                if (r.LineA >= 0) Clear(ChangedA, LineStartsA, A.Length, r.LineA);
                if (r.LineB >= 0) Clear(ChangedB, LineStartsB, B.Length, r.LineB);
            }
            return rows;
        }

        // A line as compared: the characters of its tokens that count, in upper case when case does not
        // The tokens stay apart: without white space [a b] is not [ab]
        private static List<string> LineKeys(string text, IReadOnlyList<int> starts, List<Token> tokens, bool upper)
        {
            bool[] counts = new bool[text.Length], opens = new bool[text.Length];
            foreach (var t in tokens)
            {
                opens[t.Start] = true;
                for (var i = t.Start; i < t.Start + t.Length; i++) counts[i] = true;
            }
            var keys = new List<string>(starts.Count);
            var sb = new System.Text.StringBuilder();
            for (var line = 0; line < starts.Count; line++)
            {
                sb.Clear();
                var end = line + 1 < starts.Count ? starts[line + 1] : text.Length;
                for (var i = starts[line]; i < end; i++)
                {
                    var c = text[i];
                    if (!counts[i] || c == '\r' || c == '\n') continue;
                    if (opens[i]) sb.Append('\0');
                    sb.Append(upper ? char.ToUpperInvariant(c) : c);
                }
                keys.Add(sb.ToString());
            }
            return keys;
        }

        #endregion

        #region Tokens

        private struct Token
        {
            public int Start, Length;
            public string Key;
        }

        // The tokens that count, with the text they are compared by
        private static List<Token> Tokens(string text, DiffIgnore ignore)
        {
            var tokens = new List<Token>();
            var upper = (ignore & DiffIgnore.Case) != 0;
            var pos = 0;
            while (SqlLexer.Next(text, ref pos, out var start, out var length, out var kind))
            {
                var s = text.Substring(start, length);
                string key;
                switch (kind)
                {
                    case LexKind.Whitespace:
                        if ((ignore & DiffIgnore.WhiteSpace) != 0) continue;
                        // A line break is a space when line breaks do not count; the lines compare without their breaks
                        key = (ignore & DiffIgnore.LineBreaks) != 0 && s.IndexOf('\n') >= 0 ? " " : s.Replace("\r", "").Replace("\n", "");
                        if (key.Length == 0) continue;
                        break;
                    default:
                        key = s;
                        break;
                }
                tokens.Add(new Token { Start = start, Length = length, Key = upper ? key.ToUpperInvariant() : key });
            }
            return tokens;
        }

        private static void Mark(bool[] changed, Token t)
        {
            for (var i = t.Start; i < t.Start + t.Length; i++) changed[i] = true;
        }

        #endregion

        #region Longest common sequence

        private struct Matched { public bool[] A, B; }

        // Which items are in the longest common sequence: common start and end first, the table only over what is left
        // (all changed when the table would be too large)
        private static Matched Common(List<string> a, List<string> b)
        {
            var m = new Matched { A = new bool[a.Count], B = new bool[b.Count] };
            int head = 0;
            while (head < a.Count && head < b.Count && a[head] == b[head]) { m.A[head] = m.B[head] = true; head++; }
            int tail = 0;
            while (tail < a.Count - head && tail < b.Count - head && a[a.Count - 1 - tail] == b[b.Count - 1 - tail])
            {
                m.A[a.Count - 1 - tail] = m.B[b.Count - 1 - tail] = true;
                tail++;
            }
            int n = a.Count - head - tail, k = b.Count - head - tail;
            if (n == 0 || k == 0 || (long)(n + 1) * (k + 1) > MaxCells) return m;
            var len = new int[n + 1, k + 1];
            for (var i = n - 1; i >= 0; i--)
                for (var j = k - 1; j >= 0; j--)
                    len[i, j] = a[head + i] == b[head + j] ? len[i + 1, j + 1] + 1 : Math.Max(len[i + 1, j], len[i, j + 1]);
            for (int i = 0, j = 0; i < n && j < k;)
            {
                if (a[head + i] == b[head + j]) { m.A[head + i] = m.B[head + j] = true; i++; j++; }
                else if (len[i + 1, j] >= len[i, j + 1]) i++;
                else j++;
            }
            return m;
        }

        #endregion

        #region Lines

        private static List<int> LineStarts(string text)
        {
            var starts = new List<int> { 0 };
            for (var i = 0; i < text.Length; i++) if (text[i] == '\n') starts.Add(i + 1);
            return starts;
        }

        private static string Line(string text, IReadOnlyList<int> starts, int line)
        {
            var start = starts[line];
            var end = line + 1 < starts.Count ? starts[line + 1] : text.Length;
            return text.Substring(start, end - start).TrimEnd('\r', '\n');
        }

        private static bool HasChange(bool[] changed, IReadOnlyList<int> starts, int length, int line)
        {
            var end = line + 1 < starts.Count ? starts[line + 1] : length;
            for (var i = starts[line]; i < end; i++) if (changed[i]) return true;
            return false;
        }

        private static void Clear(bool[] changed, IReadOnlyList<int> starts, int length, int line)
        {
            var end = line + 1 < starts.Count ? starts[line + 1] : length;
            for (var i = starts[line]; i < end; i++) changed[i] = false;
        }

        #endregion
    }
}
