// Use case: the delivery job of an agent. It validates the result and the changes, publishes them, and posts the
// result. Port of .github/forge/claude/deliver.py.
//
// The agent never writes to the host; this is the only place that does, with a token scoped to the target.
// Run from the workspace: the target checkout is in target/, and ART is relative to it.

using System.Text;
using System.Text.RegularExpressions;

sealed class Deliver(IChangeHost host, IRepository repository, IWorkspace workspace, Contract agentResult)
{
    const int MaxResultBytes = 60000;
    const string PlanningBranchPrefix = "forge/issue-";

    static readonly Regex PlanCommitLine = new("^Plan commit: ([0-9a-f]{40})$", RegexOptions.CultureInvariant);
    static readonly Regex PlanCommitHeader = new(
        "^" + PyCompat.Space + "*plan" + PyCompat.Space + "+commit" + PyCompat.Space + "*:",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    static readonly Regex YamlStatus = new("^status:" + PyCompat.Space + "*(.*)$", RegexOptions.CultureInvariant);
    static readonly Regex TrailingComment = new(PyCompat.Space + "+#.*$", RegexOptions.CultureInvariant);

    string botEmail = ""; // the noreply address of the App's bot: the identity publish() commits as

    void Log(string message) => workspace.WriteError($"[deliver] {message}\n");

    public async Task ExecuteAsync(IDictionary<string, string> env, CancellationToken ct)
    {
        string agent = EnvVars.Required(env, "AGENT"), target = EnvVars.Required(env, "TARGET");
        string issue = EnvVars.Required(env, "ISSUE"), thread = EnvVars.Required(env, "THREAD");
        string pr = EnvVars.Optional(env, "PR"), reference = EnvVars.Optional(env, "REF");
        string art = env.TryGetValue("ART", out var artValue) ? artValue : "artifacts";
        string bot = EnvVars.Optional(env, "FORGE_BOT_LOGIN");
        string ghToken = EnvVars.Optional(env, "GH_TOKEN");
        botEmail = $"{EnvVars.Required(env, "FORGE_BOT_ID")}+{bot}@users.noreply.github.com";

        if (!Roles.Headings.ContainsKey(agent)) throw new Refused("unknown agent");
        bool inputsOk = InputRules.IsRepository(target) && InputRules.IsNumber(issue) && InputRules.IsNumber(thread);
        if (!inputsOk || (pr.Length > 0 && !InputRules.IsNumber(pr))) throw new Refused("bad inputs");

        string title = Roles.Headings[agent];
        string resultPath = $"{art}/result.md";
        string result = workspace.ReadText(resultPath);
        if (!new Regex($"\\A## {title} result: [a-z-]+\\z", RegexOptions.CultureInvariant)
                .IsMatch(result.Split('\n')[0]))
        {
            throw new Refused($"The result does not start with '## {title} result: <status>'");
        }
        if (Encoding.UTF8.GetByteCount(result) > MaxResultBytes) throw new Refused("The result is too long");
        // HTML comments are removed when published.
        result = Guard.StripHtmlComments(result);

        List<string> literals = [ghToken];
        var leaked = Guard.FindSecrets(result, literals);
        // Nothing the agent produced is published, not even its text, when the result carries a credential.
        if (leaked.Count > 0) Log("the result contains a credential: not published");
        result = leaked.Count > 0
            ? RejectedResult(title, agent, leaked.Select(k => $"the result contained what looks like {k}"))
            : result;
        bool patchAllowed = leaked.Count == 0;

        if (leaked.Count == 0 && HasPlanCommitLine(result))
        {
            // Only the engine writes this line, under the heading, after its own push (ADR-0047 decision 7).
            Log("the result contains a 'Plan commit:' line");
            result = Guard.NeutralizeResult(RejectedResult(title, agent,
                ["the result contains a 'Plan commit:' line, which only the engine writes"]));
            patchAllowed = false;
        }
        else if (leaked.Count == 0 && ResultBlock.HasJsonFence(result))
        {
            // The JSON protocol (ADR-0047): the block is validated and the comment rebuilt by the engine.
            try
            {
                result = ResultBlock.CanonicalComment(result, agent, agentResult);
            }
            catch (ResultRejected rejected)
            {
                Log("the json result block was refused");
                result = Guard.NeutralizeResult(RejectedResult(title, agent, rejected.Reasons));
                patchAllowed = false;
            }
        }
        else
        {
            result = Guard.NeutralizeResult(result);
        }

        var status = YamlStatusOf(result);
        Log($"{agent} status: {(status.Length > 0 ? status : "unknown")}");

        string patch = $"{art}/changes.patch";
        bool hasPatch = workspace.FileExists(patch) && workspace.FileSize(patch) > 0;
        bool writer = agent is Roles.Planner or Roles.Developer;
        if (writer && hasPatch && status != "blocked" && patchAllowed)
        {
            var request = new DeliveryRequest(new IssueRef(target, issue), new PlanRef(pr, reference), bot);
            var defaultBranch = await host.DefaultBranchAsync(target, ct);
            var allowed = agent == Roles.Developer ? await PlanPathsAsync(request, ct) : "";
            var names = workspace.ReadText($"{art}/names.txt").Split('\n').ToList();
            var patchBytes = workspace.ReadBytes(patch);
            var reasons = ChangeValidation.Validate(new ProposedChange(agent, issue, names, allowed), patchBytes, literals);
            if (reasons.Count == 0 && agent == Roles.Developer)
            {
                reasons = await PlanBindingReasonsAsync(request, ct);
            }
            if (reasons.Count > 0)
            {
                Log("changes rejected");
                result = RejectedResult(title, agent, reasons);
            }
            else
            {
                var head = await PublishAsync(agent, request, defaultBranch, patch, ct);
                if (!string.IsNullOrEmpty(head))
                {
                    int newline = result.IndexOf('\n');
                    var first = newline < 0 ? result : result.Substring(0, newline);
                    var rest = newline < 0 ? "" : result.Substring(newline + 1);
                    result = $"{first}\nPlan commit: {head}\n{rest}";
                }
                var risky = Guard.RiskyFiles(names);
                if (risky.Count > 0)
                {
                    var listing = string.Join("\n", risky.Take(30).Select(p => $"- `{p}`"));
                    result += "\n### Files to review closely\n\n" +
                        "These files change dependencies, builds, CI or scripts, so a change here can run code. " +
                        "Read them before approving:\n\n" + listing + "\n";
                }
            }
        }

        workspace.WriteText(resultPath, result);
        await host.PostCommentAsync(target, thread, resultPath, ct);
    }

    // ----------------------------------------------------------------------- the readers of the trusted results

    static string RejectedResult(string title, string agent, IEnumerable<string> reasons)
    {
        var bullets = string.Join("\n", reasons.Select(r => $"- {r}"));
        return $"## {title} result: blocked\n\n```yaml\nstatus: blocked\n```\n\n" +
            $"The engine did not publish the changes of the {agent} agent:\n\n{bullets}\n";
    }

    // The `status:` of the first ```yaml fence of the result. Lines end at "\n" only (ME-72).
    static string YamlStatusOf(string result)
    {
        bool inside = false;
        foreach (var line in result.Split('\n'))
        {
            if (!inside)
            {
                inside = line.StartsWith("```yaml", StringComparison.Ordinal);
                continue;
            }
            if (line.StartsWith("```", StringComparison.Ordinal)) return "";
            var match = YamlStatus.Match(line);
            if (match.Success)
            {
                var value = TrailingComment.Replace(match.Groups[1].Value, "");
                return PyCompat.Strip(value).Trim('"');
            }
        }
        return "";
    }

    // A "Plan commit:" line in any of the text's lines, cut both on "\n" and as str.splitlines() cuts it. The stricter of
    // the two cuts is taken, so a separator cannot dodge the refusal; a false positive only makes delivery fail closed.
    public static bool HasPlanCommitLine(string text)
    {
        var lines = text.Split('\n').Concat(PyCompat.SplitLines(text));
        return lines.Any(line => PlanCommitHeader.IsMatch(line));
    }

    static string? PlanCommitOf(string body)
    {
        var lines = body.Split('\n', 3);
        if (lines.Length < 2) return null;
        var match = PlanCommitLine.Match(lines[1]);
        return match.Success ? match.Groups[1].Value : null;
    }

    // The body of the latest Planner result the engine's bot posted (the plan a human approved), or null.
    async Task<string?> LatestPlanAsync(DeliveryRequest request, CancellationToken ct)
    {
        var (target, issue) = request.Subject;
        var (pr, _) = request.Plan;
        var bot = request.Bot;
        if (bot.Length == 0) return null;
        List<Comment> found = [];
        foreach (var number in new[] { issue, pr }.Where(n => n.Length > 0))
        {
            found.AddRange((await host.CommentsAsync(target, number, ct)).Where(c =>
                c.AuthorLogin == bot && c.Body.StartsWith(Roles.ResultHeading(Roles.Planner), StringComparison.Ordinal)));
        }
        if (found.Count == 0) return null;
        return found.OrderBy(c => c.CreatedAt, StringComparer.Ordinal).Last().Body;
    }

    // The Developer's scope (ADR-0030): the `paths` of the latest Planner result the bot posted, a newline list. Empty when
    // there is no such result or its list cannot be read, so the Developer may change nothing.
    async Task<string> PlanPathsAsync(DeliveryRequest request, CancellationToken ct)
    {
        var body = await LatestPlanAsync(request, ct);
        if (body is null) return "";
        var paths = AgentYaml.YamlList(AgentYaml.YamlBlock(body), "paths");
        return string.Join("\n", paths ?? []);
    }

    // ADR-0047 decision 7: the Developer's patch applies only on the plan a human approved. The head of the plan branch must
    // be the plan commit named in the approved Planner result, or descend from it by commits this engine made.
    async Task<List<string>> PlanBindingReasonsAsync(DeliveryRequest request, CancellationToken ct)
    {
        var (target, issue) = request.Subject;
        var (pr, reference) = request.Plan;
        var body = await LatestPlanAsync(request, ct);
        if (body is null || reference.Length == 0) return [];
        var plan = PlanCommitOf(body);
        if (plan is null)
        {
            Log("the approved plan names no plan commit (posted before this check): not checked");
            return [];
        }
        repository.FetchBranch(reference);
        var head = repository.RemoteHead(reference);
        if (head == plan) return [];
        if (!repository.IsAncestor(plan, head))
        {
            return [$"the plan branch no longer contains the approved plan commit {plan.Substring(0, 12)}"];
        }
        var others = repository.CommitterAddressesBetween(plan, head)
            .Where(e => e != botEmail)
            .Distinct()
            .OrderBy(e => e, StringComparer.Ordinal)
            .ToList();
        if (others.Count > 0)
        {
            return
            [
                $"the plan branch has commits after the approved plan commit {plan.Substring(0, 12)} that the engine did not make",
            ];
        }
        return [];
    }

    // ----------------------------------------------------------------------- publishing

    // Applies the patch and pushes it. Returns the head commit of the plan branch for a Planner, else null.
    async Task<string?> PublishAsync(string agent, DeliveryRequest request, string defaultBranch, string patch, CancellationToken ct)
    {
        var (target, issue) = request.Subject;
        var (pr, reference) = request.Plan;
        repository.ConfigureIdentity(request.Bot, botEmail);
        string message = $"[forge] {agent} changes for #{issue}";
        string patchAbsolute = workspace.AbsolutePath(patch);

        if (agent == Roles.Planner && pr.Length == 0)
        {
            string branch = $"{PlanningBranchPrefix}{issue}";
            var existing = await host.OpenChangeProposalNumberAsync(target, branch, ct);
            if (existing is not null)
            {
                Log($"plan pull request #{existing} already exists: updating its branch (idempotent rerun)");
                repository.FetchBranch(branch);
                repository.CheckoutBranchFrom(branch, $"origin/{branch}");
                // A first-pass planner ran on the default branch, so its patch creates the plan folder from nothing. The new
                // plan replaces the old one: clear the folder (the only one it may touch) before applying.
                repository.RemovePath($".forge/requests/{issue}");
            }
            else
            {
                repository.CheckoutBranchFrom(branch, $"origin/{defaultBranch}");
            }
            repository.ApplyPatch(patchAbsolute);
            repository.Commit(message);
            repository.PushHeadTo(branch);
            if (existing is null)
            {
                var issueTitle = PyCompat.FirstCodePoints(await host.IssueTitleAsync(target, issue, ct), 200);
                await host.CreateDraftChangeProposalAsync(target, new DraftChangeProposal(defaultBranch, branch, $"[forge] {issueTitle}",
                    $"Plan for #{issue}, prepared by the Forge planner. Closes #{issue}"), ct);
            }
            return repository.Head();
        }

        if (pr.Length == 0) throw new Refused($"A pull request is required to publish {agent} changes");
        var info = await host.HeadOfAsync(target, pr, ct);
        if (info.Branch != reference) throw new Refused($"The pull request head is not {reference}");
        if (!info.IsOpen) throw new Refused("The pull request is not open");
        if (!info.IsFromThisRepository) throw new Refused("The pull request comes from a fork");
        if (!info.Title.StartsWith("[forge] ", StringComparison.Ordinal))
        {
            throw new Refused("The pull request title does not start with [forge]");
        }
        repository.FetchBranch(reference);
        repository.CheckoutBranchFrom(reference, $"origin/{reference}");
        repository.ApplyPatch(patchAbsolute);
        repository.Commit(message);
        repository.PushHeadTo(reference);
        return null;
    }
}
