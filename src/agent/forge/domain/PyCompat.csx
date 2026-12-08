// Python-compatible text helpers. The forge scripts were written in Python; the rules below reproduce the exact
// behaviour the engine depends on: str.splitlines() boundaries, str.strip() and str.split() whitespace, the \s class
// of Python regexes, repr() of strings, code-point lengths, and the newline translation of text-mode reads.
// Pure: no IO.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

static class PyCompat
{
    // Python's \s for str patterns is str.isspace(): .NET's \s plus the file, group, record and unit separators.
    public const string SpaceClassBody = "\\s\\x1c-\\x1f";
    public const string Space = "[" + SpaceClassBody + "]";
    public const string NonSpace = "[^" + SpaceClassBody + "]";

    public static bool IsSpace(char c) => char.IsWhiteSpace(c) || (c >= '\x1c' && c <= '\x1f');

    // str.strip() with no arguments.
    public static string Strip(string s)
    {
        int start = 0, end = s.Length;
        while (start < end && IsSpace(s[start])) start++;
        while (end > start && IsSpace(s[end - 1])) end--;
        return s.Substring(start, end - start);
    }

    // str.split() with no arguments: runs of whitespace separate, empty pieces are dropped.
    public static List<string> SplitWhitespace(string s)
    {
        var parts = new List<string>();
        var current = new StringBuilder();
        foreach (var c in s)
        {
            if (IsSpace(c))
            {
                if (current.Length > 0) parts.Add(current.ToString());
                current.Clear();
            }
            else current.Append(c);
        }
        if (current.Length > 0) parts.Add(current.ToString());
        return parts;
    }

    static bool IsLineBoundary(char c) =>
        c == '\n' || c == '\r' || c == '\v' || c == '\f' || (c >= '\x1c' && c <= '\x1e') || c == '\x85' || c == '\u2028' || c == '\u2029';

    // str.splitlines(keepends). Splits on more than "\n": see the comments in the callers for why that matters.
    public static List<string> SplitLines(string text, bool keepEnds = false)
    {
        var lines = new List<string>();
        int start = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (!IsLineBoundary(text[i])) continue;
            int end = i + 1;
            if (text[i] == '\r' && end < text.Length && text[end] == '\n') end++;
            lines.Add(text.Substring(start, keepEnds ? end - start : i - start));
            start = end;
            i = end - 1;
        }
        if (start < text.Length) lines.Add(text.Substring(start));
        return lines;
    }

    // Text-mode reads in Python translate "\r\n" and a lone "\r" to "\n" (universal newlines).
    public static string UniversalNewlines(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n');

    // Number of code points, as Python's len() counts them (C# counts UTF-16 units).
    public static int CodePointLength(string s)
    {
        int n = 0;
        foreach (var _ in s.EnumerateRunes()) n++;
        return n;
    }

    // s[:count] counted in code points.
    public static string FirstCodePoints(string s, int count)
    {
        var sb = new StringBuilder();
        int n = 0;
        foreach (var rune in s.EnumerateRunes())
        {
            if (n == count) break;
            sb.Append(rune.ToString());
            n++;
        }
        return sb.ToString();
    }

    // Python's unicodedata.category(ch)[0] == "C", or Zl/Zp, or a non-ASCII-space Zs: the set the contract calls
    // "control or invisible".
    public static bool IsControlOrInvisible(Rune rune)
    {
        var category = CharUnicodeInfo.GetUnicodeCategory(rune.Value);
        switch (category)
        {
            case UnicodeCategory.Control:
            case UnicodeCategory.Format:
            case UnicodeCategory.Surrogate:
            case UnicodeCategory.PrivateUse:
            case UnicodeCategory.OtherNotAssigned:
            case UnicodeCategory.LineSeparator:
            case UnicodeCategory.ParagraphSeparator:
                return true;
            case UnicodeCategory.SpaceSeparator:
                return rune.Value != ' ';
            default:
                return false;
        }
    }

    static bool IsPrintable(Rune rune)
    {
        if (rune.Value == ' ') return true;
        return !IsControlOrInvisible(rune);
    }

    // Python's repr() of a str: single quotes unless the text holds a single quote and no double quote.
    public static string Repr(string s)
    {
        char quote = s.Contains('\'') && !s.Contains('"') ? '"' : '\'';
        var sb = new StringBuilder();
        sb.Append(quote);
        foreach (var rune in s.EnumerateRunes())
        {
            int cp = rune.Value;
            if (cp == quote || cp == '\\')
            {
                sb.Append('\\').Append((char)cp);
            }
            else if (cp == '\t') sb.Append("\\t");
            else if (cp == '\n') sb.Append("\\n");
            else if (cp == '\r') sb.Append("\\r");
            else if (cp < 0x20 || cp == 0x7f) sb.Append("\\x").Append(cp.ToString("x2"));
            else if (cp < 0x7f) sb.Append((char)cp);
            else if (IsPrintable(rune)) sb.Append(rune.ToString());
            else if (cp <= 0xff) sb.Append("\\x").Append(cp.ToString("x2"));
            else if (cp <= 0xffff) sb.Append("\\u").Append(cp.ToString("x4"));
            else sb.Append("\\U").Append(cp.ToString("x8"));
        }
        sb.Append(quote);
        return sb.ToString();
    }

    // The regex source of a Python pattern written in the ECMA form the contracts use (contract.py _ecma): `$` means
    // the very end of the input (Python \Z, .NET \z), and \s / \S mean Python's str-pattern classes. Other text is kept.
    public static string EcmaToRegex(string pattern)
    {
        var sb = new StringBuilder();
        bool inClass = false;
        for (int i = 0; i < pattern.Length; i++)
        {
            char c = pattern[i];
            if (c == '\\' && i + 1 < pattern.Length)
            {
                char next = pattern[i + 1];
                if (next == 's') sb.Append(inClass ? SpaceClassBody : Space);
                else if (next == 'S' && !inClass) sb.Append(NonSpace);
                else sb.Append(c).Append(next);
                i++;
                continue;
            }
            if (inClass)
            {
                if (c == ']') inClass = false;
                sb.Append(c);
            }
            else if (c == '[')
            {
                inClass = true;
                sb.Append(c);
            }
            else if (c == '$') sb.Append("\\z");
            else sb.Append(c);
        }
        return sb.ToString();
    }

    static readonly Dictionary<string, Regex> ecmaCache = new Dictionary<string, Regex>(StringComparer.Ordinal);

    // A compiled ECMA-form pattern. Cached, because the schema checks run the same patterns many times.
    public static Regex Ecma(string pattern)
    {
        if (!ecmaCache.TryGetValue(pattern, out var regex))
        {
            regex = new Regex(EcmaToRegex(pattern), RegexOptions.CultureInvariant);
            ecmaCache[pattern] = regex;
        }
        return regex;
    }
}
