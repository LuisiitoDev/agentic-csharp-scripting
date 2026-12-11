// Where a request goes next, from the trusted result of the stage that finished. Pure: a role and a status in, the next
// role out. Agents never name labels; the status is the only thing they report.

using System.Collections.Frozen;

static class StageRouting
{
    static readonly FrozenDictionary<string, string> Next = new Dictionary<string, string>
    {
        [$"{Roles.Planner}/ready-for-review"] = Roles.Developer,
        [$"{Roles.Developer}/ready-for-review"] = Roles.Qa,
        [$"{Roles.Qa}/changes-requested"] = Roles.Planner,
    }.ToFrozenDictionary();

    // The stage after a role that passed with `status`, or null when that status has no next stage.
    public static string? NextStage(string role, string status) =>
        Next.TryGetValue($"{role}/{status}", out var stage) ? stage : null;
}
