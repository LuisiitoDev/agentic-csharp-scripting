using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;

static class ModelRouter
{
    // The tiers, smallest first. A pin (FORGE_MODEL_<ROLE>) must name one of them.
    public static readonly string[] Tiers = ["small", "medium", "large"];

    const string Medium = "medium";
    const string Large = "large";

    // A plan with six or more application tasks gets the larger tier (a first estimate).
    const long DeveloperAppTasksForLarge = 6;

    // One strategy per role. A role not listed here is unknown.
    static readonly FrozenDictionary<string, ITierStrategy> Strategies = new Dictionary<string, ITierStrategy>
    {
        ["planner"] = new EscalateWhen(Medium, Large, facts => facts.Replan),
        ["developer"] = new EscalateWhen(Medium, Large,
            facts => facts.ApplicationTasks >= DeveloperAppTasksForLarge || facts.Sensitive || facts.Replan),
        ["qa"] = new EscalateWhen(Medium, Large, facts => facts.Sensitive),
    }.ToFrozenDictionary();

    public static bool IsTier(string tier) => Tiers.Contains(tier);

    // The text after the last "## Planner result:" heading, or "" when there is none.
    static string LastPlannerSection(string results)
    {
        const string marker = "## Planner result:";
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

    // The tier for an agent. Throws ArgumentException with the Python message for an unknown agent or a bad pin.
    public static string Choose(string agent, string results, string pr, IDictionary<string, string> env)
    {
        if (!Strategies.TryGetValue(agent, out var strategy))
            throw new ArgumentException($"unknown agent {PyCompat.Repr(agent)}");

        var pinKey = $"FORGE_MODEL_{agent.ToUpperInvariant()}";
        var pinned = PyCompat.Strip(Get(env, pinKey));
        if (pinned.Length > 0)
        {
            if (!IsTier(pinned))
                throw new ArgumentException($"{pinKey} must be one of {string.Join(", ", Tiers)}");
            return pinned;
        }

        var (app, paths) = PlanFacts(results);
        var facts = new RoutingFacts(
            ApplicationTasks: app,
            // Unreadable paths count as sensitive: the larger tier is the safe side.
            Sensitive: paths == null || TouchesSensitive(paths, Get(env, "FORGE_SENSITIVE_PATHS")),
            Replan: !string.IsNullOrEmpty(pr) && results.Contains("## QA result: changes-requested", StringComparison.Ordinal));
        return strategy.TierFor(facts);
    }

    static string Get(IDictionary<string, string> env, string key) =>
        env.TryGetValue(key, out var value) ? value ?? "" : "";
}
