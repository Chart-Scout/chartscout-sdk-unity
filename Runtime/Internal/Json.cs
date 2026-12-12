using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace ChartScoutSdk
{
    internal enum JsonType { Null, Bool, Number, String, Array, Object }

    /// <summary>A parsed JSON value. Values read from text remember their source, so Raw gives the exact text.</summary>
    internal sealed class JsonValue
    {
        public JsonType Type;
        public bool Bool;
        public double Number;
        public string String;
        public List<JsonValue> Items;
        public Dictionary<string, JsonValue> Members;

        internal string Source;
        internal int Start;
        internal int End;

        /// <summary>The JSON text of this value: as it was received when parsed, else written out.</summary>
        public string Raw
        {
            get { return Source != null ? Source.Substring(Start, End - Start) : JsonWriter.Serialize(this); }
        }

        public JsonValue Get(string key)
        {
            JsonValue v;
            return Type == JsonType.Object && key != null && Members.TryGetValue(key, out v) ? v : null;
        }

        public string GetString(string key)
        {
            var v = Get(key);
            return v != null && v.Type == JsonType.String ? v.String : null;
        }

        public long GetLong(string key, long fallback)
        {
            var v = Get(key);
            if (v == null || v.Type != JsonType.Number || double.IsNaN(v.Number)) return fallback;
            if (v.Number >= long.MaxValue) return long.MaxValue;
            if (v.Number <= long.MinValue) return long.MinValue;
            return (long)v.Number;
        }

        public bool GetBool(string key, bool fallback)
        {
            var v = Get(key);
            return v != null && v.Type == JsonType.Bool ? v.Bool : fallback;
        }

        public List<JsonValue> GetArray(string key)
        {
            var v = Get(key);
            return v != null && v.Type == JsonType.Array ? v.Items : null;
        }

        public static bool DeepEquals(JsonValue a, JsonValue b)
        {
            if (ReferenceEquals(a, b)) return true;
            if (a == null || b == null || a.Type != b.Type) return false;
            switch (a.Type)
            {
                case JsonType.Null: return true;
                case JsonType.Bool: return a.Bool == b.Bool;
                case JsonType.Number: return a.Number.Equals(b.Number);
                case JsonType.String: return string.Equals(a.String, b.String, StringComparison.Ordinal);
                case JsonType.Array:
                    if (a.Items.Count != b.Items.Count) return false;
                    for (int i = 0; i < a.Items.Count; i++)
                        if (!DeepEquals(a.Items[i], b.Items[i])) return false;
                    return true;
                default:
                    if (a.Members.Count != b.Members.Count) return false;
                    foreach (var pair in a.Members)
                    {
                        JsonValue other;
                        if (!b.Members.TryGetValue(pair.Key, out other) || !DeepEquals(pair.Value, other)) return false;
                    }
                    return true;
            }
        }
    }

    /// <summary>A small, strict JSON reader. Throws FormatException on bad input; use TryParse to avoid that.</summary>
    internal static class JsonReader
    {
        const int MaxDepth = 64;

        public static bool TryParse(string text, out JsonValue value)
        {
            value = null;
            if (string.IsNullOrEmpty(text)) return false;
            try
            {
                value = Parse(text);
                return true;
            }
            catch (FormatException)
            {
                return false;
            }
        }

        public static JsonValue Parse(string text)
        {
            if (text == null) throw new FormatException("No JSON");
            int i = 0;
            SkipSpace(text, ref i);
            var value = ReadValue(text, ref i, 0);
            SkipSpace(text, ref i);
            if (i != text.Length) throw Error("Text after the JSON value", i);
            return value;
        }

        static JsonValue ReadValue(string s, ref int i, int depth)
        {
            if (depth > MaxDepth) throw Error("Nested too deeply", i);
            if (i >= s.Length) throw Error("Unexpected end", i);
            int start = i;
            JsonValue v;
            char c = s[i];
            switch (c)
            {
                case '{': v = ReadObject(s, ref i, depth); break;
                case '[': v = ReadArray(s, ref i, depth); break;
                case '"': v = new JsonValue { Type = JsonType.String, String = ReadString(s, ref i) }; break;
                case 't': Expect(s, ref i, "true"); v = new JsonValue { Type = JsonType.Bool, Bool = true }; break;
                case 'f': Expect(s, ref i, "false"); v = new JsonValue { Type = JsonType.Bool, Bool = false }; break;
                case 'n': Expect(s, ref i, "null"); v = new JsonValue { Type = JsonType.Null }; break;
                default:
                    if (c == '-' || (c >= '0' && c <= '9')) { v = ReadNumber(s, ref i); break; }
                    throw Error("Unexpected character", i);
            }
            v.Source = s;
            v.Start = start;
            v.End = i;
            return v;
        }

        static JsonValue ReadObject(string s, ref int i, int depth)
        {
            var members = new Dictionary<string, JsonValue>(StringComparer.Ordinal);
            i++; // {
            SkipSpace(s, ref i);
            if (i < s.Length && s[i] == '}') { i++; return new JsonValue { Type = JsonType.Object, Members = members }; }
            while (true)
            {
                SkipSpace(s, ref i);
                if (i >= s.Length || s[i] != '"') throw Error("Expected a name", i);
                string name = ReadString(s, ref i);
                SkipSpace(s, ref i);
                if (i >= s.Length || s[i] != ':') throw Error("Expected ':'", i);
                i++;
                SkipSpace(s, ref i);
                members[name] = ReadValue(s, ref i, depth + 1);
                SkipSpace(s, ref i);
                if (i >= s.Length) throw Error("Unexpected end", i);
                if (s[i] == ',') { i++; continue; }
                if (s[i] == '}') { i++; break; }
                throw Error("Expected ',' or '}'", i);
            }
            return new JsonValue { Type = JsonType.Object, Members = members };
        }

        static JsonValue ReadArray(string s, ref int i, int depth)
        {
            var items = new List<JsonValue>();
            i++; // [
            SkipSpace(s, ref i);
            if (i < s.Length && s[i] == ']') { i++; return new JsonValue { Type = JsonType.Array, Items = items }; }
            while (true)
            {
                SkipSpace(s, ref i);
                items.Add(ReadValue(s, ref i, depth + 1));
                SkipSpace(s, ref i);
                if (i >= s.Length) throw Error("Unexpected end", i);
                if (s[i] == ',') { i++; continue; }
                if (s[i] == ']') { i++; break; }
                throw Error("Expected ',' or ']'", i);
            }
            return new JsonValue { Type = JsonType.Array, Items = items };
        }

        static string ReadString(string s, ref int i)
        {
            i++; // opening quote
            StringBuilder sb = null;
            int runStart = i;
            while (true)
            {
                if (i >= s.Length) throw Error("Unterminated string", i);
                char c = s[i];
                if (c == '"')
                {
                    string result = sb == null ? s.Substring(runStart, i - runStart) : sb.Append(s, runStart, i - runStart).ToString();
                    i++;
                    return result;
                }
                if (c == '\\')
                {
                    if (sb == null) sb = new StringBuilder();
                    sb.Append(s, runStart, i - runStart);
                    i++;
                    if (i >= s.Length) throw Error("Unterminated string", i);
                    char e = s[i];
                    switch (e)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u':
                            if (i + 4 >= s.Length) throw Error("Bad \\u escape", i);
                            int code = 0;
                            for (int k = 1; k <= 4; k++)
                            {
                                int h = Hex(s[i + k]);
                                if (h < 0) throw Error("Bad \\u escape", i);
                                code = code * 16 + h;
                            }
                            sb.Append((char)code);
                            i += 4;
                            break;
                        default: throw Error("Bad escape", i);
                    }
                    i++;
                    runStart = i;
                    continue;
                }
                if (c < ' ') throw Error("Control character in string", i);
                i++;
            }
        }

        static JsonValue ReadNumber(string s, ref int i)
        {
            int start = i;
            if (s[i] == '-') i++;
            int digits = Digits(s, ref i);
            if (digits == 0) throw Error("Bad number", start);
            if (i < s.Length && s[i] == '.')
            {
                i++;
                if (Digits(s, ref i) == 0) throw Error("Bad number", start);
            }
            if (i < s.Length && (s[i] == 'e' || s[i] == 'E'))
            {
                i++;
                if (i < s.Length && (s[i] == '+' || s[i] == '-')) i++;
                if (Digits(s, ref i) == 0) throw Error("Bad number", start);
            }
            double d;
            if (!double.TryParse(s.Substring(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture, out d)
                || double.IsInfinity(d) || double.IsNaN(d))
                throw Error("Bad number", start);
            return new JsonValue { Type = JsonType.Number, Number = d };
        }

        static int Digits(string s, ref int i)
        {
            int n = 0;
            while (i < s.Length && s[i] >= '0' && s[i] <= '9') { i++; n++; }
            return n;
        }

        static void Expect(string s, ref int i, string word)
        {
            if (string.CompareOrdinal(s, i, word, 0, word.Length) != 0) throw Error("Unexpected word", i);
            i += word.Length;
        }

        static void SkipSpace(string s, ref int i)
        {
            while (i < s.Length && (s[i] == ' ' || s[i] == '\t' || s[i] == '\n' || s[i] == '\r')) i++;
        }

        static int Hex(char c)
        {
            if (c >= '0' && c <= '9') return c - '0';
            if (c >= 'a' && c <= 'f') return c - 'a' + 10;
            if (c >= 'A' && c <= 'F') return c - 'A' + 10;
            return -1;
        }

        static FormatException Error(string what, int at)
        {
            return new FormatException("JSON: " + what + " at " + at.ToString(CultureInfo.InvariantCulture));
        }
    }

    /// <summary>A small JSON writer. Commas are placed for you; numbers are always written the invariant way.</summary>
    internal sealed class JsonWriter
    {
        readonly StringBuilder sb;
        readonly Stack<bool> outer = new Stack<bool>();
        bool first = true;
        bool afterName;

        public JsonWriter() : this(new StringBuilder(256)) { }

        public JsonWriter(StringBuilder sb) { this.sb = sb; }

        public override string ToString() { return sb.ToString(); }

        public JsonWriter BeginObject() { BeforeValue(); sb.Append('{'); outer.Push(first); first = true; return this; }

        public JsonWriter EndObject() { sb.Append('}'); first = outer.Pop(); return this; }

        public JsonWriter BeginArray() { BeforeValue(); sb.Append('['); outer.Push(first); first = true; return this; }

        public JsonWriter EndArray() { sb.Append(']'); first = outer.Pop(); return this; }

        public JsonWriter Name(string name)
        {
            BeforeValue();
            WriteString(sb, name);
            sb.Append(':');
            afterName = true;
            return this;
        }

        public JsonWriter Value(string value)
        {
            BeforeValue();
            if (value == null) sb.Append("null");
            else WriteString(sb, value);
            return this;
        }

        public JsonWriter Value(long value)
        {
            BeforeValue();
            sb.Append(value.ToString(CultureInfo.InvariantCulture));
            return this;
        }

        public JsonWriter Value(double value)
        {
            BeforeValue();
            WriteNumber(sb, value);
            return this;
        }

        public JsonWriter Value(bool value)
        {
            BeforeValue();
            sb.Append(value ? "true" : "false");
            return this;
        }

        public JsonWriter Null()
        {
            BeforeValue();
            sb.Append("null");
            return this;
        }

        /// <summary>Writes text that is already JSON.</summary>
        public JsonWriter RawValue(string json)
        {
            BeforeValue();
            sb.Append(json);
            return this;
        }

        public JsonWriter Prop(string name, string value) { return Name(name).Value(value); }

        public JsonWriter Prop(string name, long value) { return Name(name).Value(value); }

        public JsonWriter Prop(string name, bool value) { return Name(name).Value(value); }

        public JsonWriter Value(JsonValue v)
        {
            if (v == null) return Null();
            switch (v.Type)
            {
                case JsonType.Bool: return Value(v.Bool);
                case JsonType.Number: return Value(v.Number);
                case JsonType.String: return Value(v.String);
                case JsonType.Array:
                    BeginArray();
                    foreach (var item in v.Items) Value(item);
                    return EndArray();
                case JsonType.Object:
                    BeginObject();
                    foreach (var pair in v.Members) Name(pair.Key).Value(pair.Value);
                    return EndObject();
                default: return Null();
            }
        }

        public static string Serialize(JsonValue v)
        {
            return new JsonWriter().Value(v).ToString();
        }

        void BeforeValue()
        {
            if (afterName) { afterName = false; return; }
            if (outer.Count == 0) return;
            if (!first) sb.Append(',');
            first = false;
        }

        public static void WriteNumber(StringBuilder sb, double d)
        {
            if (double.IsNaN(d) || double.IsInfinity(d)) { sb.Append('0'); return; }
            if (d == Math.Floor(d) && Math.Abs(d) < 1e15) { sb.Append(((long)d).ToString(CultureInfo.InvariantCulture)); return; }
            sb.Append(d.ToString("R", CultureInfo.InvariantCulture));
        }

        public static void WriteString(StringBuilder sb, string s)
        {
            sb.Append('"');
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                switch (c)
                {
                    case '"': sb.Append("\\\""); continue;
                    case '\\': sb.Append("\\\\"); continue;
                    case '\n': sb.Append("\\n"); continue;
                    case '\r': sb.Append("\\r"); continue;
                    case '\t': sb.Append("\\t"); continue;
                    case '\b': sb.Append("\\b"); continue;
                    case '\f': sb.Append("\\f"); continue;
                }
                if (c < ' ')
                {
                    sb.Append("\\u00").Append(((int)c).ToString("x2", CultureInfo.InvariantCulture));
                }
                else if (char.IsHighSurrogate(c))
                {
                    if (i + 1 < s.Length && char.IsLowSurrogate(s[i + 1])) { sb.Append(c).Append(s[i + 1]); i++; }
                    else sb.Append('�');
                }
                else if (char.IsLowSurrogate(c))
                {
                    sb.Append('�');
                }
                else
                {
                    sb.Append(c);
                }
            }
            sb.Append('"');
        }
    }
}
