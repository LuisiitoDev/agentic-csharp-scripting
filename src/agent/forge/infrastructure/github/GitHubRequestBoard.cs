// The request board on GitHub: the labels, notes and label events of a request issue, through the REST API.

using Octokit;

sealed class GitHubRequestBoard(GitHubClient client) : IRequestBoard
{
    const string LabelColor = "5319e7";

    public async Task<IReadOnlyList<string>> LabelsAsync(IssueRef subject, CancellationToken ct)
    {
        var (owner, name) = GitHubCall.Split(subject.Target);
        var number = GitHubCall.Number(subject.Issue);
        var labels = await GitHubCall.AllPagesAsync(options => client.Issue.Labels.GetAllForIssue(owner, name, number, options),
            "issue labels", ct);
        return labels.Select(label => label.Name).ToList();
    }

    public async Task AddLabelAsync(IssueRef subject, string label, CancellationToken ct)
    {
        var (owner, name) = GitHubCall.Split(subject.Target);
        await GitHubCall.Call("add label", ct, () => client.Issue.Labels.AddToIssue(owner, name, GitHubCall.Number(subject.Issue), [label]));
    }

    public async Task RemoveLabelAsync(IssueRef subject, string label, CancellationToken ct)
    {
        var (owner, name) = GitHubCall.Split(subject.Target);
        await GitHubCall.TryAsync(ct, () => client.Issue.Labels.RemoveFromIssue(owner, name, GitHubCall.Number(subject.Issue), label));
    }

    public async Task EnsureLabelsAsync(string repository, IEnumerable<string> names, CancellationToken ct)
    {
        var (owner, name) = GitHubCall.Split(repository);
        foreach (var label in names)
            await GitHubCall.TryAsync(ct, () => client.Issue.Labels.Create(owner, name, new NewLabel(label, LabelColor)));
    }

    public async Task PostNoteAsync(IssueRef subject, string text, CancellationToken ct)
    {
        var (owner, name) = GitHubCall.Split(subject.Target);
        await GitHubCall.Call("issue comment", ct, () => client.Issue.Comment.Create(owner, name, GitHubCall.Number(subject.Issue), text));
    }

    public async Task<string?> LastLabelerAsync(IssueRef subject, string label, CancellationToken ct)
    {
        var (owner, name) = GitHubCall.Split(subject.Target);
        var events = await GitHubCall.AllPagesAsync(
            options => client.Issue.Events.GetAllForIssue(owner, name, GitHubCall.Number(subject.Issue), options),
            "issue events", ct);
        return events
            .Where(e => e.Event == EventInfoState.Labeled && e.Label?.Name == label)
            .Select(e => e.Actor?.Login)
            .LastOrDefault();
    }

    public async Task<string> RequesterAsync(IssueRef subject, CancellationToken ct)
    {
        var (owner, name) = GitHubCall.Split(subject.Target);
        var issue = await GitHubCall.Call("issue view", ct, () => client.Issue.Get(owner, name, GitHubCall.Number(subject.Issue)));
        return issue.User?.Login ?? "";
    }
}
