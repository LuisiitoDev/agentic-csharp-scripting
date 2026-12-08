using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

static class ResultBlock
{
    static readonly Dictionary<string, string> Titles = new Dictionary<string, string>
    {
        { "Planner", "planner" }, { "Developer", "developer" }, { "QA", "qa" },
    };

    static readonly Regex Heading = new Regex(
        "^## (Planner|Developer|QA) result: ([a-z-]+)$", RegexOptions.CultureInvariant);
    static readonly Regex FenceOpen = new Regex("^(`{3,})(.*)$", RegexOptions.CultureInvariant);
    static readonly Regex FenceClose = new Regex(@"^(`{3,})" + PyCompat.Space + "*$", RegexOptions.CultureInvariant);

    // Filled in by the engine, never written by the agent.
    static readonly string[] Completed = { "schema", "agent", "body" };

    // The order of the canonical JSON fence.
    static readonly string[] Order =
    {
        "contractVersion", "status", "type", "plan_dir", "tasks", "paths", "tasks_done", "tasks_not_done",
        "build", "tests", "verdict", "blocking", "advisory",
    };

    static readonly HashSet<char> UnsafeChars = new HashSet<char> { '"', '\'', '#', ',', '[', ']' };

    // Each fence, in order. A fence opens with 3 or more backticks and closes with at least as many and no label.
    // An unclosed fence is refused: every reader would disagree on where it ends.
    static List<Fence> Fences(List<string> lines)
    {
        var output = new List<Fence>();
        int i = 0;
        while (i < lines.Count)
        {
            var open = FenceOpen.Match(lines[i]);
            if (!open.Success)
            {
                i++;
                continue;
            }
            int ticks = open.Groups[1].Length;
            string info = PyCompat.Strip(open.Groups[2].Value).ToLowerInvariant();
            var content = new List<string>();
            i++;
            while (i < lines.Count)
            {
                var close = FenceClose.Match(lines[i]);
                if (close.Success && close.Groups[1].Length >= ticks) break;
                content.Add(lines[i]);
                i++;
            }
            if (i >= lines.Count) throw new ResultRejected("a code fence in the result is never closed");
            i++;
            output.Add(new Fence { Info = info, Content = content, After = i });
        }
        return output;
    }

    // True when the first code fence after the heading is labelled json: the agent specs put the block there. A result
    // whose first fence is anything else is a legacy YAML result and passes through as before.
    public static bool HasJsonFence(string text)
    {
        foreach (var line in text.Split('\n').Skip(1))
        {
            var match = FenceOpen.Match(line);
            if (match.Success) return PyCompat.Strip(match.Groups[2].Value).ToLowerInvariant() == "json";
        }
        return false;
    }

    // Why a path or id cannot be written to the legacy YAML exactly, or null (ADR-0047 decision 4).
    static string UnsafeValue(string value)
    {
        if (value.Length == 0) return "is empty";
        if (value != PyCompat.Strip(value)) return "starts or ends with whitespace";
        if (value.StartsWith("-", StringComparison.Ordinal)) return "starts with '-'";
        foreach (var rune in value.EnumerateRunes())
        {
            if (rune.Value < 0x10000 && UnsafeChars.Contains((char)rune.Value))
                return $"contains {PyCompat.Repr(rune.ToString())}";
            if (PyCompat.IsControlOrInvisible(rune) && !(rune.Value == ' '))
                return $"contains the control or invisible character U+{rune.Value:X4}";
        }
        return null;
    }

    // The names that appear more than once, with their JSON Pointer-like path (the Python form, leading "/" included).
    static List<string> Duplicates(object value, string where = "")
    {
        var found = new List<string>();
        switch (value)
        {
            case JObject obj:
                found.AddRange(obj.Duplicates.Select(name => $"{where}/{name}"));
                foreach (var pair in obj.Items) found.AddRange(Duplicates(pair.Value, $"{where}/{pair.Key}"));
                break;
            case List<object> items:
                for (int index = 0; index < items.Count; index++)
                    found.AddRange(Duplicates(items[index], $"{where}/{index}"));
                break;
        }
        return found;
    }

    // The YAML fence the legacy readers expect: plain scalars, integers and block lists in a fixed order. Unsafe values
    // were refused before this runs. tasks_done and tasks_not_done are not written, and neither is an empty paths list.
    static string Yaml(JObject block)
    {
        var lines = new List<string> { $"status: {Text(block["status"])}" };
        foreach (var key in new[] { "type", "plan_dir" })
        {
            if (block.Has(key)) lines.Add($"{key}: {Text(block[key])}");
        }
        if (block.Has("tasks"))
        {
            var tasks = (JObject)block["tasks"];
            lines.Add("tasks:");
            foreach (var key in new[] { "app", "infra" })
            {
                if (tasks.Has(key)) lines.Add($"  {key}: {Text(tasks[key])}");
            }
        }
        if (block.Get("paths") is List<object> paths && paths.Count > 0)
        {
            lines.Add("paths:");
            lines.AddRange(paths.Select(path => $"  - {Text(path)}"));
        }
        foreach (var key in new[] { "build", "tests", "verdict", "blocking", "advisory" })
        {
            if (block.Has(key)) lines.Add($"{key}: {Text(block[key])}");
        }
        return string.Join("\n", lines);
    }

    // Python's str() of a validated JSON value, for the fields the YAML carries.
    static string Text(object value) => value switch
    {
        string s => s,
        JNumber n => n.IsInteger ? n.Integer.ToString(CultureInfo.InvariantCulture) : n.Raw,
        _ => Json.Dumps(value),
    };

    // The comment to post for a result with a json fence. Throws ResultRejected with the reasons otherwise.
    // `result` starts with the heading; `agent` is the dispatched role (lower case).
    public static string CanonicalComment(string result, string agent, Func<string, string> neutralize, Contract resultContract)
    {
        var lines = result.Split('\n').ToList();
        var heading = Heading.Match(lines[0]);
        if (!heading.Success) throw new ResultRejected("the result does not start with a result heading");
        if (Titles[heading.Groups[1].Value] != agent)
        {
            throw new ResultRejected(
                $"the heading names the {heading.Groups[1].Value} role but the {agent} agent was dispatched");
        }
        var jsonFences = Fences(lines).Where(f => f.Info == "json").ToList();
        if (jsonFences.Count != 1)
            throw new ResultRejected($"expected exactly one json block, found {jsonFences.Count}");
        var fence = jsonFences[0];

        object parsed;
        try
        {
            parsed = Json.Parse(string.Join("\n", fence.Content));
        }
        catch (JsonError)
        {
            throw new ResultRejected("the json block is not valid JSON");
        }
        if (!(parsed is JObject block)) throw new ResultRejected("the json block is not a JSON object");

        var reasons = Duplicates(block).Select(p => $"the field '{p}' appears more than once").ToList();
        reasons.AddRange(Completed.Where(block.Has)
            .Select(name => $"the field '{name}' is written by the engine, not the agent"));
        if (reasons.Count > 0) throw new ResultRejected(reasons);

        var body = PyCompat.Strip(string.Join("\n", lines.Skip(fence.After)));
        var payload = block.Copy();
        payload.Set("schema", Contracts.AgentResultId);
        payload.Set("agent", agent);
        payload.Set("body", body);
        var errors = resultContract.Validate(Json.Dumps(payload));
        if (errors.Count > 0)
        {
            throw new ResultRejected(errors.Select(e => $"{(e.Location.Length > 0 ? e.Location : "/")} [{e.Code}] {e.Message}").ToList());
        }

        var statusInHeading = heading.Groups[2].Value;
        var statusInJson = (string)block["status"];
        if (statusInHeading != statusInJson)
        {
            throw new ResultRejected(
                $"the heading status '{statusInHeading}' differs from the json status '{statusInJson}'");
        }
        foreach (var key in new[] { "paths", "tasks_done", "tasks_not_done" })
        {
            if (!(block.Get(key) is List<object> values)) continue;
            foreach (string value in values)
            {
                var why = UnsafeValue(value);
                if (why != null) reasons.Add($"a value of '{key}' {why}: {PyCompat.Repr(value)}");
            }
        }
        if (reasons.Count > 0) throw new ResultRejected(reasons);

        var canonicalObject = new JObject();
        foreach (var key in Order.Where(block.Has)) canonicalObject.Set(key, block[key]);
        var canonical = Json.Dumps(canonicalObject, ",", ":");

        var parts = new List<string>
        {
            lines[0], "", "```yaml", Yaml(block), "```", "", "```json", canonical, "```",
        };
        var neutralBody = neutralize(body);
        return string.Join("\n", parts) + (neutralBody.Length > 0 ? "\n\n" + neutralBody : "") + "\n";
    }
}
