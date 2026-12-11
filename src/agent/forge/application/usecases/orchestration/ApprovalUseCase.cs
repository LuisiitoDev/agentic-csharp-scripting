// Use case: a person approves the plan (`ready-for-dev`). Every check of ADR-0011, ADR-0012 and ADR-0030 runs here. A refusal
// says why and leaves the request awaiting approval.

sealed class ApprovalUseCase(OrchestrationScope scope)
{
    public async Task ApproveAsync(string sender, CancellationToken ct)
    {
        var stages = scope.Stages;
        if (!await stages.HasLabelAsync(RequestLabels.SpecReview, ct))
        {
            await stages.RefuseAsync("The plan is not awaiting approval.", ct);
            return;
        }
        if (await SelfApprovalRefusalAsync(sender, ct) is { } selfRefusal)
        {
            await stages.RefuseAsync(selfRefusal, ct);
            return;
        }
        var pr = await scope.Results.PlanPrAsync(ct);
        if (pr == "")
        {
            await stages.RefuseAsync($"No open plan pull request was found for branch `{ResultReader.PlanBranch(scope.Context.Subject.Issue)}`.", ct);
            return;
        }
        var plan = await scope.Results.LatestAsync(Roles.Planner, ct);
        if (plan is null)
        {
            await stages.RefuseAsync("No planner result was found.", ct);
            return;
        }
        if (ResultReader.StatusOf(plan) != "ready-for-review")
        {
            await stages.RefuseAsync("The latest plan is not ready for review.", ct);
            return;
        }
        if (await SensitiveRefusalAsync(plan, pr, sender, ct) is { } sensitiveRefusal)
        {
            await stages.RefuseAsync(sensitiveRefusal, ct);
            return;
        }
        if (!ApprovalRules.HasScope(DeclaredOrEmpty(plan)))
        {
            await stages.RefuseAsync("The plan declares no `paths`, and the Developer may change only the paths the approved " +
                                     "plan declares. Ask for a replan that lists them.", ct);
            return;
        }
        // The engine has no infrastructure agent (ADR-0023): a plan that still lists infrastructure tasks is not run.
        var infra = ResultReader.TaskCount(plan, "infra");
        if (infra > 0)
        {
            await stages.RefuseAsync($"This plan has infrastructure tasks (`tasks.infra: {infra}`), and the engine does not run " +
                                     "infrastructure work: a person does it. Ask for a replan without them.", ct);
            return;
        }
        await stages.RemoveLabelAsync(RequestLabels.SpecReview, ct);
        if (ResultReader.TaskCount(plan, "app") > 0)
            await stages.DispatchOnPrAsync(Roles.Developer, pr, ct);
        else
            await stages.FailAsync("The plan has no application tasks.", ct);
    }

    // Two people per change (ADR-0012): the request's opener may not approve it, unless the engine allows it. Unknown
    // is a refusal.
    async Task<string?> SelfApprovalRefusalAsync(string sender, CancellationToken ct)
    {
        if (scope.Context.Policy.AllowSelfApproval) return null;
        var requester = await scope.Ports.Board.RequesterAsync(scope.Context.Subject, ct);
        if (requester == "") return "Could not tell who opened this request, so the approval is denied.";
        return ApprovalRules.IsSelfApproval(requester, sender)
            ? "You opened this request, so another person with write access must approve the plan."
            : null;
    }

    // A plan that touches a sensitive path needs an approver with the admin or maintain role (ADR-0012). Fails closed.
    async Task<string?> SensitiveRefusalAsync(Comment plan, string pr, string sender, CancellationToken ct)
    {
        var sensitive = scope.Context.Policy.SensitivePaths;
        if (sensitive == "") return null;
        List<string> paths;
        try
        {
            paths = await PlanPathsAsync(plan, pr, ct);
        }
        catch (ForgeError)
        {
            return "Could not list the files this plan changes, so the approval is denied.";
        }
        var hits = PathRules.SensitiveHits(paths, sensitive);
        if (hits.Count == 0) return null;
        var role = await RoleOfAsync(sender, ct);
        if (ApprovalRules.CanApproveSensitive(role)) return null;
        var listing = string.Join("\n", hits.Take(10).Select(hit => $"- `{hit}`"));
        return "This plan touches sensitive paths, so it must be approved by someone with the admin or maintain role " +
               $"(you have: `{(role == "" ? "unknown" : role)}`):\n\n{listing}";
    }

    // Every path the plan declares plus every file changed on the plan branch: the wider of the two, so a plan cannot hide
    // a path by leaving it out of its own list.
    async Task<List<string>> PlanPathsAsync(Comment plan, string pr, CancellationToken ct)
    {
        var declared = ResultReader.DeclaredPaths(plan);
        var changed = await scope.Ports.Changes.ChangedFilesAsync(scope.Context.Subject.Target, pr, ct);
        return declared.Concat(changed).Distinct().Order(StringComparer.Ordinal).ToList();
    }

    async Task<string> RoleOfAsync(string user, CancellationToken ct)
    {
        try
        {
            return await scope.Ports.Access.RoleNameAsync(scope.Context.Subject.Target, user, ct);
        }
        catch (ForgeError)
        {
            return "";
        }
    }

    // A plan whose paths cannot be read has no scope, so the refusal above applies to it.
    static List<string> DeclaredOrEmpty(Comment plan)
    {
        try
        {
            return ResultReader.DeclaredPaths(plan);
        }
        catch (ForgeError)
        {
            return [];
        }
    }
}
