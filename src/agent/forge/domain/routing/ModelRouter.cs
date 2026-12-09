static class ModelRouter
{
    // The tiers, smallest first. A pin (FORGE_MODEL_<ROLE>) must name one of them.
    static readonly string[] Tiers = ["small", "medium", "large"];

    const string Medium = "medium";
    const string Large = "large";

    // A plan with six or more application tasks gets the larger tier (a first estimate).
    const long DeveloperAppTasksForLarge = 6;

    // The text after the last Planner result heading, or "" when there is none.
    static string LastPlannerSection(string results)
    {
        string marker = Roles.ResultHeading(Roles.Planner);
        int at = results.LastIndexOf(marker, StringComparison.Ordinal);
        return at < 0 ? "" : results.Substring(at + marker.Length);
    }

    // (application task count, paths the last Planner result lists). Paths are null when the `paths` key cannot be read.
    static (long App, List<string> Paths) PlanFacts(string results)
    {
        var block = AgentYaml.YamlBlock(LastPlannerSection(results));
        long app = AgentYaml.AsCount(AgentYaml.YamlNested(block, "tasks", "app"));
        return (app, AgentYaml.YamlList(block, "paths"));
    }

    // Python: p.strip().lower().lstrip("./").lstrip("/").rstrip("/"). lstrip("./") strips any leading "." or "/".
    static string Norm(string p)
    {
        var n = PyCompat.Strip(p).ToLowerInvariant();
        return n.TrimStart('.', '/').TrimStart('/').TrimEnd('/');
    }

    static bool TouchesSensitive(List<string> paths, string sensitive)
    {
        var prefixes = (sensitive ?? "").Split(',', '\n')
            .Where(s => PyCompat.Strip(s).Length > 0)
            .Select(Norm)
            .ToList();
        foreach (var p in paths)
        {
            var n = Norm(p);
            if (("/" + n + "/").Contains("/../", StringComparison.Ordinal)
                || prefixes.Any(s => n == s || n.StartsWith(s + "/", StringComparison.Ordinal)))
            {
                return true;
            }
        }
        return false;
    }

    // The tier for an agent. `pinned` is the value of FORGE_MODEL_<ROLE> ("" when unset), `pr` the pull request number
    // ("" when there is none) and `sensitivePaths` the value of FORGE_SENSITIVE_PATHS. Throws ArgumentException with the
    // Python message for an unknown agent or a bad pin.
    public static string Choose(string agent, string pinned, string results, string pr, string sensitivePaths)
    {
        if (!Roles.All.Contains(agent))
            throw new ArgumentException($"unknown agent {PyCompat.Repr(agent)}");

        var pinKey = $"FORGE_MODEL_{agent.ToUpperInvariant()}";
        var pin = PyCompat.Strip(pinned);
        if (pin.Length > 0)
        {
            if (!Tiers.Contains(pin))
                throw new ArgumentException($"{pinKey} must be one of {string.Join(", ", Tiers)}");
            return pin;
        }

        var (app, paths) = PlanFacts(results);
        var facts = new RoutingFacts(
            ApplicationTasks: app,
            // Unreadable paths count as sensitive: the larger tier is the safe side.
            Sensitive: paths is null || TouchesSensitive(paths, sensitivePaths),
            Replan: !string.IsNullOrEmpty(pr) && results.Contains($"{Roles.ResultHeading(Roles.Qa)} changes-requested", StringComparison.Ordinal));
        return TierFor(agent, facts);
    }

    // Planner moves up when replanning. Developer moves up for a large plan, sensitive paths or a replan. QA moves up for
    // sensitive paths. The agent is known to be one of the roles here.
    static string TierFor(string agent, RoutingFacts facts)
    {
        bool larger = agent switch
        {
            Roles.Planner => facts.Replan,
            Roles.Developer => facts.ApplicationTasks >= DeveloperAppTasksForLarge || facts.Sensitive || facts.Replan,
            _ => facts.Sensitive,
        };
        return larger ? Large : Medium;
    }
}
