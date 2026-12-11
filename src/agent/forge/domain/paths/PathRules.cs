// Path rules of the orchestrator: the sensitive-path check (ADR-0012) and the scope gate before review (ADR-0030).
// Pure: paths in, paths out. Port of .github/forge/orchestrate.cs (class Paths).

using System.Text.RegularExpressions;

static class PathRules
{
    // Lowercase, no leading ./ or /, no trailing /. Case-insensitive on purpose: stricter, and safe on any filesystem.
    public static string NormPath(string path)
    {
        var p = path.ToLowerInvariant();
        if (p.StartsWith("./", StringComparison.Ordinal)) p = p[2..];
        if (p.StartsWith('/')) p = p[1..];
        if (p.EndsWith('/')) p = p[..^1];
        return p;
    }

    static bool Climbs(string normalized) => $"/{normalized}/".Contains("/../", StringComparison.Ordinal);

    static bool Under(string normalized, string prefix) =>
        normalized == prefix || normalized.StartsWith(prefix + "/", StringComparison.Ordinal);

    // The paths under a sensitive prefix. A path with `..` is a hit, because it could point outside the prefix it appears
    // to be under. Whole path segments only: `infra/` does not match `infra-docs/x`.
    public static List<string> SensitiveHits(IEnumerable<string> paths, string sensitive)
    {
        var prefixes = sensitive.Replace(",", "\n").Split('\n')
            .Select(s => NormPath(Regex.Replace(s, @"\s+", ""))).Where(n => n != "").ToList();
        List<string> hits = [];
        foreach (var path in paths)
        {
            if (path == "") continue;
            var n = NormPath(path);
            if (Climbs(n) || prefixes.Any(prefix => Under(n, prefix))) hits.Add(path);
        }
        return hits;
    }

    public static string NormScope(string path)
    {
        var p = path.Trim();
        if (p.StartsWith("./", StringComparison.Ordinal)) p = p[2..];
        return p.TrimStart('/').TrimEnd('/');
    }

    // Files outside the plan directory and outside the paths the approved plan declares. An entry allows itself and
    // what is under it. Case-sensitive on purpose (git paths are): the strict side for an allowlist. A path with `..` is
    // always a violation.
    public static List<string> ScopeViolations(IEnumerable<string> files, string issue, IEnumerable<string> allowed)
    {
        var prefixes = allowed.Where(a => a != "").Select(NormScope).Where(p => p != "").ToList();
        var planDirectory = $".forge/requests/{issue}/";
        List<string> bad = [];
        foreach (var file in files)
        {
            var n = NormScope(file);
            if (Climbs(n))
            {
                bad.Add(file);
                continue;
            }
            if (n.StartsWith(planDirectory, StringComparison.Ordinal)) continue;
            if (prefixes.Any(prefix => Under(n, prefix))) continue;
            bad.Add(file);
        }
        return bad;
    }

    // Changed files under a sensitive prefix that the approved plan did not declare, the file itself or a directory above
    // it. No admin or maintain approver saw those, so the implementation is not reviewed for them.
    public static List<string> UnapprovedSensitive(IEnumerable<string> changed, IEnumerable<string> declared, string sensitive)
    {
        var covered = SensitiveHits(declared, sensitive).Select(NormPath).ToList();
        List<string> output = [];
        foreach (var file in SensitiveHits(changed, sensitive))
        {
            var n = NormPath(file);
            if (Climbs(n) || !covered.Any(c => Under(n, c))) output.Add(file);
        }
        return output;
    }
}
