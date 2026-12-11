// The engine's agent workflows on GitHub: dispatching them, and reading the runs they started. The engine repository and
// the ref are the ones this orchestrator was started on, so a dispatch runs the same workflows (ADR-0031).

using System.Globalization;
using Octokit;

sealed class GitHubAgentRuns(GitHubClient client, string engineRepository, string engineRef) : IAgentRuns
{
    const int RunsPerPage = 30;

    public async Task DispatchAsync(string workflowFile, IReadOnlyDictionary<string, string> inputs, CancellationToken ct)
    {
        var (owner, name) = GitHubCall.Split(engineRepository);
        var request = new CreateWorkflowDispatch(engineRef) { Inputs = inputs.ToDictionary(pair => pair.Key, pair => (object)pair.Value) };
        await GitHubCall.CallVoid("workflow dispatch", ct,
            () => client.Actions.Workflows.CreateDispatch(owner, name, workflowFile, request));
    }

    public async Task<long?> FindRunAsync(string workflowFile, string title, DateTime createdAfter, CancellationToken ct)
    {
        var (owner, name) = GitHubCall.Split(engineRepository);
        var runs = await GitHubCall.Call("workflow runs", ct, () => client.Actions.Workflows.Runs.ListByWorkflow(owner, name, workflowFile,
            new WorkflowRunsRequest { Event = "workflow_dispatch" }, new ApiOptions { PageSize = RunsPerPage, PageCount = 1, StartPage = 1 }));
        var newest = runs.WorkflowRuns
            .Where(run => run.DisplayTitle == title && run.CreatedAt.UtcDateTime >= createdAfter)
            .OrderBy(run => run.CreatedAt)
            .LastOrDefault();
        return newest?.Id;
    }

    public async Task<RunState> RunStateAsync(long runId, CancellationToken ct)
    {
        var (owner, name) = GitHubCall.Split(engineRepository);
        var run = await GitHubCall.Call("workflow run", ct, () => client.Actions.Workflows.Runs.Get(owner, name, runId));
        var startedAt = run.RunStartedAt is { } started
            ? started.UtcDateTime.ToString(RunTiming.TimeFormat, CultureInfo.InvariantCulture)
            : "";
        return new RunState(run.Status.StringValue, run.Conclusion?.StringValue ?? "", startedAt);
    }
}
