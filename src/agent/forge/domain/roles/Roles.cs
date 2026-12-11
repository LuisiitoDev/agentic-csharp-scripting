using System.Collections.Frozen;

// The engine's three agents. Use these names, never the literals: the name is the agent argument, the key of the policy,
// routing and prompt tables, and the role a result is checked against. The heading is how a result names its role.
static class Roles
{
    public const string Planner = "planner";
    public const string Developer = "developer";
    public const string Qa = "qa";

    // In usage order, which is the order the usage message lists them.
    public static readonly string[] All = [Planner, Developer, Qa];

    // The heading of each role: its result starts with `## <heading> result: <status>`.
    public static readonly FrozenDictionary<string, string> Headings = new Dictionary<string, string>
    {
        [Planner] = "Planner",
        [Developer] = "Developer",
        [Qa] = "QA",
    }.ToFrozenDictionary();

    // The role that a heading names, for the headings that a result can carry.
    public static readonly FrozenDictionary<string, string> RolesByHeading =
        Headings.ToFrozenDictionary(pair => pair.Value, pair => pair.Key);

    // The headings in regular-expression form: "Planner|Developer|QA".
    public static readonly string HeadingAlternation = string.Join("|", All.Select(role => Headings[role]));

    // The start of a role's result, as the engine writes it: "## Planner result:".
    public static string ResultHeading(string role) => $"## {Headings[role]} result:";

    // The workflow file that runs a role: "forge-planner-claude.yml".
    public static string WorkflowFile(string role) => $"forge-{role}-claude.yml";

    // The run-name a role's workflow sets, which the orchestrator finds its dispatched run by: "forge-planner-claude owner/repo#12".
    public static string RunTitle(string role, string target, string issue) => $"forge-{role}-claude {target}#{issue}";
}
