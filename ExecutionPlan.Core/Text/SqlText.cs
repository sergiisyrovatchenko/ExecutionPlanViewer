using System;

namespace ExecutionPlan.Core.Text
{
    // What a run of T-SQL is to the lexer, before any vocabulary is consulted
    internal enum LexKind
    {
        // Spaces, tabs and line breaks
        Whitespace,
        // -- to the end of the line (the line break is not part of it)
        LineComment,
        // /* ... */, nested as T-SQL nests them; to the end of the text when not closed
        BlockComment,
        // '...' or N'...' with doubled quotes inside; to the end of the text when not closed
        String,
        // [...] with ]] inside; to the end of the text when not closed
        Bracketed,
        // "..." with doubled quotes inside; to the end of the text when not closed
        QuotedIdentifier,
        // 1000, 1.5, .5, 1e-5, 0x1F
        Number,
        // A name-like word: letters of any script, digits, _, #, @, $ (variables, temp tables and $action included)
        Word,
        // An operator or punctuation: the compound ones (<=, <>, +=, ::, ...) are one run
        Operator,
        // Any other single character (a stray : ? \ ` { })
        Other
    }

    // The one T-SQL lexer of the library: highlighter (SqlSyntax), formatter, anonymizer, rules and comparison
    // cannot disagree on where a token ends (nested comments, doubled quotes, ]]). The runs cover the whole text
    internal static class SqlLexer
    {
        // The run at pos as (start, length, kind), advancing pos past it; false at the end of the text
        public static bool Next(string text, ref int pos, out int start, out int length, out LexKind kind)
        {
            start = pos;
            length = 0;
            kind = LexKind.Other;
            if (text == null || pos >= text.Length) return false;
            var c = text[pos];
            int end;
            if (char.IsWhiteSpace(c))
            {
                end = pos + 1;
                while (end < text.Length && char.IsWhiteSpace(text[end])) end++;
                kind = LexKind.Whitespace;
            }
            else if (c == '-' && Peek(text, pos + 1) == '-') { end = SqlText.SkipLineComment(text, pos); kind = LexKind.LineComment; }
            else if (c == '/' && Peek(text, pos + 1) == '*') { end = SqlText.SkipBlockComment(text, pos); kind = LexKind.BlockComment; }
            else if (c == '\'') { end = SqlText.SkipStringLiteral(text, pos); kind = LexKind.String; }
            else if ((c == 'N' || c == 'n') && Peek(text, pos + 1) == '\'') { end = SqlText.SkipStringLiteral(text, pos + 1); kind = LexKind.String; }
            else if (c == '[') { end = SqlText.SkipBracketed(text, pos); kind = LexKind.Bracketed; }
            else if (c == '"') { end = SqlText.SkipQuoted(text, pos, '"'); kind = LexKind.QuotedIdentifier; }
            else if (char.IsDigit(c) || (c == '.' && char.IsDigit(Peek(text, pos + 1)))) { end = SkipNumber(text, pos); kind = LexKind.Number; }
            else if (SqlText.IsWordStart(c))
            {
                end = pos + 1;
                while (end < text.Length && SqlText.IsWordPart(text[end])) end++;
                kind = LexKind.Word;
            }
            else if (IsOperator(c))
            {
                end = pos + (IsCompoundOperator(c, Peek(text, pos + 1)) ? 2 : 1);
                kind = LexKind.Operator;
            }
            else if (c == ':' && Peek(text, pos + 1) == ':') { end = pos + 2; kind = LexKind.Operator; } // The :: of scope resolution (GEOGRAPHY::Point)
            else { end = pos + 1; kind = LexKind.Other; }
            length = end - pos;
            pos = end;
            return true;
        }

        private static char Peek(string text, int i) => i < text.Length ? text[i] : '\0';

        // One run for a whole number literal: 1000, 1.5, .5, 1e-5, 2.5E+3, 0x1F
        private static int SkipNumber(string text, int i)
        {
            if (text[i] == '0' && i + 1 < text.Length && (text[i + 1] == 'x' || text[i + 1] == 'X'))
            {
                i += 2;
                while (i < text.Length && Uri.IsHexDigit(text[i])) i++;
                return i;
            }
            while (i < text.Length && char.IsDigit(text[i])) i++;
            if (i < text.Length && text[i] == '.')
            {
                i++;
                while (i < text.Length && char.IsDigit(text[i])) i++;
            }
            if (i < text.Length && (text[i] == 'e' || text[i] == 'E'))
            {
                var j = i + 1;
                if (j < text.Length && (text[j] == '-' || text[j] == '+')) j++;
                if (j < text.Length && char.IsDigit(text[j]))
                {
                    i = j;
                    while (i < text.Length && char.IsDigit(text[i])) i++;
                }
            }
            return i;
        }

        private static bool IsOperator(char c) => "-+*/%=<>!~&|^(),.;".IndexOf(c) >= 0;

        // <= >= != <> += -= *= /= %= &= |= ^= !< !> are one operator
        private static bool IsCompoundOperator(char a, char b) =>
            (b == '=' && (a == '<' || a == '>' || a == '!' || a == '+' || a == '-' || a == '*' || a == '/' || a == '%' || a == '&' || a == '|' || a == '^'))
            || (a == '<' && b == '>') || (a == '!' && (b == '<' || b == '>'));
    }

    // Forward-only scanning primitives over T-SQL text, shared by the lexer, the formatters, the anonymizer, the rules
    // and the comparison
    internal static class SqlText
    {
        // True for the first character of a word: a letter of any script, _, #, @ or $
        public static bool IsWordStart(char c) => char.IsLetter(c) || c == '_' || c == '#' || c == '@' || c == '$';

        // True for a character inside a word: a letter or digit of any script, _, #, @ or $
        public static bool IsWordPart(char c) => char.IsLetterOrDigit(c) || c == '_' || c == '#' || c == '@' || c == '$';

        // True when the next non-blank character is "(", over line breaks too ("COUNT\r\n(*)" is a call for the formatter)
        public static bool FollowedByParen(string text, int index)
        {
            while (index < text.Length && char.IsWhiteSpace(text[index])) index++;
            return index < text.Length && text[index] == '(';
        }

        // Index past the closing quote of a literal opened at quote. Doubled quotes stay inside; a literal cut short runs to the end
        public static int SkipStringLiteral(string text, int quote) => SkipQuoted(text, quote, '\'');

        // Index past the closing quote (' or ") of one opened at open; a doubled quote is an escape. To the end when not closed
        public static int SkipQuoted(string text, int open, char quote)
        {
            var i = open + 1;
            while (i < text.Length)
            {
                if (text[i] == quote)
                {
                    if (i + 1 < text.Length && text[i + 1] == quote) { i += 2; continue; }
                    return i + 1;
                }
                i++;
            }
            return i;
        }

        // Index past the "]" closing the "[" at open; "]]" is an escape ([a]]b] is a]b). To the end when not closed
        public static int SkipBracketed(string text, int open)
        {
            var i = open + 1;
            while (i < text.Length)
            {
                if (text[i] == ']')
                {
                    if (i + 1 < text.Length && text[i + 1] == ']') { i += 2; continue; }
                    return i + 1;
                }
                i++;
            }
            return i;
        }

        // Index past the "*/" closing the "/*" at open. T-SQL nests block comments; an unclosed one runs to the end
        public static int SkipBlockComment(string text, int open)
        {
            var depth = 1;
            var i = open + 2;
            while (i < text.Length)
            {
                if (text[i] == '/' && i + 1 < text.Length && text[i + 1] == '*') { depth++; i += 2; continue; }
                if (text[i] == '*' && i + 1 < text.Length && text[i + 1] == '/')
                {
                    i += 2;
                    if (--depth == 0) return i;
                    continue;
                }
                i++;
            }
            return i;
        }

        // With open at a "--", the index of the line break that ends the comment (or the end of the text)
        public static int SkipLineComment(string text, int open)
        {
            var i = open + 2;
            while (i < text.Length && text[i] != '\r' && text[i] != '\n') i++;
            return i;
        }

        // Name inside [brackets] or "quotes" with its escapes undone ([a]]b] is a]b); a bare name as it is
        public static string Unquote(string name)
        {
            if (name.Length >= 2 && name[0] == '[' && name[name.Length - 1] == ']') return name.Substring(1, name.Length - 2).Replace("]]", "]");
            if (name.Length >= 2 && name[0] == '"' && name[name.Length - 1] == '"') return name.Substring(1, name.Length - 2).Replace("\"\"", "\"");
            return name;
        }
    }
}
