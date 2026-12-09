// Use case: the delivery job of a Claude agent. It validates the result and the changes, publishes them, and posts the
// result. Port of .github/forge/claude/deliver.py.
//
// The agent never writes to the host; this is the only place that does, with a token scoped to the target.
// Run from the workspace: the target checkout is in target/, and ART is relative to it.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

sealed class Deliver
{
    const int MaxResultBytes = 60000;
    const string EngineEmail = "forge-agent@users.noreply.github.com"; // the identity publish() commits as
    const string PlanningBranchPrefix = "forge/issue-";

    static readonly Dictionary<string, string> Titles = new Dictionary<string, string>
    {
        { "planner", "Planner" }, { "developer", "Developer" }, { "qa", "QA" },
    };

    static readonly string[] Writers = { "planner", "developer" };

    static readonly Regex Repository = new Regex(@"\A[A-Za-z0-9._-]+/[A-Za-z0-9._-]+\z", RegexOptions.CultureInvariant);
    static readonly Regex Digits = new Regex(@"\A[0-9]+\z", RegexOptions.CultureInvariant);
    static readonly Regex HtmlComment = new Regex("<!--.*?-->", RegexOptions.Singleline | RegexOptions.CultureInvariant);
    static readonly Regex PlanCommitLine = new Regex("^Plan commit: ([0-9a-f]{40})$", RegexOptions.CultureInvariant);
    static readonly Regex PlanCommitHeader = new Regex(
        "^" + PyCompat.Space + "*plan" + PyCompat.Space + "+commit" + PyCompat.Space + "*:",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    static readonly Regex YamlStatus = new Regex("^status:" + PyCompat.Space + "*(.*)$", RegexOptions.CultureInvariant);
    static readonly Regex TrailingComment = new Regex(PyCompat.Space + "+#.*$", RegexOptions.CultureInvariant);

    readonly IChangeHost host;
    readonly IRepository repository;
    readonly IWorkspace workspace;
    readonly Contract agentResult;

    public Deliver(IChangeHost host, IRepository repository, IWorkspace workspace, Contract agentResult)
    {
        this.host = host;
        this.repository = repository;
        this.workspace = workspace;
        this.agentResult = agentResult;
    }

    static string Required(IDictionary<string, string> env, string name) =>
        env.TryGetValue(name, out var value) ? value : throw new MissingVariable(name);

    static string Optional(IDictionary<string, string> env, string name) =>
        env.TryGetValue(name, out var value) ? value ?? "" : "";

    void Log(string message) => workspace.WriteError($"[deliver] {message}\n");

    public void Execute(IDictionary<string, string> env)
    {
        string agent = Required(env, "AGENT"), target = Required(env, "TARGET");
        string issue = Required(env, "ISSUE"), thread = Required(env, "THREAD");
        string pr = Optional(env, "PR"), reference = Optional(env, "REF");
        string art = env.TryGetValue("ART", out var artValue) ? artValue : "artifacts";
        string bot = Optional(env, "FORGE_BOT_LOGIN");
        string ghToken = Optional(env, "GH_TOKEN");

        if (!Titles.ContainsKey(agent)) throw new Refused("unknown agent");
        bool inputsOk = Repository.IsMatch(target) && Digits.IsMatch(issue) && Digits.IsMatch(thread);
        if (!inputsOk || (pr.Length > 0 && !Digits.IsMatch(pr))) throw new Refused("bad inputs");

        string title = Titles[agent];
        string resultPath = $"{art}/result.md";
        string result = workspace.ReadText(resultPath);
        if (!new Regex($"\\A## {title} result: [a-z-]+\\z", RegexOptions.CultureInvariant)
                .IsMatch(result.Split('\n')[0]))
        {
            throw new Refused($"The result does not start with '## {title} result: <status>'");
        }
        if (Encoding.UTF8.GetByteCount(result) > MaxResultBytes) throw new Refused("The result is too long");
        // HTML comments are removed when published.
        result = HtmlComment.Replace(result, "");

        var literals = new List<string> { ghToken };
        var leaked = Guard.FindSecrets(result, literals);
        bool patchAllowed;
        if (leaked.Count > 0)
        {
            // Nothing the agent produced is published, not even its text: the result itself carries the credential.
            Log("the result contains a credential: not published");
            result = RejectedResult(title, agent, leaked.Select(k => $"the result contained what looks like {k}"));
            patchAllowed = false;
        }
        else
        {
            patchAllowed = true;
        }

        if (leaked.Count == 0 && HasPlanCommitLine(result))
        {
            // Only the engine writes this line, under the heading, after its own push (ADR-0047 decision 7).
            Log("the result contains a 'Plan commit:' line");
            result = Guard.NeutralizeResult(RejectedResult(title, agent,
                new[] { "the result contains a 'Plan commit:' line, which only the engine writes" }));
            patchAllowed = false;
        }
        else if (leaked.Count == 0 && ResultBlock.HasJsonFence(result))
        {
            // The JSON protocol (ADR-0047): the block is validated and the comment rebuilt by the engine.
            try
            {
                result = ResultBlock.CanonicalComment(result, agent, Guard.NeutralizeResult, agentResult);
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
        if (Array.IndexOf(Writers, agent) >= 0 && hasPatch && status != "blocked" && patchAllowed)
        {
            var defaultBranch = host.DefaultBranch(target);
            var allowed = agent == "developer" ? PlanPaths(target, issue, pr, bot) : "";
            var names = workspace.ReadText($"{art}/names.txt").Split('\n').ToList();
            var patchBytes = workspace.ReadBytes(patch);
            var reasons = ChangeValidation.Validate(agent, issue, names, allowed, patchBytes, literals);
            if (reasons.Count == 0 && agent == "developer")
            {
                reasons = PlanBindingReasons(target, issue, pr, reference, bot);
            }
            if (reasons.Count > 0)
            {
                Log("changes rejected");
                result = RejectedResult(title, agent, reasons);
            }
            else
            {
                var head = Publish(agent, target, issue, pr, reference, defaultBranch, patch);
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
        host.PostComment(target, thread, resultPath);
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

    static string PlanCommitOf(string body)
    {
        var lines = body.Split('\n', 3);
        if (lines.Length < 2) return null;
        var match = PlanCommitLine.Match(lines[1]);
        return match.Success ? match.Groups[1].Value : null;
    }

    // The body of the latest Planner result the engine's bot posted (the plan a human approved), or null.
    string LatestPlan(string target, string issue, string pr, string bot)
    {
        if (bot.Length == 0) return null;
        var found = new List<Comment>();
        foreach (var number in new[] { issue, pr }.Where(n => n.Length > 0))
        {
            found.AddRange(host.Comments(target, number).Where(c =>
                c.AuthorLogin == bot && c.Body.StartsWith("## Planner result:", StringComparison.Ordinal)));
        }
        if (found.Count == 0) return null;
        return found.OrderBy(c => c.CreatedAt, StringComparer.Ordinal).Last().Body;
    }

    // The Developer's scope (ADR-0030): the `paths` of the latest Planner result the bot posted, a newline list. Empty when
    // there is no such result or its list cannot be read, so the Developer may change nothing.
    string PlanPaths(string target, string issue, string pr, string bot)
    {
        var body = LatestPlan(target, issue, pr, bot);
        if (body == null) return "";
        var paths = AgentYaml.YamlList(AgentYaml.YamlBlock(body), "paths");
        return string.Join("\n", paths ?? new List<string>());
    }

    // ADR-0047 decision 7: the Developer's patch applies only on the plan a human approved. The head of the plan branch must
    // be the plan commit named in the approved Planner result, or descend from it by commits this engine made.
    List<string> PlanBindingReasons(string target, string issue, string pr, string reference, string bot)
    {
        var body = LatestPlan(target, issue, pr, bot);
        if (body == null || reference.Length == 0) return new List<string>();
        var plan = PlanCommitOf(body);
        if (plan == null)
        {
            Log("the approved plan names no plan commit (posted before this check): not checked");
            return new List<string>();
        }
        repository.FetchBranch(reference);
        var head = repository.RemoteHead(reference);
        if (head == plan) return new List<string>();
        if (!repository.IsAncestor(plan, head))
        {
            return new List<string> { $"the plan branch no longer contains the approved plan commit {plan.Substring(0, 12)}" };
        }
        var others = repository.CommitterAddressesBetween(plan, head)
            .Where(e => e != EngineEmail)
            .Distinct()
            .OrderBy(e => e, StringComparer.Ordinal)
            .ToList();
        if (others.Count > 0)
        {
            return new List<string>
            {
                $"the plan branch has commits after the approved plan commit {plan.Substring(0, 12)} that the engine did not make",
            };
        }
        return new List<string>();
    }

    // ----------------------------------------------------------------------- publishing

    // Applies the patch and pushes it. Returns the head commit of the plan branch for a Planner, else null.
    string Publish(string agent, string target, string issue, string pr, string reference, string defaultBranch, string patch)
    {
        repository.ConfigureIdentity("forge-agent", EngineEmail);
        string message = $"[forge] {agent} changes for #{issue}";
        string patchAbsolute = workspace.AbsolutePath(patch);

        if (agent == "planner" && pr.Length == 0)
        {
            string branch = $"{PlanningBranchPrefix}{issue}";
            var existing = host.OpenChangeProposalNumber(target, branch);
            if (existing != null)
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
            if (existing == null)
            {
                var issueTitle = PyCompat.FirstCodePoints(host.IssueTitle(target, issue), 200);
                host.CreateDraftChangeProposal(target, defaultBranch, branch, $"[forge] {issueTitle}",
                    $"Plan for #{issue}, prepared by the Forge planner. Closes #{issue}");
            }
            return repository.Head();
        }

        if (pr.Length == 0) throw new Refused($"A pull request is required to publish {agent} changes");
        var info = host.HeadOf(target, pr);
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
