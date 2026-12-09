// Validates the changes an agent made before anything is published. Port of .github/forge/claude/validate_changes.py.
// Pure: the paths and the patch bytes are passed in; the caller reads them.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

static class ChangeValidation
{
    public const int MaxFiles = 500;
    public const int MaxPatchBytes = 5 * 1024 * 1024;

    // Symlinks (120000) and submodules (160000) are never accepted.
    static readonly Regex BadMode = new Regex(
        "^((new file|deleted file|new|old) mode (120000|160000)|index [0-9a-f.]+ (120000|160000))$",
        RegexOptions.Multiline | RegexOptions.CultureInvariant);

    // The same normalization for the allowed prefixes: no ./, no leading or trailing /.
    static string Norm(string prefix)
    {
        var p = PyCompat.Strip(prefix);
        if (p.StartsWith("./", StringComparison.Ordinal)) p = p.Substring(2);
        return p.TrimStart('/').TrimEnd('/');
    }

    // The lines a patch adds, the only text the agent wrote. Split on \n only (see PyCompat.SplitLines for why).
    public static string AddedLines(string patchText) =>
        string.Join("\n", patchText.Split('\n')
            .Where(line => line.StartsWith("+", StringComparison.Ordinal) && !line.StartsWith("+++", StringComparison.Ordinal))
            .Select(line => line.Substring(1)));

    public static List<string> Validate(string agent, string issue, IEnumerable<string> paths, string allowed = "",
        byte[] patchBytes = null, IEnumerable<string> literals = null)
    {
        patchBytes ??= Array.Empty<byte>();
        if (!Regex.IsMatch(issue ?? "", @"\A[0-9]+\z")) return new List<string> { "bad issue" };

        var reasons = new List<string>();
        var prefixes = allowed.Split('\n').Select(Norm).Where(x => x.Length > 0).ToList();
        int count = 0;
        foreach (var p in paths)
        {
            if (string.IsNullOrEmpty(p)) continue;
            count++;
            if (p.StartsWith("/", StringComparison.Ordinal) || p.Contains("..", StringComparison.Ordinal) || p.Contains('\\')
                || p.Any(c => c < 32 || c == 127))
            {
                reasons.Add($"unsafe path: {p}");
                continue;
            }
            if (p.Split('/').Contains(".git"))
            {
                reasons.Add($"touches .git: {p}");
                continue;
            }
            if (p == ".github" || p.StartsWith(".github/", StringComparison.Ordinal))
            {
                reasons.Add($"touches .github: {p}");
                continue;
            }
            if (agent == "planner")
            {
                if (!p.StartsWith($".forge/requests/{issue}/", StringComparison.Ordinal))
                    reasons.Add($"outside .forge/requests/{issue}/: {p}");
            }
            else if (agent == "developer")
            {
                if (p == ".forge" || p.StartsWith(".forge/", StringComparison.Ordinal))
                    reasons.Add($"touches .forge: {p}");
                else if (!prefixes.Any(a => p == a || p.StartsWith(a + "/", StringComparison.Ordinal)))
                    reasons.Add($"outside the paths the approved plan declares: {p}");
            }
            else
            {
                reasons.Add($"{agent} may not change files: {p}");
            }
        }
        if (count > MaxFiles) reasons.Add($"too many changed files ({count})");
        if (patchBytes.Length > MaxPatchBytes) reasons.Add("patch larger than 5 MiB");

        var text = Encoding.UTF8.GetString(patchBytes);
        if (BadMode.IsMatch(text)) reasons.Add("the change contains a symlink or a submodule");
        var added = AddedLines(text);
        if (Guard.HasInvisible(added)) reasons.Add("the change adds invisible or bidirectional control characters");
        foreach (var kind in Guard.FindSecrets(added, literals))
        {
            reasons.Add($"the change adds what looks like {kind}");
        }
        return reasons;
    }
}
