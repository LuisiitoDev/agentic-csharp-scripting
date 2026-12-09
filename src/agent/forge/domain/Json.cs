using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;

static class Json
{
    // Python raises RecursionError near 1000 levels; a reader that refuses deeper input is equivalent for the engine.
    const int MaxDepth = 900;

    // json.loads: the whole text must be one value.
    public static object Parse(string text)
    {
        int pos = 0;
        var value = ParseAt(text, ref pos);
        SkipWhitespace(text, ref pos);
        if (pos != text.Length) throw new JsonError("Extra data");
        return value;
    }

    // json.JSONDecoder.raw_decode: one value starting at pos (after optional whitespace); pos moves past it.
    public static object ParseAt(string text, ref int pos)
    {
        return ParseValue(text, ref pos, 0);
    }

    static void SkipWhitespace(string text, ref int pos)
    {
        while (pos < text.Length && (text[pos] == ' ' || text[pos] == '\t' || text[pos] == '\n' || text[pos] == '\r')) pos++;
    }

    static object ParseValue(string text, ref int pos, int depth)
    {
        if (depth > MaxDepth) throw new JsonError("nested too deep");
        SkipWhitespace(text, ref pos);
        if (pos >= text.Length) throw new JsonError("Expecting value");
        char c = text[pos];
        switch (c)
        {
            case '{': return ParseObject(text, ref pos, depth);
            case '[': return ParseArray(text, ref pos, depth);
            case '"': return ParseString(text, ref pos);
            case 't': ExpectLiteral(text, ref pos, "true"); return true;
            case 'f': ExpectLiteral(text, ref pos, "false"); return false;
            case 'n': ExpectLiteral(text, ref pos, "null"); return null;
            default:
                if (c == '-' || (c >= '0' && c <= '9')) return ParseNumber(text, ref pos);
                // NaN, Infinity and -Infinity are refused, as the Python readers refuse them (parse_constant).
                throw new JsonError("Expecting value");
        }
    }

    static void ExpectLiteral(string text, ref int pos, string literal)
    {
        if (string.CompareOrdinal(text, pos, literal, 0, literal.Length) != 0) throw new JsonError("Expecting value");
        pos += literal.Length;
    }

    static JObject ParseObject(string text, ref int pos, int depth)
    {
        var obj = new JObject();
        pos++; // {
        SkipWhitespace(text, ref pos);
        if (pos < text.Length && text[pos] == '}')
        {
            pos++;
            return obj;
        }
        while (true)
        {
            SkipWhitespace(text, ref pos);
            if (pos >= text.Length || text[pos] != '"') throw new JsonError("Expecting property name enclosed in double quotes");
            string name = ParseString(text, ref pos);
            SkipWhitespace(text, ref pos);
            if (pos >= text.Length || text[pos] != ':') throw new JsonError("Expecting ':' delimiter");
            pos++;
            obj.Add(name, ParseValue(text, ref pos, depth + 1));
            SkipWhitespace(text, ref pos);
            if (pos < text.Length && text[pos] == ',')
            {
                pos++;
                continue;
            }
            if (pos < text.Length && text[pos] == '}')
            {
                pos++;
                return obj;
            }
            throw new JsonError("Expecting ',' delimiter");
        }
    }

    static List<object> ParseArray(string text, ref int pos, int depth)
    {
        var items = new List<object>();
        pos++; // [
        SkipWhitespace(text, ref pos);
        if (pos < text.Length && text[pos] == ']')
        {
            pos++;
            return items;
        }
        while (true)
        {
            items.Add(ParseValue(text, ref pos, depth + 1));
            SkipWhitespace(text, ref pos);
            if (pos < text.Length && text[pos] == ',')
            {
                pos++;
                continue;
            }
            if (pos < text.Length && text[pos] == ']')
            {
                pos++;
                return items;
            }
            throw new JsonError("Expecting ',' delimiter");
        }
    }

    static string ParseString(string text, ref int pos)
    {
        pos++; // opening quote
        var sb = new StringBuilder();
        while (true)
        {
            if (pos >= text.Length) throw new JsonError("Unterminated string");
            char c = text[pos];
            if (c == '"')
            {
                pos++;
                return sb.ToString();
            }
            if (c < 0x20) throw new JsonError("Invalid control character");
            if (c != '\\')
            {
                sb.Append(c);
                pos++;
                continue;
            }
            if (pos + 1 >= text.Length) throw new JsonError("Unterminated string");
            char e = text[pos + 1];
            pos += 2;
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
                    if (pos + 4 > text.Length || !IsHex4(text, pos)) throw new JsonError("Invalid \\uXXXX escape");
                    sb.Append((char)int.Parse(text.AsSpan(pos, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                    pos += 4;
                    break;
                default:
                    throw new JsonError("Invalid \\escape");
            }
        }
    }

    static bool IsHex4(string text, int pos)
    {
        for (int i = pos; i < pos + 4; i++)
        {
            char c = text[i];
            bool hex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
            if (!hex) return false;
        }
        return true;
    }

    static JNumber ParseNumber(string text, ref int pos)
    {
        int start = pos;
        if (text[pos] == '-') pos++;
        if (pos >= text.Length || !char.IsAsciiDigit(text[pos])) throw new JsonError("Expecting value");
        if (text[pos] == '0') pos++;
        else while (pos < text.Length && char.IsAsciiDigit(text[pos])) pos++;

        bool isInteger = true;
        if (pos + 1 < text.Length && text[pos] == '.' && char.IsAsciiDigit(text[pos + 1]))
        {
            isInteger = false;
            pos++;
            while (pos < text.Length && char.IsAsciiDigit(text[pos])) pos++;
        }
        if (pos < text.Length && (text[pos] == 'e' || text[pos] == 'E'))
        {
            int save = pos;
            pos++;
            if (pos < text.Length && (text[pos] == '+' || text[pos] == '-')) pos++;
            if (pos < text.Length && char.IsAsciiDigit(text[pos]))
            {
                isInteger = false;
                while (pos < text.Length && char.IsAsciiDigit(text[pos])) pos++;
            }
            else pos = save;
        }

        string raw = text.Substring(start, pos - start);
        if (isInteger) return new JNumber { IsInteger = true, Integer = BigInteger.Parse(raw, CultureInfo.InvariantCulture), Raw = raw };
        return new JNumber { IsInteger = false, Real = double.Parse(raw, NumberStyles.Float, CultureInfo.InvariantCulture), Raw = raw };
    }

    // json.dumps(value, separators, ensure_ascii). The defaults are Python's: ", " and ": ", non-ASCII escaped.
    public static string Dumps(object value, string itemSeparator = ", ", string keySeparator = ": ", bool ensureAscii = true)
    {
        var sb = new StringBuilder();
        Write(sb, value, itemSeparator, keySeparator, ensureAscii);
        return sb.ToString();
    }

    static void Write(StringBuilder sb, object value, string itemSep, string keySep, bool ensureAscii)
    {
        switch (value)
        {
            case null: sb.Append("null"); break;
            case bool b: sb.Append(b ? "true" : "false"); break;
            case string s: WriteString(sb, s, ensureAscii); break;
            case JNumber n: sb.Append(n.IsInteger ? n.Integer.ToString(CultureInfo.InvariantCulture) : PyFloat(n.Real)); break;
            case BigInteger big: sb.Append(big.ToString(CultureInfo.InvariantCulture)); break;
            case int i: sb.Append(i.ToString(CultureInfo.InvariantCulture)); break;
            case long l: sb.Append(l.ToString(CultureInfo.InvariantCulture)); break;
            case JObject obj:
                sb.Append('{');
                bool first = true;
                foreach (var pair in obj.Items)
                {
                    if (!first) sb.Append(itemSep);
                    first = false;
                    WriteString(sb, pair.Key, ensureAscii);
                    sb.Append(keySep);
                    Write(sb, pair.Value, itemSep, keySep, ensureAscii);
                }
                sb.Append('}');
                break;
            case System.Collections.IEnumerable list:
                sb.Append('[');
                bool firstItem = true;
                foreach (var item in list)
                {
                    if (!firstItem) sb.Append(itemSep);
                    firstItem = false;
                    Write(sb, item, itemSep, keySep, ensureAscii);
                }
                sb.Append(']');
                break;
            default:
                throw new InvalidOperationException("not a JSON value: " + value.GetType().Name);
        }
    }

    // repr() of a Python float: an integral value keeps ".0". Exponent forms may differ from Python's.
    static string PyFloat(double d)
    {
        string text = d.ToString("R", CultureInfo.InvariantCulture);
        return text.IndexOfAny(new[] { '.', 'E', 'N', 'I' }) >= 0 ? text : text + ".0";
    }

    static void WriteString(StringBuilder sb, string s, bool ensureAscii)
    {
        sb.Append('"');
        foreach (char c in s)
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                case '\b': sb.Append("\\b"); break;
                case '\f': sb.Append("\\f"); break;
                default:
                    if (c < 0x20 || (ensureAscii && c > 0x7e)) sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    else sb.Append(c);
                    break;
            }
        }
        sb.Append('"');
    }
}
