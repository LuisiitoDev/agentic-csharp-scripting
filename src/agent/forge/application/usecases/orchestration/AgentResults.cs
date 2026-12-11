// Use case: an agent run finished. Its newest trusted result decides the next stage. A run that failed, a result that is
// missing or older than the run, and an unknown status all stop the request for a person.

sealed class AgentResults(OrchestrationScope scope)
{
    public async Task HandleRunAsync(RunOutcome run, CancellationToken ct)
    {
        var stages = scope.Stages;
        if (run.Conclusion != "success")
        {
            await stages.FailAsync($"The `{run.Role}` run ended with `{run.Conclusion}`.", ct);
            return;
        }
        var result = await scope.Results.LatestAsync(run.Role, ct);
        if (result is null || string.CompareOrdinal(result.CreatedAt, run.StartedAt) < 0)
        {
            await stages.FailAsync($"The `{run.Role}` run produced no result comment.", ct);
            return;
        }
        var status = ResultReader.StatusOf(result);
        ForgeLog.Info($"{run.Role} -> {status}");
        switch ($"{run.Role}/{status}")
        {
            case "planner/ready-for-review":
                await PlanReadyAsync(ct);
                break;
            case "developer/ready-for-review":
                await StartReviewForPlanAsync(ct);
                break;
            case "qa/pass":
                await stages.SetStateAsync(RequestLabels.NeedsReview, ct);
                break;
            case "qa/changes-requested":
                await ReplanAsync(ct);
                break;
            case "planner/needs-clarification":
                await stages.SetStateAsync(RequestLabels.NeedsClarification, ct);
                await stages.NoteAsync("**Questions above.** Answer them in a comment, then add the label `clarified` to continue.", ct);
                break;
            default:
                await stages.FailAsync(status == "blocked"
                    ? $"The `{run.Role}` agent reported that it is blocked. Its result comment explains why."
                    : $"The `{run.Role}` agent reported an unknown status `{status}`.", ct);
                break;
        }
    }

    // The Developer's scope is checked against the approved plan before the QA sees the change (ADR-0030).
    public async Task StartReviewAsync(string pr, CancellationToken ct)
    {
        var stages = scope.Stages;
        var (target, issue) = scope.Context.Subject;
        List<string> files;
        try
        {
            files = [.. await scope.Ports.Changes.ChangedFilesAsync(target, pr, ct)];
        }
        catch (ForgeError)
        {
            await stages.FailAsync("Could not list the files the implementation changed, so it is not reviewed.", ct);
            return;
        }
        List<string> declared;
        try
        {
            declared = await DeclaredByPlannerAsync(ct);
        }
        catch (ForgeError)
        {
            await stages.FailAsync("Could not read the paths of the approved plan, so the implementation is not reviewed.", ct);
            return;
        }
        var outside = PathRules.ScopeViolations(files, issue, declared);
        if (outside.Count > 0)
        {
            var listing = string.Join("\n", outside.Select(file => $"- `{file}`"));
            await stages.FailAsync("The implementation changed files outside the paths the approved plan declares " +
                                   $"(`paths` of the Planner result):\n\n{listing}", ct);
            return;
        }
        // The sensitive paths were checked at approval against the plan. Check them again against what the Developer changed:
        // a plan may declare `src/` while `src/auth/` is sensitive, and no admin or maintain approver saw that.
        var sensitive = scope.Context.Policy.SensitivePaths;
        List<string> hidden = sensitive == "" ? [] : PathRules.UnapprovedSensitive(files, declared, sensitive);
        if (hidden.Count > 0)
        {
            var listing = string.Join("\n", hidden.Take(10).Select(file => $"- `{file}`"));
            await stages.FailAsync("The implementation changed sensitive paths that the approved plan did not declare, so no " +
                                   "admin or maintain approver saw them. Replan with these paths and approve again:" +
                                   $"\n\n{listing}", ct);
            return;
        }
        await stages.DispatchOnPrAsync(Roles.Qa, pr, ct);
    }

    async Task PlanReadyAsync(CancellationToken ct)
    {
        var stages = scope.Stages;
        if (await scope.Results.PlanPrAsync(ct) == "")
        {
            await stages.FailAsync("The planner reported a plan but no pull request exists for " +
                                   $"`{ResultReader.PlanBranch(scope.Context.Subject.Issue)}`.", ct);
            return;
        }
        await stages.RemoveLabelAsync(RequestLabels.ReadyForDev, ct);
        await stages.SetStateAsync(RequestLabels.SpecReview, ct);
    }

    async Task StartReviewForPlanAsync(CancellationToken ct)
    {
        var pr = await scope.Results.PlanPrAsync(ct);
        if (pr == "")
        {
            await scope.Stages.FailAsync("There is no plan pull request to review.", ct);
            return;
        }
        await StartReviewAsync(pr, ct);
    }

    // The QA asked for changes: the Planner plans again, and the new plan needs a new approval.
    async Task ReplanAsync(CancellationToken ct)
    {
        var pr = await scope.Results.PlanPrAsync(ct);
        if (pr == "")
        {
            await scope.Stages.FailAsync("There is no plan pull request to replan.", ct);
            return;
        }
        await scope.Stages.RemoveLabelAsync(RequestLabels.ReadyForDev, ct);
        await scope.Stages.SetStateAsync(RequestLabels.Planning, ct);
        await scope.Stages.DispatchOnPrAsync(Roles.Planner, pr, ct);
    }

    // The paths of the approved plan: the latest Planner result. Throws when there is none.
    async Task<List<string>> DeclaredByPlannerAsync(CancellationToken ct)
    {
        var plan = await scope.Results.LatestAsync(Roles.Planner, ct)
                   ?? throw new ForgeError("no planner result");
        return ResultReader.DeclaredPaths(plan);
    }
}
