// Infrastructure: the change host on GitHub, through the gh command line. This is the only place that knows GitHub's
// command names, its field lists, and the shape of its JSON. Each failure keeps the message of the Python helper that
// ran the command: run() for most commands, gh_json() for the fetch's two views.

using System;
using System.Collections.Generic;
using System.Linq;

sealed class GitHubCliHost : IChangeHost
{
    readonly IProcessRunner processes;

    public GitHubCliHost(IProcessRunner processes)
    {
        this.processes = processes;
    }

    public Snapshot Issue(string repository, string number)
    {
        var document = ViewJson(new[]
        {
            "issue", "view", number, "--repo", repository, "--json", "number,title,body,labels,author,comments",
        });
        return new Snapshot(document, CommentsOf(document, FromView));
    }

    public Snapshot ChangeProposal(string repository, string number)
    {
        var document = ViewJson(new[]
        {
            "pr", "view", number, "--repo", repository, "--json", "number,title,body,headRefName,baseRefName,files,comments,reviews",
        });
        return new Snapshot(document, CommentsOf(document, FromView));
    }

    public ProposalHead HeadOf(string repository, string number)
    {
        var info = (JObject)Json.Parse(Run("pr", "view", number, "--repo", repository, "--json", "headRefName,title,state,isCrossRepository"));
        return new ProposalHead(
            info.Get("headRefName") as string,
            info.Get("title") as string ?? "",
            (info.Get("state") as string) == "OPEN",
            info.Get("isCrossRepository") is bool cross && !cross);
    }

    public IReadOnlyList<Comment> Comments(string repository, string number)
    {
        var output = Run("api", $"repos/{repository}/issues/{number}/comments", "--paginate", "--jq", ".[]");
        var items = new List<Comment>();
        int pos = 0;
        while (true)
        {
            while (pos < output.Length && PyCompat.IsSpace(output[pos])) pos++;
            if (pos >= output.Length) return items;
            items.Add(FromApi((JObject)Json.ParseAt(output, ref pos)));
        }
    }

    public string DefaultBranch(string repository) =>
        PyCompat.Strip(Run("repo", "view", repository, "--json", "defaultBranchRef", "--jq", ".defaultBranchRef.name"));

    public string OpenChangeProposalNumber(string repository, string branch)
    {
        var number = PyCompat.Strip(Run(
            "pr", "list", "--repo", repository, "--head", branch, "--state", "open", "--json", "number", "--jq", ".[0].number // empty"));
        return number.Length == 0 ? null : number;
    }

    public string IssueTitle(string repository, string number)
    {
        var title = Run("issue", "view", number, "--repo", repository, "--json", "title", "--jq", ".title");
        return title.Replace("\r", "").Replace("\n", "");
    }

    public void CreateDraftChangeProposal(string repository, string baseBranch, string branch, string title, string body) =>
        Run("pr", "create", "--repo", repository, "--draft", "--base", baseBranch, "--head", branch, "--title", title, "--body", body);

    public void PostComment(string repository, string number, string bodyFile) =>
        Run("issue", "comment", number, "--repo", repository, "--body-file", bodyFile);

    // Comments of an issue or change proposal, in the views' field names.
    static Comment FromView(JObject raw) => new Comment(
        (raw.Get("author") as JObject)?.Get("login") as string, Text(raw, "body"), Text(raw, "createdAt"), raw);

    // Comments of the REST API, in its field names.
    static Comment FromApi(JObject raw) => new Comment(
        (raw.Get("user") as JObject)?.Get("login") as string, Text(raw, "body"), Text(raw, "created_at"), raw);

    static string Text(JObject raw, string key) => raw.Get(key) as string ?? "";

    static IReadOnlyList<Comment> CommentsOf(JObject document, Func<JObject, Comment> map) =>
        (document.Get("comments") as List<object> ?? new List<object>()).OfType<JObject>().Select(map).ToList();

    // run(): "gh <args> failed (code): stderr", with the first three words of the command.
    string Run(params string[] args)
    {
        var argv = new List<string> { "gh" };
        argv.AddRange(args);
        var result = processes.Run(argv);
        if (result.ExitCode != 0)
        {
            throw new ForgeError($"{string.Join(" ", argv.Take(3))} failed ({result.ExitCode}): {PyCompat.Strip(result.Stderr)}");
        }
        return result.StdoutText;
    }

    // gh_json(): "gh <first two words> failed: stderr", parsed as JSON.
    JObject ViewJson(string[] args)
    {
        var argv = new List<string> { "gh" };
        argv.AddRange(args);
        var result = processes.Run(argv);
        if (result.ExitCode != 0)
        {
            throw new ForgeError($"gh {string.Join(" ", args.Take(2))} failed: {PyCompat.Strip(result.Stderr)}");
        }
        return (JObject)Json.Parse(result.StdoutText);
    }
}
