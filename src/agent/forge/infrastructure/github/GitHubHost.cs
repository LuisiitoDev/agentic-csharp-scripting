// Infrastructure: the change host on GitHub, through its REST API with Octokit. This is the only place that knows GitHub's
// endpoints and the shape of its objects. The request files keep the field names of the `gh` views they had before
// (agents read issue.json, pr.json and pr-comments.json), so those documents keep their shape.
//
// Comments come from the REST API, where an App's login is `<app-slug>[bot]`, the name FORGE_BOT_LOGIN holds. The trust
// check compares that name with the author of each comment, so both sides use the same form.

using System.Globalization;
using Octokit;

sealed class GitHubHost : IChangeHost
{
    const int PageSize = 100;

    readonly GitHubClient client;

    public GitHubHost(string token, Uri apiBase)
    {
        client = new GitHubClient(new ProductHeaderValue("agentic-forge"), apiBase);
        if (token.Length > 0) client.Credentials = new Credentials(token);
    }

    // GH_TOKEN authenticates; GITHUB_API_URL (set by GitHub Actions) is the API root, the public one by default.
    public static GitHubHost FromEnvironment(IDictionary<string, string> env)
    {
        var apiUrl = EnvVars.Optional(env, "GITHUB_API_URL");
        return new GitHubHost(EnvVars.Optional(env, "GH_TOKEN"),
            new Uri(apiUrl.Length > 0 ? apiUrl : "https://api.github.com"));
    }

    public async Task<Snapshot> IssueAsync(string repository, string number, CancellationToken ct)
    {
        var (owner, name) = Split(repository);
        var issue = await Call("issue view", ct, () => client.Issue.Get(owner, name, Number(number)));
        var comments = await CommentsOfAsync(owner, name, number, ct);
        var document = Obj(
            ("number", Integer(issue.Number)),
            ("title", issue.Title),
            ("body", issue.Body ?? ""),
            ("labels", issue.Labels.Select(label => (object)Obj(("name", label.Name))).ToList()),
            ("author", Obj(("login", issue.User?.Login))),
            ("comments", comments.Select(c => (object)c.Raw).ToList()));
        return new Snapshot(document, comments);
    }

    public async Task<Snapshot> ChangeProposalAsync(string repository, string number, CancellationToken ct)
    {
        var (owner, name) = Split(repository);
        var pr = await Call("pr view", ct, () => client.PullRequest.Get(owner, name, Number(number)));
        var files = await AllPagesAsync(options => client.PullRequest.Files(owner, name, Number(number), options), "pr view", ct);
        var reviews = await AllPagesAsync(options => client.PullRequest.Review.GetAll(owner, name, Number(number), options),
            "pr view", ct);
        var comments = await CommentsOfAsync(owner, name, number, ct);
        var document = Obj(
            ("number", Integer(pr.Number)),
            ("title", pr.Title),
            ("body", pr.Body ?? ""),
            ("headRefName", pr.Head.Ref),
            ("baseRefName", pr.Base.Ref),
            ("files", files.Select(f => (object)Obj(
                ("path", f.FileName), ("additions", Integer(f.Additions)), ("deletions", Integer(f.Deletions)))).ToList()),
            ("comments", comments.Select(c => (object)c.Raw).ToList()),
            ("reviews", reviews.Select(r => (object)Obj(
                ("author", Obj(("login", r.User?.Login))), ("body", r.Body ?? ""), ("state", r.State.StringValue))).ToList()));
        return new Snapshot(document, comments);
    }

    public async Task<ProposalHead> HeadOfAsync(string repository, string number, CancellationToken ct)
    {
        var (owner, name) = Split(repository);
        var pr = await Call("pr view", ct, () => client.PullRequest.Get(owner, name, Number(number)));
        // Unknown counts as not from this repository: a deleted fork has no head repository, so the check fails closed.
        bool fromThisRepository = pr.Head.Repository is { } head && pr.Base.Repository is { } baseRepo && head.Id == baseRepo.Id;
        return new ProposalHead(pr.Head.Ref, pr.Title ?? "", pr.State.Value == ItemState.Open, fromThisRepository);
    }

    public async Task<IReadOnlyList<Comment>> CommentsAsync(string repository, string number, CancellationToken ct)
    {
        var (owner, name) = Split(repository);
        return await CommentsOfAsync(owner, name, number, ct);
    }

    public async Task<string> DefaultBranchAsync(string repository, CancellationToken ct)
    {
        var (owner, name) = Split(repository);
        var repo = await Call("repo view", ct, () => client.Repository.Get(owner, name));
        return repo.DefaultBranch;
    }

    public async Task<string?> OpenChangeProposalNumberAsync(string repository, string branch, CancellationToken ct)
    {
        var (owner, name) = Split(repository);
        // The head filter takes `owner:branch`. A bare branch name would also match a fork's branch of that name.
        var request = new PullRequestRequest { State = ItemStateFilter.Open, Head = $"{owner}:{branch}" };
        var open = await Call("pr list", ct, () => client.PullRequest.GetAllForRepository(owner, name, request,
            new ApiOptions { PageSize = 1, PageCount = 1, StartPage = 1 }));
        return open.Count == 0 ? null : open[0].Number.ToString(CultureInfo.InvariantCulture);
    }

    public async Task<string> IssueTitleAsync(string repository, string number, CancellationToken ct)
    {
        var (owner, name) = Split(repository);
        var issue = await Call("issue view", ct, () => client.Issue.Get(owner, name, Number(number)));
        return issue.Title.Replace("\r", "").Replace("\n", "");
    }

    public async Task CreateDraftChangeProposalAsync(string repository, DraftChangeProposal proposal, CancellationToken ct)
    {
        var (owner, name) = Split(repository);
        var draft = new NewPullRequest(proposal.Title, proposal.Branch, proposal.BaseBranch) { Body = proposal.Body, Draft = true };
        await Call("pr create", ct, () => client.PullRequest.Create(owner, name, draft));
    }

    public async Task PostCommentAsync(string repository, string number, string bodyFile, CancellationToken ct)
    {
        var (owner, name) = Split(repository);
        var body = await File.ReadAllTextAsync(bodyFile, ct);
        await Call("issue comment", ct, () => client.Issue.Comment.Create(owner, name, Number(number), body));
    }

    // Every comment of an issue or change proposal, in the order GitHub lists them.
    async Task<List<Comment>> CommentsOfAsync(string owner, string name, string number, CancellationToken ct)
    {
        var listed = await AllPagesAsync(options => client.Issue.Comment.GetAllForIssue(owner, name, Number(number), options),
            "issue comments", ct);
        return listed.Select(ViewOf).ToList();
    }

    // Reads every page of a listing. A page shorter than the page size is the last one.
    async Task<List<T>> AllPagesAsync<T>(Func<ApiOptions, Task<IReadOnlyList<T>>> page, string what, CancellationToken ct)
    {
        List<T> all = [];
        for (int startPage = 1; ; startPage++)
        {
            int current = startPage;
            var batch = await Call(what, ct, () => page(new ApiOptions { PageSize = PageSize, PageCount = 1, StartPage = current }));
            all.AddRange(batch);
            if (batch.Count < PageSize) return all;
        }
    }

    // Runs one GitHub request. Errors keep the command's name and the HTTP status. A cancelled token stops before the request;
    // Octokit's calls take no token, so a request already in flight runs to its end.
    static async Task<T> Call<T>(string what, CancellationToken ct, Func<Task<T>> request)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            return await request();
        }
        catch (ApiException e)
        {
            throw new ForgeError($"{what} failed ({(int)e.StatusCode}): {e.Message}");
        }
        catch (HttpRequestException e)
        {
            throw new ForgeError($"{what} failed: {e.Message}");
        }
    }

    static (string Owner, string Name) Split(string repository)
    {
        var parts = repository.Split('/');
        return (parts[0], parts[1]);
    }

    static int Number(string number) =>
        int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            ? value
            : throw new ForgeError($"not a number: {number}");

    static JNumber Integer(long value) =>
        new JNumber { IsInteger = true, Integer = value, Raw = value.ToString(CultureInfo.InvariantCulture) };

    static JObject Obj(params (string Key, object? Value)[] pairs)
    {
        var obj = new JObject();
        foreach (var (key, value) in pairs) obj.Add(key, value);
        return obj;
    }

    // A comment in the shape of the `gh` views: its author's login, its body and its creation time.
    static Comment ViewOf(IssueComment comment)
    {
        var createdAt = comment.CreatedAt.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
        var raw = Obj(
            ("author", Obj(("login", comment.User?.Login))),
            ("body", comment.Body ?? ""),
            ("createdAt", createdAt));
        return new Comment(comment.User?.Login, comment.Body ?? "", createdAt, raw);
    }
}
