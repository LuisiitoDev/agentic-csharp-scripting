static class ModelRouter
{
    // A plan with six or more application tasks gets the larger tier (a first estimate).
    const long DeveloperAppTasksForLarge = 6;

    // The tier's name as a pin spells it and as the output writes it: "small", "medium" or "large".
    public static string NameOf(Tier tier) => tier.ToString().ToLowerInvariant();

    static string TierNames => string.Join(", ", Enum.GetValues<Tier>().Select(NameOf));

    // The text after the last Planner result heading, or "" when there is none.
    static string LastPlannerSection(string results)
    {
        string marker = Roles.ResultHeading(Roles.Planner);
        int at = results.LastIndexOf(marker, StringComparison.Ordinal);
        return at < 0 ? "" : results.Substring(at + marker.Length);
    }

    // (application task count, paths the last Planner result lists). Paths are null when the `paths` key cannot be read.
    static (long App, List<string>? Paths) PlanFacts(string results)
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

    // Finds the tier a pin names. The match is exact, so "Medium" is not a tier.
    static bool TryParseTier(string name, out Tier tier)
    {
        foreach (var candidate in Enum.GetValues<Tier>())
        {
            if (NameOf(candidate) != name) continue;
            tier = candidate;
            return true;
        }
        tier = default;
        return false;
    }

    // The tier for an agent. `input.Pinned` is the value of FORGE_MODEL_<ROLE> ("" when unset), `input.Pr` the pull request
    // number ("" when there is none) and `input.SensitivePaths` the value of FORGE_SENSITIVE_PATHS. Throws ArgumentException
    // with the Python message for an unknown agent or a bad pin.
    public static Tier Choose(string agent, RoutingInput input)
    {
        var (pinned, results, pr, sensitivePaths) = input;
        if (!Roles.All.Contains(agent))
            throw new ArgumentException($"unknown agent {PyCompat.Repr(agent)}");

        var pinKey = $"FORGE_MODEL_{agent.ToUpperInvariant()}";
        var pin = PyCompat.Strip(pinned);
        if (pin.Length > 0)
        {
            if (!TryParseTier(pin, out var pinnedTier))
                throw new ArgumentException($"{pinKey} must be one of {TierNames}");
            return pinnedTier;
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
    static Tier TierFor(string agent, RoutingFacts facts)
    {
        bool larger = agent switch
        {
            Roles.Planner => facts.Replan,
            Roles.Developer => facts.ApplicationTasks >= DeveloperAppTasksForLarge || facts.Sensitive || facts.Replan,
            _ => facts.Sensitive,
        };
        return larger ? Tier.Large : Tier.Medium;
    }
}
