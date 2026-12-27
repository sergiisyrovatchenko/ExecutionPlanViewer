using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace ExecutionPlan.Render
{
    // Forward-only JSON writer; its strings are safe inside an HTML script block
    // Debug builds check the structure and throw at the wrong call
    internal sealed class JsonWriter
    {
        private readonly StringBuilder _sb;
        private bool _comma; // Needed before the next key or value

        public JsonWriter(StringBuilder sb) { _sb = sb; _labels = new LabelTable(); }
        // Shares the label table of another writer
        public JsonWriter(StringBuilder sb, JsonWriter labels) { _sb = sb; _labels = labels._labels; }

        public void BeginObject() { CheckOpen(true); Sep(); _sb.Append('{'); _comma = false; }
        public void EndObject() { CheckClose(true); _sb.Append('}'); _comma = true; }
        public void BeginArray() { CheckOpen(false); Sep(); _sb.Append('['); _comma = false; }
        public void EndArray() { CheckClose(false); _sb.Append(']'); _comma = true; }
        public void Key(string name) { CheckKey(); Sep(); AppendString(_sb, name); _sb.Append(':'); _comma = false; }

        public void Null() { CheckValue(); Sep(); _sb.Append("null"); _comma = true; }
        public void Value(string s) { CheckValue(); Sep(); if (s == null) _sb.Append("null"); else AppendString(_sb, s); _comma = true; }
        public void Value(bool b) { CheckValue(); Sep(); _sb.Append(b ? "true" : "false"); _comma = true; }
        public void Value(int i) { CheckValue(); Sep(); _sb.Append(i.ToString(CultureInfo.InvariantCulture)); _comma = true; }

        // NaN and infinity become null
        public void Value(double d, int decimals = 15)
        {
            CheckValue();
            Sep();
            if (double.IsNaN(d) || double.IsInfinity(d)) _sb.Append("null");
            else if (d == Math.Floor(d) && Math.Abs(d) < 1e15) _sb.Append(((long)d).ToString(CultureInfo.InvariantCulture));
            // "R" reads back as the same double: the page's layout must match the application's exactly
            else if (decimals >= 15) _sb.Append(d.ToString("R", CultureInfo.InvariantCulture));
            else _sb.Append(Math.Round(d, decimals).ToString("0." + new string('#', decimals), CultureInfo.InvariantCulture));
            _comma = true;
        }

        public void Value(double? d, int decimals = 15) { if (d.HasValue) Value(d.Value, decimals); else Null(); }

        // Null and false are skipped: a missing key means the same to the page
        public void Prop(string key, string value) { if (value != null) { Key(key); Value(value); } }
        public void Prop(string key, bool value) { if (value) { Key(key); Value(true); } }
        public void Prop(string key, int value) { Key(key); Value(value); }
        public void Prop(string key, double value, int decimals = 15) { Key(key); Value(value, decimals); }
        public void Prop(string key, double? value, int decimals = 15) { if (value.HasValue) { Key(key); Value(value.Value, decimals); } }

        // The callback writes one value per item
        public void Array<T>(IEnumerable<T> items, Action<T> write)
        {
            BeginArray();
            foreach (var item in items) write(item);
            EndArray();
        }

        public void Array<T>(string key, IEnumerable<T> items, Action<T> write) { Key(key); Array(items, write); }

        // Repeating texts are written once and referred to by index
        // Texts are labels as they are, Made are values made from a text (coloured T-SQL)
        private sealed class LabelTable
        {
            public readonly Dictionary<string, int> Texts = new Dictionary<string, int>(StringComparer.Ordinal), Made = new Dictionary<string, int>(StringComparer.Ordinal);
            public readonly StringBuilder Json = new StringBuilder();
            public int Count;
        }
        private readonly LabelTable _labels;

        public void Label(string text) => Label(_labels.Texts, text, null);

        // The callback must write exactly one value and no label, or the table breaks
        public void Label(string text, Action<JsonWriter> write) => Label(_labels.Made, text, write);

        private void Label(Dictionary<string, int> kind, string text, Action<JsonWriter> write)
        {
            if (!kind.TryGetValue(text, out var index))
            {
                index = _labels.Count++;
                kind.Add(text, index);
                var table = new JsonWriter(_labels.Json, this) { _comma = index > 0 };
                if (write == null) table.Value(text); else write(table);
            }
            Value(index);
        }

        public void WriteLabels(string key)
        {
            Key(key);
            BeginArray();
            _sb.Append(_labels.Json);
            EndArray();
        }

        private void Sep() { if (_comma) _sb.Append(','); }

        // '<' is escaped, so "</script>" in a statement cannot end the block
        public static void AppendString(StringBuilder sb, string s)
        {
            sb.Append('"');
            var plain = 0; // Start of the run without escapes
            for (var i = 0; i < s.Length; i++)
            {
                var escaped = Escaped(s[i]);
                if (escaped == null) continue;
                if (i > plain) sb.Append(s, plain, i - plain);
                sb.Append(escaped);
                plain = i + 1;
            }
            if (plain == 0) sb.Append(s); else if (plain < s.Length) sb.Append(s, plain, s.Length - plain);
            sb.Append('"');
        }

        // Null when no escape is needed
        private static string Escaped(char c)
        {
            switch (c)
            {
                case '"': return "\\\"";
                case '\\': return "\\\\";
                case '<': return "\\u003c";
                case '\n': return "\\n";
                case '\r': return "\\r";
                case '\t': return "\\t";
                // These end a line in JavaScript before ES2019
                case '\u2028': return "\\u2028";
                case '\u2029': return "\\u2029";
                default: return c >= ' ' ? null : "\\u" + ((int)c).ToString("x4");
            }
        }

#if DEBUG
        private readonly Stack<bool> _open = new Stack<bool>(); // Open containers; true = object
        private bool _keyPending; // A key is written, its value is due
#endif

        [Conditional("DEBUG")]
        private void CheckOpen(bool isObject)
        {
#if DEBUG
            CheckValue();
            _open.Push(isObject);
#endif
        }

        [Conditional("DEBUG")]
        private void CheckClose(bool isObject)
        {
#if DEBUG
            if (_open.Count == 0 || _open.Peek() != isObject) throw new InvalidOperationException("JsonWriter: End" + (isObject ? "Object" : "Array") + " without the matching Begin.");
            if (_keyPending) throw new InvalidOperationException("JsonWriter: an object is closed while its last key has no value.");
            _open.Pop();
#endif
        }

        [Conditional("DEBUG")]
        private void CheckKey()
        {
#if DEBUG
            if (_open.Count == 0 || !_open.Peek()) throw new InvalidOperationException("JsonWriter: a key belongs inside an object.");
            if (_keyPending) throw new InvalidOperationException("JsonWriter: two keys in a row; the first one has no value.");
            _keyPending = true;
#endif
        }

        [Conditional("DEBUG")]
        private void CheckValue()
        {
#if DEBUG
            if (_open.Count > 0 && _open.Peek() && !_keyPending) throw new InvalidOperationException("JsonWriter: a value inside an object needs its key first.");
            _keyPending = false;
#endif
        }
    }
}
