using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using ExecutionPlan.Core;
using ExecutionPlan.Core.Text;

namespace ExecutionPlan.Viewer
{
    // Highlighted text as RTF for a RichTextBox, built in one shot from the SqlSyntax runs (orders of magnitude faster
    // than colouring selections). The colour table is the palette in TokenKind order (colour N is kind N - 1); the font
    // is the host's for code
    public static class SyntaxRtf
    {
        #region Limits

        // Above this many characters of plain ASCII a host should show the text uncoloured. A RichTextBox parses the
        // RTF, so its size is the real limit: use FitsHighlightLimit, which weighs characters outside ASCII (each a
        // seven-character \uNNNN? escape)
        public const int MaxHighlightLength = 6 * 1024 * 1024;

        // RTF characters per ASCII character of T-SQL, measured on Samples\Query_01.sql and Query_02.sql (1.80 and
        // 2.01: colour switches and \par)
        private const double AsciiRtfFactor = 1.85;
        // RTF characters per character outside ASCII: backslash, "u", four digits, "?" (U+8000 and above: a negative
        // code, as long)
        private const int UnicodeRtfLength = 7;
        // The header (font table, colour table) plus the closing brace
        private const int HeaderRtfLength = 512;
        // The RTF an all-ASCII text of MaxHighlightLength characters takes: the budget every text is measured against
        private static readonly long MaxRtfLength = (long)(MaxHighlightLength * AsciiRtfFactor) + HeaderRtfLength;

        // Size of the RTF ToRtf would build, estimated in one pass (ASCII at AsciiRtfFactor, else UnicodeRtfLength): a
        // 6 MB Cyrillic script gives 30-40 MB, an ASCII one 11 MB. int.MaxValue when it does not fit an int
        public static int EstimatedRtfLength(string text)
        {
            if (string.IsNullOrEmpty(text)) return HeaderRtfLength;
            long ascii = 0, other = 0;
            foreach (var c in text)
            {
                if (c < 0x80) ascii++;
                else other++;
            }
            var estimate = (long)(ascii * AsciiRtfFactor) + other * UnicodeRtfLength + HeaderRtfLength;
            return estimate > int.MaxValue ? int.MaxValue : (int)estimate;
        }

        // True when it can be coloured: its estimated RTF is within that of MaxHighlightLength ASCII characters
        public static bool FitsHighlightLimit(string text) => EstimatedRtfLength(text) <= MaxRtfLength;

        #endregion

        #region Writing RTF

        // The font: the theme's code font (Theme.CodeFont, Theme.CodeSize) unless given
        public static string ToRtf(string text, SyntaxLanguage language, string fontName = null, float fontSizePoints = 0, SyntaxPalette palette = null) =>
            Write(text, language, fontName, fontSizePoints, palette).ToString();

        // The same RTF as a stream for RichTextBox.LoadFile, never one string: a 6 MB script is 11 MB of RTF, and the
        // StringBuilder, its string and the Rtf setter's bytes were 58 MB on the large object heap; the setter also
        // read the box's old RTF out to compare
        public static Stream ToRtfStream(string text, SyntaxLanguage language, string fontName = null, float fontSizePoints = 0, SyntaxPalette palette = null) =>
            Write(text, language, fontName, fontSizePoints, palette);

        private static RtfBuffer Write(string text, SyntaxLanguage language, string fontName, float fontSizePoints, SyntaxPalette palette)
        {
            text = text ?? "";
            fontName = fontName ?? Theme.CodeFont.Name;
            if (fontSizePoints <= 0) fontSizePoints = Theme.CodeSize.Points;
            palette = palette ?? SyntaxPalette.SsmsLight;
            var sb = new RtfBuffer();
            sb.Append(@"{\rtf1\ansi\ansicpg1252\deff0\uc1{\fonttbl{\f0\fmodern\fcharset0 ").Append(FontNameForRtf(fontName)).Append(";}}");
            sb.Append(@"{\colortbl ;");
            for (var i = 0; i < palette.Count; i++)
            {
                var c = palette[(TokenKind)i];
                sb.Append(@"\red").Append(SyntaxPalette.Red(c)).Append(@"\green").Append(SyntaxPalette.Green(c)).Append(@"\blue").Append(SyntaxPalette.Blue(c)).Append(';');
            }
            sb.Append('}');
            sb.Append(@"\f0\fs").Append((int)Math.Round(fontSizePoints * 2)).Append(@"\cf1 ");

            if (language == SyntaxLanguage.Sql)
            {
                var currentCf = 1;
                SqlSyntax.ScanSql(text, (start, length, kind) =>
                {
                    // White space shows no colour, so it stays in the current one: switching to the default for every
                    // blank made 40 % more runs, and RTF load time grows with the square of the runs (300,000
                    // characters of T-SQL: 3.2 s, 1.6 s without the switches)
                    var cf = (int)kind + 1;
                    if (cf != currentCf && !IsBlank(text, start, length)) { sb.Append(@"\cf").Append(cf).Append(' '); currentCf = cf; }
                    AppendEscaped(sb, text, start, length);
                });
            }
            else AppendEscaped(sb, text, 0, text.Length);

            sb.Append('}');
            return sb;
        }

        // Font name as it can sit in the font table: control characters escaped, the ";" that would end the entry dropped
        private static string FontNameForRtf(string fontName)
        {
            var name = string.IsNullOrEmpty(fontName) ? "Consolas" : fontName;
            var sb = new StringBuilder(name.Length);
            foreach (var c in name)
            {
                if (c == '\\' || c == '{' || c == '}') sb.Append('\\').Append(c);
                else if (c == ';') continue;
                else if (c < 0x80) sb.Append(c);
                else sb.Append(@"\u").Append(((short)c).ToString(CultureInfo.InvariantCulture)).Append('?');
            }
            return sb.ToString();
        }

        private static bool IsBlank(string text, int start, int length)
        {
            for (var i = start; i < start + length; i++)
                if (!char.IsWhiteSpace(text[i])) return false;
            return true;
        }

        private static void AppendEscaped(RtfBuffer sb, string text, int start, int length)
        {
            var end = start + length;
            for (var i = start; i < end; i++)
            {
                var c = text[i];
                switch (c)
                {
                    case '\\': sb.Append(@"\\"); break;
                    case '{': sb.Append(@"\{"); break;
                    case '}': sb.Append(@"\}"); break;
                    case '\r':
                        if (i + 1 < text.Length && text[i + 1] == '\n') break; // \n emits the paragraph
                        goto case '\n';
                    case '\n': sb.Append(@"\par").Append('\n'); break;
                    case '\t': sb.Append(@"\tab "); break;
                    default:
                        if (c < 0x80) sb.Append(c);
                        else sb.Append(@"\u").Append((short)c).Append('?');
                        break;
                }
            }
        }

        #endregion

        #region Buffer

        // RTF as it is written: ASCII bytes (the rest is escaped) in blocks below the large object heap's 85,000; read
        // back as a stream (RichTextBox.LoadFile) or one string (ToRtf)
        private sealed class RtfBuffer : Stream
        {
            private const int BlockSize = 64 * 1024;
            private readonly List<byte[]> _blocks = new List<byte[]>();
            private byte[] _block;
            private int _used = BlockSize;
            private long _length, _position;

            public RtfBuffer Append(char c)
            {
                if (_used == BlockSize)
                {
                    _blocks.Add(_block = new byte[BlockSize]);
                    _used = 0;
                }
                _block[_used++] = (byte)c;
                _length++;
                return this;
            }

            public RtfBuffer Append(string s)
            {
                foreach (var c in s) Append(c);
                return this;
            }

            // Digits without a string for each: a colour switch of every token, an escape of every non-ASCII character
            public RtfBuffer Append(int n)
            {
                if (n < 0)
                {
                    Append('-');
                    if (n == int.MinValue) return Append("2147483648");
                    n = -n;
                }
                var div = 1;
                while (n / div >= 10) div *= 10;
                for (; div > 0; div /= 10) Append((char)('0' + n / div % 10));
                return this;
            }

            public override string ToString()
            {
                var sb = new StringBuilder((int)_length);
                for (var b = 0; b < _blocks.Count; b++)
                    sb.Append(Encoding.ASCII.GetString(_blocks[b], 0, b < _blocks.Count - 1 ? BlockSize : _used));
                return sb.ToString();
            }

            public override bool CanRead => true;
            public override bool CanSeek => true;
            public override bool CanWrite => false;
            public override long Length => _length;

            public override long Position
            {
                get => _position;
                set => _position = Math.Max(0, Math.Min(_length, value));
            }

            public override int Read(byte[] buffer, int offset, int count)
            {
                var read = 0;
                while (read < count && _position < _length)
                {
                    int block = (int)(_position / BlockSize), at = (int)(_position % BlockSize);
                    var n = (int)Math.Min(Math.Min(count - read, BlockSize - at), _length - _position);
                    Buffer.BlockCopy(_blocks[block], at, buffer, offset + read, n);
                    read += n;
                    _position += n;
                }
                return read;
            }

            public override long Seek(long offset, SeekOrigin origin) =>
                Position = (origin == SeekOrigin.Begin ? 0 : origin == SeekOrigin.Current ? _position : _length) + offset;

            public override void Flush() { }
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        }

        #endregion
    }
}
