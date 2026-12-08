// Use case: reads the request into request/ so the agent never needs a host token or the network for it. Port of
// .github/forge/claude/fetch_request.py.
//
// results.md holds only the results of earlier agents: comments by the engine's bot whose first line is
// `## <Agent> result: <status>`. Everything else is untrusted data and stays in issue.json / pr.json.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

sealed class FetchRequest
{
    static readonly Regex ResultHeading = new Regex("^## (Planner|Developer|QA) result: ", RegexOptions.CultureInvariant);
    static readonly Regex Repository = new Regex(@"\A[A-Za-z0-9._-]+/[A-Za-z0-9._-]+\z", RegexOptions.CultureInvariant);
    static readonly Regex Digits = new Regex(@"\A[0-9]+\z", RegexOptions.CultureInvariant);

    readonly IChangeHost host;
    readonly IWorkspace workspace;

    public FetchRequest(IChangeHost host, IWorkspace workspace)
    {
        this.host = host;
        this.workspace = workspace;
    }

    // Returns the process exit code. Failures that the Python script reported with exit 1 come back as 1.
    public int Execute(string outDirectory, IDictionary<string, string> env)
    {
        string repository = Required(env, "TARGET"), issue = Required(env, "ISSUE");
        string pr = Optional(env, "PR");
        string bot = Required(env, "FORGE_BOT_LOGIN");
        if (!Repository.IsMatch(repository) || !Digits.IsMatch(issue))
        {
            workspace.WriteError("bad TARGET or ISSUE\n");
            return 1;
        }
        if (pr.Length > 0 && !Digits.IsMatch(pr))
        {
            workspace.WriteError("bad PR\n");
            return 1;
        }

        workspace.CreateDirectory(outDirectory);
        // Text a person wrote is cleaned before an agent reads it: no hidden HTML comments, no invisible characters
        // (ADR-0026).
        var request = Clean(host.Issue(repository, issue));
        var proposalComments = new List<Comment>();
        if (pr.Length > 0)
        {
            var proposal = Clean(host.ChangeProposal(repository, pr));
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
        (JObject)Guard.CleanTree(snapshot.Document),
        snapshot.Comments.Select(CleanComment).ToList());

    static Comment CleanComment(Comment comment) => new Comment(
        Guard.CleanUntrusted(comment.AuthorLogin),
        Guard.CleanUntrusted(comment.Body),
        Guard.CleanUntrusted(comment.CreatedAt),
        (JObject)Guard.CleanTree(comment.Raw));

    static string Required(IDictionary<string, string> env, string name) =>
        env.TryGetValue(name, out var value) ? value : throw new MissingVariable(name);

    static string Optional(IDictionary<string, string> env, string name) =>
        env.TryGetValue(name, out var value) ? value ?? "" : "";
}
