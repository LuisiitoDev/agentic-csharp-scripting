// Use case: waits for the agent run the orchestrator dispatched, then hands its outcome to AgentResults (ADR-0018). Before
// the App token expires, the wait is handed to a new orchestrator run that carries on with the same wait (ADR-0028).

using System.Diagnostics;
using System.Globalization;

sealed class RunWaits(OrchestrationScope scope, AgentResults agents, WaitPolicy policy, WaitBudget budget)
{
    const string OrchestratorWorkflow = "forge-orchestrator.yml";

    // Started when the orchestrator starts, so the token budget counts from the start of the run.
    readonly Stopwatch clock = Stopwatch.StartNew();
    long stagesDone;         // agent runs awaited before this orchestrator run, carried from a hand-off
    long waited;             // seconds already spent waiting for the current run, carried from a hand-off
    TimeSpan waitStarted;

    // Takes over a wait handed off by an earlier run. False when the inputs cannot be read.
    public bool Resume(ResumeState state)
    {
        if (!Roles.All.Contains(state.Role) || !RunTiming.TryTime(state.Since, out var sinceTime))
        {
            ForgeLog.Info("bad resume inputs");
            return false;
        }
        scope.Stages.SetPending(new PendingRun(state.Role, state.Since));
        stagesDone = state.Stages;
        // The carried seconds miss the time between the hand-off and this run's start: the clock since the dispatch covers it,
        // so the maximum wait still bounds the whole wait.
        waited = Math.Max(state.Waited, (long)(DateTime.UtcNow - sinceTime).TotalSeconds);
        return true;
    }

    // Follows the agent runs this orchestration dispatched, one after the other, until nothing is pending.
    public async Task DriveAsync(CancellationToken ct)
    {
        if (!policy.Enabled) return;
        var (target, issue) = scope.Context.Subject;
        var stages = stagesDone;
        while (scope.Stages.TakePending() is { } run)
        {
            stages++;
            if (stages > budget.MaxStages)
            {
                await scope.Stages.FailAsync($"This request went through too many stages in one orchestration (limit {budget.MaxStages}).", ct);
                return;
            }
            waitStarted = clock.Elapsed;
            var outcome = await AwaitAsync(run, ct);
            switch (outcome.Status)
            {
                case WaitStatus.Completed:
                    await agents.HandleRunAsync(outcome.Run!, ct);
                    waited = 0;
                    break;
                case WaitStatus.NoRun:
                    await scope.Stages.FailAsync($"The `{run.Role}` run did not start: no run titled `{Roles.RunTitle(run.Role, target, issue)}` " +
                                                 "appeared after the dispatch.", ct);
                    return;
                case WaitStatus.TimedOut:
                    await scope.Stages.FailAsync($"The `{run.Role}` run did not finish within {policy.MaxWait.TotalSeconds.ToString(CultureInfo.InvariantCulture)} seconds.", ct);
                    return;
                default:
                    await HandOffAsync(run, stages, ct);
                    return;
            }
        }
    }

    // The run the dispatch started, found by workflow file, title and creation time. The clock margin covers the difference
    // between the runner's clock and GitHub's.
    async Task<long?> FindRunAsync(PendingRun run, CancellationToken ct)
    {
        if (!RunTiming.TryTime(run.Since, out var since)) return null;
        var title = Roles.RunTitle(run.Role, scope.Context.Subject.Target, scope.Context.Subject.Issue);
        for (var attempt = 0; attempt < policy.FindTries; attempt++)
        {
            var id = await scope.Ports.Runs.FindRunAsync(Roles.WorkflowFile(run.Role), title, since.AddSeconds(-30), ct);
            if (id is not null) return id;
            await Task.Delay(policy.Interval, ct);
        }
        return null;
    }

    async Task<AwaitOutcome> AwaitAsync(PendingRun run, CancellationToken ct)
    {
        if (await FindRunAsync(run, ct) is not { } runId) return new AwaitOutcome(WaitStatus.NoRun, null);
        ForgeLog.Info($"waiting for {run.Role} run {runId}");
        var began = clock.Elapsed;
        while (true)
        {
            var state = await scope.Ports.Runs.RunStateAsync(runId, ct);
            if (state.Status == "completed")
            {
                var conclusion = state.Conclusion;
                ForgeLog.Info($"{run.Role} run {runId} completed: {(conclusion == "" ? "unknown" : conclusion)}");
                var startedAt = state.StartedAt == "" ? run.Since : state.StartedAt;
                return new AwaitOutcome(WaitStatus.Completed, new RunOutcome(run.Role, conclusion, startedAt));
            }
            if (waited + (long)(clock.Elapsed - began).TotalSeconds >= (long)policy.MaxWait.TotalSeconds)
                return new AwaitOutcome(WaitStatus.TimedOut, null);
            if ((long)clock.Elapsed.TotalSeconds >= budget.TokenSeconds)
                return new AwaitOutcome(WaitStatus.HandOff, null);
            await Task.Delay(policy.Interval, ct);
        }
    }

    // The target token is about to expire while the agent still runs (ADR-0028). A new orchestrator run gets a fresh token
    // and carries on with the same wait: the same agent, the same dispatch time, and the stages and seconds already spent.
    async Task HandOffAsync(PendingRun run, long stages, CancellationToken ct)
    {
        var total = waited + (long)(clock.Elapsed - waitStarted).TotalSeconds;
        ForgeLog.Info($"handing off the wait for {run.Role} after {total}s");
        var (target, issue) = scope.Context.Subject;
        var inputs = new Dictionary<string, string>
        {
            ["target"] = target,
            ["issue"] = issue,
            ["agent"] = run.Role,
            ["since"] = run.Since,
            ["stages"] = (stages - 1).ToString(CultureInfo.InvariantCulture),
            ["waited"] = total.ToString(CultureInfo.InvariantCulture),
        };
        try
        {
            await scope.Ports.Runs.DispatchAsync(OrchestratorWorkflow, inputs, ct);
        }
        catch (ForgeError)
        {
            await scope.Stages.FailAsync($"The `{run.Role}` run was still going when the orchestrator's token was about to expire, and " +
                                         "a new orchestrator run could not be started to keep waiting. See the run in the Actions " +
                                         "tab, then start the request again.", ct);
        }
    }
}
