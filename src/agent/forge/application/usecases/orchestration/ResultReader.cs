// Reads the trusted results of a request: the comments the engine's bot posted on the request issue and, once it exists, on
// its plan pull request. A comment from anyone else is never a result.

using System.Text.RegularExpressions;

sealed class ResultReader(OrchestratorPorts ports, RequestContext context)
{
    static readonly Regex ResultHeading = new(@"\A## (" + Roles.HeadingAlternation + @") result:", RegexOptions.CultureInvariant);

    // The plan pull request's number, or "" when there is none.
    public async Task<string> PlanPrAsync(CancellationToken ct) =>
        await ports.Changes.OpenChangeProposalNumberAsync(context.Subject.Target, PlanBranch(context.Subject.Issue), ct) ?? "";

    public static string PlanBranch(string issue) => $"forge/issue-{issue}";

    // (role, comment) of every trusted result, oldest first.
    public async Task<IReadOnlyList<(string Role, Comment Result)>> TrustedAsync(CancellationToken ct)
    {
        var (target, issue) = context.Subject;
        List<Comment> comments = [.. await ports.Changes.CommentsAsync(target, issue, ct)];
        var pr = await PlanPrAsync(ct);
        if (pr != "") comments.AddRange(await ports.Changes.CommentsAsync(target, pr, ct));
        List<(string Role, Comment Result)> found = [];
        foreach (var comment in comments)
        {
            var match = ResultHeading.Match(comment.Body);
            if (match.Success && comment.AuthorLogin == context.Bot)
                found.Add((Roles.RolesByHeading[match.Groups[1].Value], comment));
        }
        return found.OrderBy(t => t.Result.CreatedAt, StringComparer.Ordinal).ToList();
    }

    // The newest trusted result of a role, or null.
    public async Task<Comment?> LatestAsync(string role, CancellationToken ct) =>
        (await TrustedAsync(ct)).Where(t => t.Role == role).Select(t => t.Result).LastOrDefault();

    public static string StatusOf(Comment result) => AgentYaml.YamlField(AgentYaml.YamlBlock(result.Body), "status");

    // A count under `tasks:`, such as `app` or `infra`. Zero when absent.
    public static long TaskCount(Comment result, string key) =>
        AgentYaml.AsCount(AgentYaml.YamlNested(AgentYaml.YamlBlock(result.Body), "tasks", key));

    // The `paths` a plan declares. Throws when the list is there but cannot be read: fail closed.
    public static List<string> DeclaredPaths(Comment plan) =>
        AgentYaml.YamlList(AgentYaml.YamlBlock(plan.Body), "paths")
        ?? throw new ForgeError("the plan's paths list cannot be read");
}
