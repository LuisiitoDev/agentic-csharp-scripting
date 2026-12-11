// Validates the changes an agent made before anything is published. Port of .github/forge/claude/validate_changes.py.
// Pure: the paths and the patch bytes are passed in; the caller reads them. The patch and the paths are scanned as spans, so
// no line or segment is copied out. Only the lines the agent added are joined, into the text the secret and invisible
// character checks read.

using System.Buffers;
using System.Text;

static class ChangeValidation
{
    public const int MaxFiles = 500;
    public const int MaxPatchBytes = 5 * 1024 * 1024;

    static readonly SearchValues<char> Digits = SearchValues.Create("0123456789");
    static readonly SearchValues<char> HexOrDot = SearchValues.Create("0123456789abcdef.");

    // The mode lines of a symlink (120000) or a submodule (160000), as git writes them.
    static readonly string[] ModePrefixes = ["new file mode ", "deleted file mode ", "new mode ", "old mode "];

    // The lines a patch adds, the only text the agent wrote, joined with "\n". Split on "\n" only (see PyCompat.SplitLines).
    public static string AddedLines(string patchText)
    {
        var text = patchText.AsSpan();
        var added = new StringBuilder(patchText.Length);
        bool any = false;
        foreach (var range in text.Split('\n'))
        {
            var line = text[range];
            if (line is not ['+', ..] || line.StartsWith("+++")) continue;
            if (any) added.Append('\n');
            added.Append(line[1..]);
            any = true;
        }
        return added.ToString();
    }

    // `patchBytes` is the patch (empty when null); `literals` are the exact secret values the engine holds (null for none).
    public static List<string> Validate(ProposedChange change, byte[] patchBytes, IEnumerable<string>? literals = null)
    {
        var (agent, issue, paths, allowed) = change;
        patchBytes ??= [];
        if (!IsNumber(issue)) return ["bad issue"];

        List<string> reasons = [];
        var prefixes = allowed.Split('\n').Select(Norm).Where(x => x.Length > 0).ToList();
        var planDirectory = $".forge/requests/{issue}/";
        int count = 0;
        foreach (var p in paths)
        {
            if (string.IsNullOrEmpty(p)) continue;
            count++;
            if (p.StartsWith("/", StringComparison.Ordinal) || p.Contains("..", StringComparison.Ordinal) || p.Contains('\\')
                || HasControlCharacter(p))
            {
                reasons.Add($"unsafe path: {p}");
                continue;
            }
            if (TouchesGitDirectory(p))
            {
                reasons.Add($"touches .git: {p}");
                continue;
            }
            if (p == ".github" || p.StartsWith(".github/", StringComparison.Ordinal))
            {
                reasons.Add($"touches .github: {p}");
                continue;
            }
            if (agent == Roles.Planner)
            {
                if (!p.StartsWith(planDirectory, StringComparison.Ordinal))
                    reasons.Add($"outside .forge/requests/{issue}/: {p}");
            }
            else if (agent == Roles.Developer)
            {
                if (p == ".forge" || p.StartsWith(".forge/", StringComparison.Ordinal))
                    reasons.Add($"touches .forge: {p}");
                else if (!prefixes.Any(a => IsSameOrUnder(p, a)))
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
        if (HasSymlinkOrSubmoduleLine(text)) reasons.Add("the change contains a symlink or a submodule");
        var added = AddedLines(text);
        if (Guard.HasInvisible(added)) reasons.Add("the change adds invisible or bidirectional control characters");
        foreach (var kind in Guard.FindSecrets(added, literals))
        {
            reasons.Add($"the change adds what looks like {kind}");
        }
        return reasons;
    }

    // The same normalization for the allowed prefixes: no ./, no leading or trailing /.
    static string Norm(string prefix)
    {
        var p = PyCompat.Strip(prefix);
        if (p.StartsWith("./", StringComparison.Ordinal)) p = p.Substring(2);
        return p.TrimStart('/').TrimEnd('/');
    }

    // A non-empty run of ASCII digits: the whole issue number, with nothing before or after it.
    static bool IsNumber(string issue) =>
        issue is not null && issue.Length > 0 && issue.AsSpan().IndexOfAnyExcept(Digits) < 0;

    // A control character: U+0000 to U+001F, or U+007F.
    static bool HasControlCharacter(string path) =>
        path.AsSpan().IndexOfAnyInRange('\0', '\u001f') >= 0 || path.Contains('\u007f');

    // A path segment named exactly ".git", at any depth.
    static bool TouchesGitDirectory(string path)
    {
        foreach (var segment in path.AsSpan().Split('/'))
        {
            if (path.AsSpan()[segment].SequenceEqual(".git")) return true;
        }
        return false;
    }

    // `p` is `a` itself, or a path inside the directory `a`.
    static bool IsSameOrUnder(string p, string a) =>
        p == a || (p.Length > a.Length && p[a.Length] == '/' && p.StartsWith(a, StringComparison.Ordinal));

    // Any line of the patch that is a mode or index header of a symlink or a submodule. A line is compared whole, so a "\r"
    // at its end keeps it from matching, as the Python pattern's "$" did.
    static bool HasSymlinkOrSubmoduleLine(string patch)
    {
        foreach (var range in patch.AsSpan().Split('\n'))
        {
            if (IsSymlinkOrSubmoduleLine(patch.AsSpan()[range])) return true;
        }
        return false;
    }

    static bool IsSymlinkOrSubmoduleLine(ReadOnlySpan<char> line)
    {
        foreach (var prefix in ModePrefixes)
        {
            if (line.StartsWith(prefix) && IsSpecialMode(line[prefix.Length..])) return true;
        }
        if (!line.StartsWith("index ")) return false;
        // "index <hex or dots> <mode>": the hash has no space in it, so the first space ends it.
        var rest = line["index ".Length..];
        int space = rest.IndexOf(' ');
        return space > 0 && rest[..space].IndexOfAnyExcept(HexOrDot) < 0 && IsSpecialMode(rest[(space + 1)..]);
    }

    static bool IsSpecialMode(ReadOnlySpan<char> mode) => mode.SequenceEqual("120000") || mode.SequenceEqual("160000");
}
