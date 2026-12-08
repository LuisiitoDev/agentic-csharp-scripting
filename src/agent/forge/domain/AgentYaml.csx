// The reader of the agents' result YAML: a line-based reader, not a YAML parser. Port of .github/forge/agent_yaml.py,
// which the orchestrator reads the same way (ADR-0034): the two readers must give the same answers, so a plan's scope
// and task counts are read alike at approval, delivery and model choice. Pure: text in, values out.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;

static class AgentYaml
{
    static string Escape(string text) => Regex.Escape(text);

    // The lines of the first ```yaml fence of a comment body.
    public static List<string> YamlBlock(string body)
    {
        var output = new List<string>();
        bool inside = false;
        foreach (var line in body.Split('\n'))
        {
            if (line.StartsWith("```yaml", StringComparison.Ordinal))
            {
                if (inside) continue;
                inside = true;
                continue;
            }
            if (line.StartsWith("```", StringComparison.Ordinal))
            {
                if (inside) break;
                continue;
            }
            if (inside) output.Add(line);
        }
        return output;
    }

    // A flat `key: value  # comment` scalar. Empty when absent.
    public static string YamlField(List<string> lines, string key)
    {
        foreach (var line in lines)
        {
            if (!line.StartsWith(key + ":", StringComparison.Ordinal)) continue;
            var value = Regex.Replace(line, "^" + Escape(key) + @":" + PyCompat.Space + "*", "");
            value = Regex.Replace(value, PyCompat.Space + "+#.*$", "");
            return Regex.Replace(value, "^\"|\"$", "");
        }
        return "";
    }

    // `parent:` then an indented `key: value` scalar.
    public static string YamlNested(List<string> lines, string parent, string key)
    {
        bool inParent = false;
        var parentLine = new Regex("^" + Escape(parent) + ":" + PyCompat.Space + "*$");
        var keyLine = new Regex("^" + PyCompat.Space + "+" + Escape(key) + ":");
        var keyValue = new Regex("^" + PyCompat.Space + "+" + Escape(key) + ":" + PyCompat.Space + "*");
        var topLevel = new Regex("^" + PyCompat.NonSpace);
        foreach (var line in lines)
        {
            if (parentLine.IsMatch(line))
            {
                inParent = true;
                continue;
            }
            if (inParent && topLevel.IsMatch(line)) inParent = false;
            if (inParent && keyLine.IsMatch(line))
            {
                var value = keyValue.Replace(line, "", 1);
                return Regex.Replace(value, PyCompat.Space + "+#.*$", "");
            }
        }
        return "";
    }

    static string Scalar(string value)
    {
        value = PyCompat.Strip(Regex.Replace(value, PyCompat.Space + "+#.*$", ""));
        if (value.Length >= 2 && value[0] == value[^1] && (value[0] == '"' || value[0] == '\''))
        {
            value = value.Substring(1, value.Length - 2);
        }
        return value;
    }

    // `key:` then a block list (`  - a`), or a flow list (`key: [a, b]`). An empty list when the key is absent. Null
    // when the key is there but its value is neither: the caller must treat that as unreadable, never as an empty list.
    public static List<string> YamlList(List<string> lines, string key)
    {
        var output = new List<string>();
        bool inside = false;
        var keyLine = new Regex("^" + Escape(key) + @":(.*)$");
        var item = new Regex("^" + PyCompat.Space + "*-" + PyCompat.Space);
        var itemPrefix = new Regex("^" + PyCompat.Space + "*-" + PyCompat.Space + "*");
        var blank = new Regex("^" + PyCompat.Space + "*$");
        var topLevel = new Regex("^" + PyCompat.NonSpace);
        var indented = new Regex("^" + PyCompat.Space);
        foreach (var line in lines)
        {
            var match = keyLine.Match(line);
            if (match.Success && !inside)
            {
                var rest = PyCompat.Strip(Regex.Replace(match.Groups[1].Value, PyCompat.Space + "+#.*$", ""));
                if (rest.Length == 0)
                {
                    inside = true;
                    continue;
                }
                if (rest.StartsWith("[", StringComparison.Ordinal) && rest.EndsWith("]", StringComparison.Ordinal))
                {
                    var body = PyCompat.Strip(rest.Substring(1, rest.Length - 2));
                    if (body.Length == 0) return new List<string>();
                    return body.Split(',').Select(Scalar).ToList();
                }
                return null;
            }
            if (inside && item.IsMatch(line))
            {
                output.Add(Scalar(itemPrefix.Replace(line, "", 1)));
                continue;
            }
            if (inside && blank.IsMatch(line)) continue;
            if (inside && topLevel.IsMatch(line)) break;
            if (inside) return null;
        }
        return output;
    }

    // Python's int(value) for a run of digits, else 0. A count too large for a long is clamped: every use compares it
    // with a small threshold, so the clamp gives the same answer.
    public static long AsCount(string value)
    {
        if (string.IsNullOrEmpty(value) || !value.All(char.IsAsciiDigit)) return 0;
        var count = BigInteger.Parse(value);
        return count > long.MaxValue ? long.MaxValue : (long)count;
    }
}
