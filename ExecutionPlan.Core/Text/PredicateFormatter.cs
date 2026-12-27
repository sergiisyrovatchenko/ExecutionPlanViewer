using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace ExecutionPlan.Core.Text
{
    // Lays out a showplan predicate one condition per line, by precedence: AND binds before OR, so an alternative's AND terms
    // are indented under its first; a group with AND / OR inside opens and closes on lines of its own. Only whitespace is added
    // [a]=(1) AND ([b]=(2) OR [c]=(3) AND [d]=(4)) becomes
    // [a]=(1)
    // AND (
    //     [b]=(2)
    //     OR [c]=(3)
    //         AND [d]=(4)
    // )
    public static class PredicateFormatter
    {
        #region Entry points

        private const string Indent = "    ";

        // [db].[schema].[table].[column], optionally " as [alias].[column]" (the plan's spelling of a column reference)
        private static readonly Regex QualifiedColumn = new Regex(
            @"\[(?<db>(?:[^\]]|\]\])*)\]\.\[(?<schema>(?:[^\]]|\]\])*)\]\.\[(?<table>(?:[^\]]|\]\])*)\]\.\[(?<column>(?:[^\]]|\]\])*)\](?:\s+as\s+\[(?<alias>(?:[^\]]|\]\])*)\]\.\[(?<aliasColumn>(?:[^\]]|\]\])*)\])?",
            RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

        // Cuts what all column references share: the plan repeats "[db].[schema].[table].[column] as [alias].[column]" for every one
        // One object: "[column]" or "[alias].[column]"; one database and schema: "[table].[column]", the alias part as
        // written; two databases or schemas: as written, the paths tell the objects apart
        public static string ShortenObjectPaths(string predicate)
        {
            if (string.IsNullOrEmpty(predicate)) return predicate;
            string schemaPath = null, tablePath = null;
            var oneTable = true;
            foreach (Match m in QualifiedColumn.Matches(predicate))
            {
                var schema = m.Groups["db"].Value + "." + m.Groups["schema"].Value;
                var table = schema + "." + m.Groups["table"].Value;
                if (schemaPath == null) { schemaPath = schema; tablePath = table; continue; }
                if (!string.Equals(schemaPath, schema, StringComparison.OrdinalIgnoreCase)) return predicate; // Two databases / schemas
                if (!string.Equals(tablePath, table, StringComparison.OrdinalIgnoreCase)) oneTable = false;
            }
            if (schemaPath == null) return predicate;
            return QualifiedColumn.Replace(predicate, m =>
            {
                if (!oneTable) return "[" + m.Groups["table"].Value + "].[" + m.Groups["column"].Value + "]" + m.Value.Substring(m.Groups["column"].Index + m.Groups["column"].Length + 1 - m.Index);
                return m.Groups["alias"].Success
                    ? "[" + m.Groups["alias"].Value + "].[" + m.Groups["aliasColumn"].Value + "]"
                    : "[" + m.Groups["column"].Value + "]";
            });
        }

        // A column with one part before it or more, optionally " as [alias].[column]"; a temporary table may come without
        // brackets ("#t.[a] as [x].[a]"). Not a function's name; a literal is taken whole, to be left as it is
        private static readonly Regex ColumnReference = new Regex(
            @"'(?:[^']|'')*'|(?<![\w#@$\].])(?:(?:\[(?<table>(?:[^\]]|\]\])*)\]|(?<table>[\w#@$]+))\.)+\[(?<column>(?:[^\]]|\]\])*)\](?![.(])(?:\s+as\s+(?<alias>\[(?:[^\]]|\]\])*\]\.\[(?:[^\]]|\]\])*\]))?",
            RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

        // An item of a Set Predicate for the tooltip, which names the table (bracketed) above it: "[column] = ...", the
        // columns assigned as "[alias].[column]", without an alias "[table].[column]"
        public static string ShortenAssignment(string assignment, string table) => ColumnReference.Replace(assignment, m =>
        {
            if (!m.Groups["column"].Success) return m.Value;
            var from = "[" + m.Groups["table"].Value + "]";
            var column = "[" + m.Groups["column"].Value + "]";
            if (m.Index == 0 && string.Equals(from, table, StringComparison.OrdinalIgnoreCase)) return column;
            return m.Groups["alias"].Success ? m.Groups["alias"].Value : from + "." + column;
        });

        // The lines of the predicate; empty for an empty predicate
        public static IReadOnlyList<string> Lines(string scalar)
        {
            var lines = new List<string>();
            if (string.IsNullOrWhiteSpace(scalar)) return lines;
            var expr = scalar.Trim();
            if (IsGroup(expr, out var inner) && HasBoolean(inner)) expr = inner; // (a AND b) as a whole: the outer parentheses say nothing
            Render(expr, 0, "", lines);
            return lines;
        }

        #endregion

        #region Layout

        // OR chain, else AND chain, else one atom; prefix is what the caller puts before the first term ("", "AND ", "OR ")
        private static void Render(string expr, int indent, string prefix, List<string> lines)
        {
            var ors = Split(expr, "OR");
            if (ors.Count > 1)
            {
                for (var i = 0; i < ors.Count; i++)
                {
                    // An alternative's AND terms sit one level under its first term: what belongs together is visible
                    var ands = Split(ors[i], "AND");
                    Atom(ands[0], indent, i == 0 ? prefix : "OR ", lines);
                    for (var j = 1; j < ands.Count; j++) Atom(ands[j], indent + 1, "AND ", lines);
                }
                return;
            }
            var terms = Split(expr, "AND");
            Atom(terms[0], indent, prefix, lines);
            for (var j = 1; j < terms.Count; j++) Atom(terms[j], indent, "AND ", lines);
        }

        // One term: a group with AND / OR inside is opened and rendered recursively, anything else is one line
        private static void Atom(string text, int indent, string prefix, List<string> lines)
        {
            var pad = Pad(indent);
            var not = text.Length > 3 && text.StartsWith("NOT", StringComparison.OrdinalIgnoreCase) && (char.IsWhiteSpace(text[3]) || text[3] == '(');
            var group = not ? text.Substring(3).TrimStart() : text;
            if (indent < MaxNesting && IsGroup(group, out var inner) && HasBoolean(inner)) // Deeper: one line, the stack is not for generated nesting
            {
                lines.Add(pad + prefix + (not ? "NOT (" : "("));
                Render(inner, indent + 1, "", lines);
                lines.Add(pad + ")");
                return;
            }
            lines.Add(pad + prefix + text);
        }

        private const int MaxNesting = 100;

        private static string Pad(int indent) => new string(' ', indent * Indent.Length);

        // True when a top-level AND / OR splits the expression (not BETWEEN's AND): Split's own test, in one pass
        private static bool HasBoolean(string expr)
        {
            var between = false;
            foreach (var w in TopLevelWords(expr))
            {
                if (w.Text.Equals("BETWEEN", StringComparison.OrdinalIgnoreCase)) { between = true; continue; }
                if (w.Text.Equals("OR", StringComparison.OrdinalIgnoreCase)) return true;
                if (!w.Text.Equals("AND", StringComparison.OrdinalIgnoreCase)) continue;
                if (between) { between = false; continue; }
                return true;
            }
            return false;
        }

        // Items of a comma-separated list (a Set Predicate: "[t].[a] = [Expr1001],[t].[b] = (1)"), trimmed; a comma
        // inside parentheses, CASE … END, a literal or [brackets] does not split
        public static IReadOnlyList<string> Items(string list)
        {
            var items = new List<string>();
            if (string.IsNullOrWhiteSpace(list)) return items;
            int depth = 0, start = 0, i = 0;
            while (i < list.Length)
            {
                var c = list[i];
                if (c == '\'' || c == '"') { i = SqlText.SkipQuoted(list, i, c); continue; }
                if (c == '[') { i = SqlText.SkipBracketed(list, i); continue; }
                if (c == '(') depth++;
                else if (c == ')') depth--;
                else if (c == ',' && depth == 0)
                {
                    Add(list.Substring(start, i - start));
                    start = i + 1;
                }
                else if (char.IsLetter(c) && (i == 0 || !SqlText.IsWordPart(list[i - 1]) && list[i - 1] != '.'))
                {
                    var j = i + 1;
                    while (j < list.Length && SqlText.IsWordPart(list[j])) j++;
                    var word = list.Substring(i, j - i);
                    if (word.Equals("CASE", StringComparison.OrdinalIgnoreCase)) depth++;
                    else if (word.Equals("END", StringComparison.OrdinalIgnoreCase)) depth--;
                    i = j;
                    continue;
                }
                i++;
            }
            Add(list.Substring(start));
            return items;

            void Add(string item)
            {
                item = item.Trim();
                if (item.Length > 0) items.Add(item);
            }
        }

        // The terms around the top-level occurrences of keyword (the AND of BETWEEN is not a split)
        private static List<string> Split(string expr, string keyword)
        {
            var parts = new List<string>();
            var start = 0;
            var between = false;
            foreach (var w in TopLevelWords(expr))
            {
                if (w.Text.Equals("BETWEEN", StringComparison.OrdinalIgnoreCase)) { between = true; continue; }
                if (!w.Text.Equals(keyword, StringComparison.OrdinalIgnoreCase)) continue;
                if (keyword == "AND" && between) { between = false; continue; }
                var piece = expr.Substring(start, w.Start - start).Trim();
                if (piece.Length > 0) parts.Add(piece);
                start = w.Start + w.Length;
            }
            var last = expr.Substring(start).Trim();
            if (last.Length > 0 || parts.Count == 0) parts.Add(last);
            return parts;
        }

        #endregion

        #region Words

        private struct Word
        {
            public int Start, Length;
            public string Text;
        }

        // Words outside parentheses, CASE … END, literals and [brackets]; one after "." is a member name, not a keyword
        private static List<Word> TopLevelWords(string s)
        {
            var words = new List<Word>();
            var depth = 0;
            var i = 0;
            while (i < s.Length)
            {
                var c = s[i];
                if (c == '\'' || c == '"') { i = SqlText.SkipQuoted(s, i, c); continue; }
                if (c == '[') { i = SqlText.SkipBracketed(s, i); continue; }
                if (c == '(') { depth++; i++; continue; }
                if (c == ')') { depth--; i++; continue; }
                if (char.IsLetter(c) || c == '_' || c == '@' || c == '#')
                {
                    var j = i + 1;
                    while (j < s.Length && SqlText.IsWordPart(s[j])) j++;
                    var text = s.Substring(i, j - i);
                    var member = i > 0 && s[i - 1] == '.';
                    if (depth == 0 && !member) words.Add(new Word { Start = i, Length = j - i, Text = text });
                    if (!member && text.Equals("CASE", StringComparison.OrdinalIgnoreCase)) depth++;
                    else if (!member && text.Equals("END", StringComparison.OrdinalIgnoreCase)) depth--;
                    i = j;
                    continue;
                }
                i++;
            }
            return words;
        }

        // True when the text is one parenthesised group: "(" first and its matching ")" last
        private static bool IsGroup(string text, out string inner)
        {
            inner = null;
            if (text.Length < 2 || text[0] != '(' || text[text.Length - 1] != ')') return false;
            var depth = 0;
            var i = 0;
            while (i < text.Length)
            {
                var c = text[i];
                if (c == '\'' || c == '"') { i = SqlText.SkipQuoted(text, i, c); continue; }
                if (c == '[') { i = SqlText.SkipBracketed(text, i); continue; }
                if (c == '(') depth++;
                else if (c == ')' && --depth == 0 && i != text.Length - 1) return false; // The first group closes before the end: "(a) = (b)"
                i++;
            }
            if (depth != 0) return false;
            inner = text.Substring(1, text.Length - 2).Trim();
            return true;
        }

        #endregion
    }
}
