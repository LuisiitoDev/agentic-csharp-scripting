// Use case: reads the request into request/ so the agent never needs a host token or the network for it. Port of
// .github/forge/claude/fetch_request.py.
//
// results.md holds only the results of earlier agents: comments by the engine's bot whose first line is
// `## <Agent> result: <status>`. Everything else is untrusted data and stays in issue.json / pr.json.

using System.Text.RegularExpressions;

sealed class FetchRequest(IChangeHost host, IWorkspace workspace)
{
    static readonly Regex ResultHeading = new($"^## ({Roles.HeadingAlternation}) result: ", RegexOptions.CultureInvariant);

    // Returns the process exit code. Failures that the Python script reported with exit 1 come back as 1.
    public async Task<int> ExecuteAsync(string outDirectory, IDictionary<string, string> env, CancellationToken ct)
    {
        string repository = EnvVars.Required(env, "TARGET"), issue = EnvVars.Required(env, "ISSUE");
        string pr = EnvVars.Optional(env, "PR");
        string bot = EnvVars.Required(env, "FORGE_BOT_LOGIN");
        if (!InputRules.IsRepository(repository) || !InputRules.IsNumber(issue))
        {
            workspace.WriteError("bad TARGET or ISSUE\n");
            return 1;
        }
        if (pr.Length > 0 && !InputRules.IsNumber(pr))
        {
            workspace.WriteError("bad PR\n");
            return 1;
        }

        workspace.CreateDirectory(outDirectory);
        // Text a person wrote is cleaned before an agent reads it: no hidden HTML comments, no invisible characters
        // (ADR-0026).
        var request = Clean(await host.IssueAsync(repository, issue, ct));
        List<Comment> proposalComments = [];
        if (pr.Length > 0)
        {
            var proposal = Clean(await host.ChangeProposalAsync(repository, pr, ct));
            proposalComments = proposal.Comments.ToList();
            workspace.WriteText($"{outDirectory}/pr.json", Json.Dumps(proposal.Document));
        }
        workspace.WriteText($"{outDirectory}/issue.json", Json.Dumps(request.Document));
        workspace.WriteText($"{outDirectory}/pr-comments.json", Json.Dumps(proposalComments.Select(c => c.Raw).ToList()));
        workspace.WriteText($"{outDirectory}/results.md", TrustedResults(request.Comments.Concat(proposalComments), bot));
        return 0;
    }

    // The results of the engine's own agents, in the order they were posted. Comments sort by creation time, and the sort is
    // stable, as Python's is: equal timestamps keep their order.
    public static string TrustedResults(IEnumerable<Comment> comments, string bot)
    {
        var mine = comments
            .Where(c => c.AuthorLogin == bot && ResultHeading.IsMatch(c.Body))
            .OrderBy(c => c.CreatedAt, StringComparer.Ordinal)
            .ToList();
        return string.Join("\n\n---\n\n", mine.Select(c =>
            $"<!-- result by {c.AuthorLogin} at {c.CreatedAt} -->\n{c.Body}"));
    }

    // clean_tree on the document, and clean_untrusted on every text field of each comment (the Python script cleaned the
    // whole parsed JSON, which contains these same fields).
    static Snapshot Clean(Snapshot snapshot) => new Snapshot(
        JsonCast.As<JObject>(Guard.CleanTree(snapshot.Document)),
        snapshot.Comments.Select(CleanComment).ToList());

    static Comment CleanComment(Comment comment) => new Comment(
        Guard.CleanUntrusted(comment.AuthorLogin),
        Guard.CleanUntrusted(comment.Body) ?? "",
        Guard.CleanUntrusted(comment.CreatedAt) ?? "",
        JsonCast.As<JObject>(Guard.CleanTree(comment.Raw)));
}
