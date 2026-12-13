using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace KaohsiungSim.Core
{
    /// <summary>
    /// 極簡 JSON 解析器。理由：資料格式含 dictionary（directions/tags/counts）、
    /// 巢狀陣列（path_local_xz、points、rings）與 null（height_m/levels/osm_ref），
    /// Unity 內建 JsonUtility 無法解析這些結構；Packages/manifest 未含 Newtonsoft，
    /// 依「不引用不存在的套件」原則自寫。僅支援標準 JSON（物件/陣列/字串/數字/true/false/null）。
    /// </summary>
    public sealed class JsonValue
    {
        public enum Kind { Null, Bool, Number, String, Array, Object }

        public Kind Type = Kind.Null;
        public bool Bool;
        public double Number;
        public string Str;
        public List<JsonValue> Items;
        public Dictionary<string, JsonValue> Fields;

        public bool IsNull { get { return Type == Kind.Null; } }

        public JsonValue Get(string key)
        {
            JsonValue v;
            if (Type == Kind.Object && Fields != null && Fields.TryGetValue(key, out v)) return v;
            return null;
        }

        public string GetString(string key, string fallback = null)
        {
            JsonValue v = Get(key);
            return (v != null && v.Type == Kind.String) ? v.Str : fallback;
        }

        public double GetNumber(string key, double fallback = 0.0)
        {
            JsonValue v = Get(key);
            return (v != null && v.Type == Kind.Number) ? v.Number : fallback;
        }

        public bool HasNumber(string key)
        {
            JsonValue v = Get(key);
            return v != null && v.Type == Kind.Number;
        }

        public bool GetBool(string key, bool fallback = false)
        {
            JsonValue v = Get(key);
            return (v != null && v.Type == Kind.Bool) ? v.Bool : fallback;
        }

        public List<JsonValue> GetArray(string key)
        {
            JsonValue v = Get(key);
            return (v != null && v.Type == Kind.Array) ? v.Items : null;
        }

        /// <summary>把 tags 物件攤平成 string->string（值非字串者以原始文字表示）。</summary>
        public Dictionary<string, string> GetStringMap(string key)
        {
            var map = new Dictionary<string, string>();
            JsonValue v = Get(key);
            if (v == null || v.Type != Kind.Object || v.Fields == null) return map;
            foreach (KeyValuePair<string, JsonValue> kv in v.Fields)
            {
                if (kv.Value.Type == Kind.String) map[kv.Key] = kv.Value.Str;
                else if (kv.Value.Type == Kind.Number)
                    map[kv.Key] = kv.Value.Number.ToString(CultureInfo.InvariantCulture);
                else if (kv.Value.Type == Kind.Bool) map[kv.Key] = kv.Value.Bool ? "true" : "false";
            }
            return map;
        }
    }

    public static class JsonMini
    {
        public static JsonValue Parse(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            var p = new Parser(text);
            JsonValue v = p.ParseValue();
            p.SkipWs();
            return v;
        }

        sealed class Parser
        {
            readonly string s;
            int i;
            public Parser(string text) { s = text; i = 0; }

            public void SkipWs()
            {
                while (i < s.Length && (s[i] == ' ' || s[i] == '\t' || s[i] == '\n' || s[i] == '\r')) i++;
            }

            public JsonValue ParseValue()
            {
                SkipWs();
                if (i >= s.Length) return new JsonValue();
                char c = s[i];
                if (c == '{') return ParseObject();
                if (c == '[') return ParseArray();
                if (c == '"') return new JsonValue { Type = JsonValue.Kind.String, Str = ParseString() };
                if (c == 't') { Expect("true"); return new JsonValue { Type = JsonValue.Kind.Bool, Bool = true }; }
                if (c == 'f') { Expect("false"); return new JsonValue { Type = JsonValue.Kind.Bool, Bool = false }; }
                if (c == 'n') { Expect("null"); return new JsonValue(); }
                return ParseNumber();
            }

            void Expect(string literal)
            {
                if (i + literal.Length <= s.Length &&
                    string.CompareOrdinal(s, i, literal, 0, literal.Length) == 0)
                    i += literal.Length;
                else
                    throw new System.FormatException("JSON: expected " + literal + " at " + i);
            }

            JsonValue ParseObject()
            {
                var v = new JsonValue { Type = JsonValue.Kind.Object, Fields = new Dictionary<string, JsonValue>() };
                i++; // {
                SkipWs();
                if (i < s.Length && s[i] == '}') { i++; return v; }
                while (i < s.Length)
                {
                    SkipWs();
                    string key = ParseString();
                    SkipWs();
                    if (i < s.Length && s[i] == ':') i++;
                    v.Fields[key] = ParseValue();
                    SkipWs();
                    if (i < s.Length && s[i] == ',') { i++; continue; }
                    if (i < s.Length && s[i] == '}') { i++; break; }
                    break;
                }
                return v;
            }

            JsonValue ParseArray()
            {
                var v = new JsonValue { Type = JsonValue.Kind.Array, Items = new List<JsonValue>() };
                i++; // [
                SkipWs();
                if (i < s.Length && s[i] == ']') { i++; return v; }
                while (i < s.Length)
                {
                    v.Items.Add(ParseValue());
                    SkipWs();
                    if (i < s.Length && s[i] == ',') { i++; continue; }
                    if (i < s.Length && s[i] == ']') { i++; break; }
                    break;
                }
                return v;
            }

            string ParseString()
            {
                var sb = new StringBuilder();
                i++; // opening quote
                while (i < s.Length)
                {
                    char c = s[i++];
                    if (c == '"') break;
                    if (c == '\\' && i < s.Length)
                    {
                        char e = s[i++];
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
                                if (i + 4 <= s.Length)
                                {
                                    int code = int.Parse(s.Substring(i, 4),
                                        NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                                    i += 4;
                                    // surrogate pair
                                    if (code >= 0xD800 && code <= 0xDBFF && i + 6 <= s.Length
                                        && s[i] == '\\' && s[i + 1] == 'u')
                                    {
                                        int lo = int.Parse(s.Substring(i + 2, 4),
                                            NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                                        if (lo >= 0xDC00 && lo <= 0xDFFF)
                                        {
                                            i += 6;
                                            sb.Append(char.ConvertFromUtf32(
                                                0x10000 + ((code - 0xD800) << 10) + (lo - 0xDC00)));
                                            break;
                                        }
                                    }
                                    sb.Append((char)code);
                                }
                                break;
                            default: sb.Append(e); break;
                        }
                    }
                    else sb.Append(c);
                }
                return sb.ToString();
            }

            JsonValue ParseNumber()
            {
                int start = i;
                while (i < s.Length && "-+0123456789.eE".IndexOf(s[i]) >= 0) i++;
                double d = 0.0;
                if (i > start)
                    double.TryParse(s.Substring(start, i - start),
                        NumberStyles.Float, CultureInfo.InvariantCulture, out d);
                return new JsonValue { Type = JsonValue.Kind.Number, Number = d };
            }
        }
    }
}
