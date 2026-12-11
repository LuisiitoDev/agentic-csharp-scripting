// Use case: a person added a label to the request issue. The orchestrator checks the label on the issue, the sender's
// access and the label's meaning before it acts (ADR-0011, ADR-0031).

sealed class HumanEvents(OrchestrationScope scope, ApprovalUseCase approvals, AgentResults agents)
{
    public async Task HandleAsync(HumanEvent human, CancellationToken ct)
    {
        if (!ApprovalRules.IsHumanLabel(human.Label))
        {
            ForgeLog.Info($"ignored: {human.Label} is not a human event");
            return;
        }
        if (!await LabelEventConfirmedAsync(human, ct))
        {
            ForgeLog.Info("ignored: the issue does not show this sender adding this label");
            return;
        }
        if (!await RequireHumanWriterAsync(human.Sender, ct))
        {
            ForgeLog.Info("ignored: sender is not an authorized human");
            return;
        }
        switch (human.Label)
        {
            case RequestLabels.Forge:
                await StartRequestAsync(ct);
                break;
            case RequestLabels.ReadyForDev:
                await approvals.ApproveAsync(human.Sender, ct);
                break;
            case RequestLabels.Clarified:
                // A signal, not a state: consumed at once, so the next answer can add it again.
                await scope.Stages.RemoveLabelAsync(RequestLabels.Clarified, ct);
                await ResumeAfterClarificationAsync(ct);
                break;
            case RequestLabels.Retry:
                await RetryAsync(ct);
                break;
        }
    }

    // The label must be on the issue, and its latest labeled event must be by the sender (ADR-0031).
    async Task<bool> LabelEventConfirmedAsync(HumanEvent human, CancellationToken ct)
    {
        if (!await scope.Stages.HasLabelAsync(human.Label, ct)) return false;
        try
        {
            var labeler = await scope.Ports.Board.LastLabelerAsync(scope.Context.Subject, human.Label, ct);
            return labeler is not null && labeler.Equals(human.Sender, StringComparison.OrdinalIgnoreCase);
        }
        catch (ForgeError)
        {
            return false;
        }
    }

    // A person, not a bot, with write access (ADR-0011). Anything unknown is refused.
    async Task<bool> RequireHumanWriterAsync(string user, CancellationToken ct)
    {
        if (user == "")
        {
            ForgeLog.Info("no sender");
            return false;
        }
        var repository = scope.Context.Subject.Target;
        string accountType, permission;
        try
        {
            accountType = await scope.Ports.Access.AccountTypeAsync(user, ct);
        }
        catch (ForgeError)
        {
            ForgeLog.Info($"cannot resolve {user}");
            return false;
        }
        if (accountType != "User")
        {
            ForgeLog.Info($"{user} is a {accountType}, not a human");
            return false;
        }
        try
        {
            permission = await scope.Ports.Access.PermissionAsync(repository, user, ct);
        }
        catch (ForgeError)
        {
            ForgeLog.Info($"no permission for {user}");
            return false;
        }
        if (permission is "admin" or "write") return true;
        ForgeLog.Info($"{user} has {permission} access, write is required");
        return false;
    }

    async Task StartRequestAsync(CancellationToken ct)
    {
        var stages = scope.Stages;
        if (!await stages.HasLabelAsync(RequestLabels.Forge, ct))
        {
            ForgeLog.Info("forge label is not on the issue any more");
            return;
        }
        var labels = await scope.Ports.Board.LabelsAsync(scope.Context.Subject, ct);
        if (new[] { RequestLabels.NeedsClarification, RequestLabels.Planning, RequestLabels.SpecReview, RequestLabels.NeedsReview }
            .Any(label => labels.Contains(label)))
        {
            ForgeLog.Info("request already in progress");
            return;
        }
        await scope.Ports.Board.EnsureLabelsAsync(scope.Context.Subject.Target,
            RequestLabels.Human.Concat(RequestLabels.State), ct);
        await stages.SetStateAsync(RequestLabels.Planning, ct);
        await stages.DispatchAsync(Roles.Planner, scope.Context.Subject.Issue, null, ct);
    }

    async Task ResumeAfterClarificationAsync(CancellationToken ct)
    {
        var stages = scope.Stages;
        if (!await stages.HasLabelAsync(RequestLabels.NeedsClarification, ct))
        {
            ForgeLog.Info("not waiting for clarification");
            return;
        }
        await stages.RemoveLabelAsync(RequestLabels.NeedsClarification, ct);
        await stages.SetStateAsync(RequestLabels.Planning, ct);
        await DispatchPlannerAsync(ct);
    }

    // Continues a blocked request from the stage that stopped, decided only by the trusted results: the newest one says what
    // finished, so the next stage runs; a blocked result, or none for a stage, runs that stage again (ADR-0033).
    async Task RetryAsync(CancellationToken ct)
    {
        var stages = scope.Stages;
        await stages.RemoveLabelAsync(RequestLabels.Retry, ct);   // a signal, consumed at once
        if (!await stages.HasLabelAsync(RequestLabels.Blocked, ct))
        {
            ForgeLog.Info("retry ignored: the request is not blocked");
            return;
        }
        var results = await scope.Results.TrustedAsync(ct);
        if (results.Count == 0)
        {
            await LaunchAsync(Roles.Planner, ct);
            return;
        }
        var (role, result) = results[^1];
        var status = ResultReader.StatusOf(result);
        if (status == "blocked")
            await LaunchAsync(role, ct);
        else if (StageRouting.NextStage(role, status) is { } next)
            await LaunchAsync(next, ct);
        else if (role == Roles.Qa && status == "pass")
            await stages.SetStateAsync(RequestLabels.NeedsReview, ct);
        else if (status == "needs-clarification")
            await stages.SetStateAsync(RequestLabels.NeedsClarification, ct);
        else
            await stages.FailAsync($"The latest result is `{role}/{(status == "" ? "unknown" : status)}`, so there is no stage " +
                                   "to continue from.", ct);
    }

    // Runs one stage again, with the arguments that stage has at this point of the request.
    async Task LaunchAsync(string stage, CancellationToken ct)
    {
        var stages = scope.Stages;
        var pr = await scope.Results.PlanPrAsync(ct);
        switch (stage)
        {
            case Roles.Planner:
                await stages.RemoveLabelAsync(RequestLabels.ReadyForDev, ct);   // a new plan needs a new approval
                await stages.SetStateAsync(RequestLabels.Planning, ct);
                await DispatchPlannerAsync(ct);
                break;
            case Roles.Developer:
                // The Developer runs only for a plan a person approved: ready-for-dev is still on the issue.
                if (pr == "" || !await stages.HasLabelAsync(RequestLabels.ReadyForDev, ct))
                {
                    await stages.SetStateAsync(RequestLabels.SpecReview, ct);
                    return;
                }
                await stages.ClearStateAsync(ct);
                await stages.DispatchOnPrAsync(Roles.Developer, pr, ct);
                break;
            default:
                if (pr == "")
                {
                    await stages.FailAsync("There is no plan pull request to review.", ct);
                    return;
                }
                await stages.ClearStateAsync(ct);
                await agents.StartReviewAsync(pr, ct);
                break;
        }
    }

    // The Planner runs on the plan pull request when there is one, and on the request issue before it.
    async Task DispatchPlannerAsync(CancellationToken ct)
    {
        var pr = await scope.Results.PlanPrAsync(ct);
        if (pr != "")
            await scope.Stages.DispatchOnPrAsync(Roles.Planner, pr, ct);
        else
            await scope.Stages.DispatchAsync(Roles.Planner, scope.Context.Subject.Issue, null, ct);
    }
}
