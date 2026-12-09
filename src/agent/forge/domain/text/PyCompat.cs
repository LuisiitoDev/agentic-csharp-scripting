// Python-compatible text helpers. The forge scripts were written in Python, and the engine depends on these exact rules:
// str.splitlines() boundaries, str.strip() and str.split() whitespace, the \s class of Python regexes, repr() of
// strings, code-point lengths, and the newline translation of text-mode reads. Pure: no IO.

using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

static class PyCompat
{
    // Python's \s in a str pattern is str.isspace(): .NET's \s plus the file, group, record and unit separators.
    public const string SpaceClassBody = @"\s\x1c-\x1f";
    public const string Space = "[" + SpaceClassBody + "]";
    public const string NonSpace = "[^" + SpaceClassBody + "]";

    static readonly ConcurrentDictionary<string, Regex> EcmaCache = new(StringComparer.Ordinal);

    // str.isspace() for one character.
    public static bool IsSpace(char c) => char.IsWhiteSpace(c) || c is >= '\x1c' and <= '\x1f';

    // str.strip() with no arguments.
    public static string Strip(string s)
    {
        var start = 0;
        var end = s.Length;
        while (start < end && IsSpace(s[start])) start++;
        while (end > start && IsSpace(s[end - 1])) end--;
        return s[start..end];
    }

    // str.split() with no arguments: runs of whitespace separate, and empty pieces are dropped.
    public static List<string> SplitWhitespace(string s)
    {
        List<string> parts = [];
        var current = new StringBuilder();
        foreach (var c in s)
        {
            if (!IsSpace(c))
            {
                current.Append(c);
                continue;
            }
            if (current.Length > 0) parts.Add(current.ToString());
            current.Clear();
        }
        if (current.Length > 0) parts.Add(current.ToString());
        return parts;
    }

    // The characters at which str.splitlines() ends a line. It splits on more than "\n".
    static bool IsLineBoundary(char c) =>
        c is '\n' or '\r' or '\v' or '\f' or '\x85' or '\u2028' or '\u2029' or (>= '\x1c' and <= '\x1e');

    // str.splitlines(keepends). A "\r\n" pair is one boundary.
    public static List<string> SplitLines(string text, bool keepEnds = false)
    {
        List<string> lines = [];
        var start = 0;
        var i = 0;
        while (i < text.Length)
        {
            if (!IsLineBoundary(text[i]))
            {
                i++;
                continue;
            }
            var end = text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n' ? i + 2 : i + 1;
            lines.Add(text[start..(keepEnds ? end : i)]);
            start = i = end;
        }
        if (start < text.Length) lines.Add(text[start..]);
        return lines;
    }

    // Text-mode reads in Python translate "\r\n" and a lone "\r" to "\n" (universal newlines).
    public static string UniversalNewlines(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n');

    // Number of code points, as Python's len() counts them (C# counts UTF-16 units).
    public static int CodePointLength(string s) => s.EnumerateRunes().Count();

    // s[:count], counted in code points.
    public static string FirstCodePoints(string s, int count) => string.Concat(s.EnumerateRunes().Take(count));

    // Python's unicodedata.category(ch)[0] == "C", or Zl/Zp, or a non-ASCII space separator (Zs): the set the contract
    // calls "control or invisible".
    public static bool IsControlOrInvisible(Rune rune) => CharUnicodeInfo.GetUnicodeCategory(rune.Value) switch
    {
        UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.Surrogate or UnicodeCategory.PrivateUse
            or UnicodeCategory.OtherNotAssigned or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator => true,
        UnicodeCategory.SpaceSeparator => rune.Value != ' ',
        _ => false,
    };

    // Python's repr() of a str: single quotes unless the text holds a single quote and no double quote.
    public static string Repr(string s)
    {
        var quote = s.Contains('\'') && !s.Contains('"') ? '"' : '\'';
        var sb = new StringBuilder().Append(quote);
        foreach (var rune in s.EnumerateRunes()) sb.Append(ReprOf(rune, quote));
        return sb.Append(quote).ToString();
    }

    // How one code point appears inside a repr().
    static string ReprOf(Rune rune, char quote)
    {
        var cp = rune.Value;
        return cp switch
        {
            _ when cp == quote || cp == '\\' => "\\" + (char)cp,
            '\t' => "\\t",
            '\n' => "\\n",
            '\r' => "\\r",
            _ when cp < 0x20 || cp == 0x7f => $"\\x{cp:x2}",
            _ when cp < 0x7f => ((char)cp).ToString(),
            _ when !IsControlOrInvisible(rune) => rune.ToString(),
            _ when cp <= 0xff => $"\\x{cp:x2}",
            _ when cp <= 0xffff => $"\\u{cp:x4}",
            _ => $"\\U{cp:x8}",
        };
    }

    // The regex source of a pattern written in the ECMA form the contracts use (contract.py _ecma). `$` means the very end
    // of the input (Python \Z, .NET \z), and \s and \S mean Python's str-pattern classes. Other text is kept as it is.
    public static string EcmaToRegex(string pattern)
    {
        var sb = new StringBuilder(pattern.Length);
        var inClass = false;
        for (var i = 0; i < pattern.Length; i++)
        {
            var c = pattern[i];
            if (c == '\\' && i + 1 < pattern.Length)
            {
                var escaped = pattern[++i];
                sb.Append(escaped switch
                {
                    's' => inClass ? SpaceClassBody : Space,
                    'S' when !inClass => NonSpace,
                    _ => $"\\{escaped}",
                });
                continue;
            }
            switch (c)
            {
                case '[': inClass = true; break;
                case ']': inClass = false; break;
                case '$' when !inClass:
                    sb.Append(@"\z");
                    continue;
            }
            sb.Append(c);
        }
        return sb.ToString();
    }

    // A compiled ECMA-form pattern. Cached, because the schema checks run the same patterns many times.
    public static Regex Ecma(string pattern) =>
        EcmaCache.GetOrAdd(pattern, p => new Regex(EcmaToRegex(p), RegexOptions.CultureInvariant));
}
