// The moves a stage makes on the request: its state labels, its notes and the agent runs it starts. A note says what
// happened and what a person can do next.

sealed class RequestStages(OrchestratorPorts ports, RequestContext context)
{
    const string Mark = "<!-- forge:orchestrator -->";

    // The run dispatched last and not yet followed, if any.
    PendingRun? pending;

    public async Task<bool> HasLabelAsync(string label, CancellationToken ct) =>
        (await ports.Board.LabelsAsync(context.Subject, ct)).Contains(label);

    public Task AddLabelAsync(string label, CancellationToken ct) => ports.Board.AddLabelAsync(context.Subject, label, ct);

    public Task RemoveLabelAsync(string label, CancellationToken ct) => ports.Board.RemoveLabelAsync(context.Subject, label, ct);

    // Exactly one state label at a time.
    public async Task SetStateAsync(string state, CancellationToken ct)
    {
        foreach (var name in RequestLabels.State)
            if (name != state) await RemoveLabelAsync(name, ct);
        await AddLabelAsync(state, ct);
    }

    public async Task ClearStateAsync(CancellationToken ct)
    {
        foreach (var name in RequestLabels.State) await RemoveLabelAsync(name, ct);
    }

    public async Task FailAsync(string reason, CancellationToken ct)
    {
        ForgeLog.Info($"blocked: {reason}");
        await SetStateAsync(RequestLabels.Blocked, ct);
        await NoteAsync($"**Blocked.** {reason}\n\nSee the orchestrator run: {context.RunUrl}\n\n" +
                        "Fix the cause, then add the label `retry` to continue from the stage that stopped, or remove " +
                        "and add `forge` to start over.", ct);
    }

    public async Task RefuseAsync(string reason, CancellationToken ct)
    {
        ForgeLog.Info($"refused: {reason}");
        await RemoveLabelAsync(RequestLabels.ReadyForDev, ct);
        await NoteAsync($"**Not approved.** {reason}", ct);
    }

    public Task NoteAsync(string text, CancellationToken ct) =>
        ports.Board.PostNoteAsync(context.Subject, $"{Mark}\n{text}", ct);

    // Starts the role's workflow. Its result is posted to `thread`: the request issue before a plan pull request exists,
    // the plan pull request after.
    public async Task DispatchAsync(string role, string thread, IReadOnlyDictionary<string, string>? extra, CancellationToken ct)
    {
        var (target, issue) = context.Subject;
        ForgeLog.Info($"dispatch {role} for {target}#{issue}, result on #{thread}");
        Dictionary<string, string> inputs = new() { ["target"] = target, ["issue"] = issue, ["thread"] = thread };
        if (extra is not null)
            foreach (var (key, value) in extra) inputs[key] = value;
        await ports.Runs.DispatchAsync(Roles.WorkflowFile(role), inputs, ct);
        pending = new PendingRun(role, RunTiming.Format(DateTime.UtcNow));
    }

    public Task DispatchOnPrAsync(string role, string pr, CancellationToken ct) =>
        DispatchAsync(role, pr, new Dictionary<string, string> { ["pr"] = pr, ["ref"] = PlanBranch() }, ct);

    public PendingRun? TakePending()
    {
        var run = pending;
        pending = null;
        return run;
    }

    public void SetPending(PendingRun run) => pending = run;

    string PlanBranch() => ResultReader.PlanBranch(context.Subject.Issue);
}
