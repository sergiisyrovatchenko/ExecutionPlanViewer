using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace ExecutionPlan.Core.Text
{
    // What a piece of text is, for colouring, in the order of the colour table in SyntaxPalette and in the RTF
    public enum TokenKind
    {
        Default, Keyword, String, Comment, Number, Function, Operator, Variable, Identifier,
        XmlTag, XmlDelimiter, XmlAttributeName, XmlAttributeValue
    }

    // The languages the highlighter knows; None shows the text as it is
    public enum SyntaxLanguage { None, Sql }

    // A run of text of one kind; consecutive runs of the same kind are merged by the tokenizers
    public readonly struct SyntaxToken
    {
        public readonly string Text;
        public readonly TokenKind Kind;
        public SyntaxToken(string text, TokenKind kind) { Text = text; Kind = kind; }
        public override string ToString() => Kind + ": " + Text;
    }

    // Tokenizers for T-SQL (SqlLexer, words by SqlVocabulary, a function only before "(") and XML. The tokens joined are
    // always the input. Hosts colour them by SyntaxPalette: SyntaxRtf for a RichTextBox, owner-drawn controls take the list
    public static class SqlSyntax
    {
        private static readonly Regex XmlTokens = new Regex(
            @"(?<comment><!--[\s\S]*?-->|<!\[CDATA\[[\s\S]*?\]\]>)" +
            @"|(?<pi><\?[\s\S]*?\?>)" +
            @"|(?<tag></?[A-Za-z_][\w.:-]*)" +
            @"|(?<close>/?>)" +
            @"|(?<attr>[A-Za-z_][\w.:-]*(?=\s*=))" +
            @"|(?<value>""[^""]*""?|'[^']*'?)" +
            @"|(?<eq>=)",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        // Calls emit for every run of T-SQL in order; the runs cover the whole text. Adjacent runs of one kind are not merged here
        public static void ScanSql(string text, Action<int, int, TokenKind> emit)
        {
            if (string.IsNullOrEmpty(text)) return;
            var pos = 0;
            int start, length;
            LexKind lex;
            while (SqlLexer.Next(text, ref pos, out start, out length, out lex))
                emit(start, length, ClassifySql(text, start, length, lex));
        }

        private static TokenKind ClassifySql(string text, int start, int length, LexKind lex)
        {
            switch (lex)
            {
                case LexKind.LineComment:
                case LexKind.BlockComment: return TokenKind.Comment;
                case LexKind.String: return TokenKind.String;
                case LexKind.Bracketed:
                case LexKind.QuotedIdentifier: return TokenKind.Identifier;
                case LexKind.Number: return TokenKind.Number;
                case LexKind.Operator: return TokenKind.Operator;
                case LexKind.Word:
                    {
                        var word = text.Substring(start, length);
                        if (word[0] == '@') return SqlVocabulary.Functions.Contains(word) ? TokenKind.Function : TokenKind.Variable; // @@ROWCOUNT is a function, @x a variable
                        // LEFT(, RIGHT(, MAX( are calls; LEFT JOIN, NVARCHAR(MAX) keep the keyword colour
                        if (SqlVocabulary.Functions.Contains(word) && SqlText.FollowedByParen(text, start + length)) return TokenKind.Function;
                        if (SqlVocabulary.HighlightKeywords.Contains(word)) return TokenKind.Keyword;
                        return TokenKind.Default;
                    }
                default: return TokenKind.Default;
            }
        }

        // Splits one line of XML into coloured runs. Stateless: a continuation line of a multi-line tag is plain text, a comment or CDATA over several lines only a comment where it opens
        public static List<SyntaxToken> TokenizeXml(string text)
        {
            var runs = new RunBuilder(text);
            if (string.IsNullOrEmpty(text)) return runs.Result;
            var pos = 0;
            var insideTag = false;
            foreach (Match m in XmlTokens.Matches(text))
            {
                if (m.Index > pos) runs.Add(pos, m.Index - pos, TokenKind.Default);
                if (m.Groups["comment"].Success) runs.Add(m.Index, m.Length, TokenKind.Comment);
                else if (m.Groups["pi"].Success) runs.Add(m.Index, m.Length, TokenKind.XmlDelimiter);
                else if (m.Groups["tag"].Success)
                {
                    insideTag = true;
                    var delimLen = m.Value.StartsWith("</", StringComparison.Ordinal) ? 2 : 1;
                    runs.Add(m.Index, delimLen, TokenKind.XmlDelimiter);
                    runs.Add(m.Index + delimLen, m.Length - delimLen, TokenKind.XmlTag);
                }
                else if (m.Groups["close"].Success) { insideTag = false; runs.Add(m.Index, m.Length, TokenKind.XmlDelimiter); }
                else if (m.Groups["attr"].Success) runs.Add(m.Index, m.Length, insideTag ? TokenKind.XmlAttributeName : TokenKind.Default);
                else if (m.Groups["value"].Success) runs.Add(m.Index, m.Length, insideTag ? TokenKind.XmlAttributeValue : TokenKind.Default);
                else if (m.Groups["eq"].Success) runs.Add(m.Index, m.Length, insideTag ? TokenKind.XmlDelimiter : TokenKind.Default);
                else runs.Add(m.Index, m.Length, TokenKind.Default);
                pos = m.Index + m.Length;
            }
            if (pos < text.Length) runs.Add(pos, text.Length - pos, TokenKind.Default);
            return runs.Result;
        }

        // Merges runs into SyntaxTokens: a run of the same kind extends the pending one, so long plain text costs one Substring, not a concatenation per piece
        private sealed class RunBuilder
        {
            private readonly string _text;
            private readonly List<SyntaxToken> _list = new List<SyntaxToken>();
            private int _start, _length;
            private TokenKind _kind;

            public RunBuilder(string text) { _text = text; }

            public void Add(int start, int length, TokenKind kind)
            {
                if (length == 0) return;
                if (_length > 0 && kind == _kind) { _length += length; return; }
                Flush();
                _start = start;
                _length = length;
                _kind = kind;
            }

            private void Flush()
            {
                if (_length == 0) return;
                _list.Add(new SyntaxToken(_text.Substring(_start, _length), _kind));
                _length = 0;
            }

            public List<SyntaxToken> Result { get { Flush(); return _list; } }
        }
    }
}
