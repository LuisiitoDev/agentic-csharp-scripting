#!/usr/bin/env -S dotnet --
#:include domain/**/*.cs
#:include application/**/*.cs
#:include infrastructure/**/*.cs
#:property PublishAot=false
#:package Octokit@14.0.0
#:property Nullable=enable
// Port of .github/forge/orchestrate.cs of agentic-forge (ADR-0034): the Forge orchestrator. Deterministic routing; no model
// runs here. Host: .NET 10 file-based app. Run from the repository root: dotnet run --file src/agent/forge/orchestrate.cs
//
// Env (set by .github/workflows/forge-orchestrator.yml):
//   FORGE_KIND                 human | resume
//   TARGET, ISSUE              the request: owner/name and issue number (validated)
//   TARGET_TOKEN               GitHub App token scoped to TARGET only: labels, notes, results, access
//   ENGINE_TOKEN               the token of this repository, used only to dispatch and follow the agent workflows
//   ENGINE_REPO, ENGINE_REF    this repository, and the ref the orchestrator runs on (the agents run on it too)
//   FORGE_BOT_LOGIN            the App's bot login: only its comments are trusted results
//   RUN_URL                    link to this orchestrator run, for the notes it posts
//   P_LABEL, P_SENDER          human: the label added and who added it (checked against the issue's events)
//   P_AGENT, P_SINCE, P_STAGES, P_WAITED   resume: a wait an earlier run handed off (ADR-0028)
// Policy (engine configuration, never read from the target):
//   FORGE_ALLOW_SELF_APPROVAL  "true" lets the opener of a request approve its plan (ADR-0012). Default: false
//   FORGE_SENSITIVE_PATHS      path prefixes, comma or newline separated (ADR-0012). Default: none
// Waiting for the agent runs (ADR-0018, ADR-0028), all optional:
//   FORGE_AWAIT                "1" turns the wait on. Default: off
//   AWAIT_INTERVAL             seconds between polls. Default: 20
//   AWAIT_FIND_TRIES           polls to find the dispatched run. Default: 9
//   AWAIT_MAX                  seconds to wait for one agent run. Default: 5400
//   FORGE_MAX_STAGES           agent runs in one orchestration. Default: 12
//   FORGE_TOKEN_BUDGET         seconds after which the wait is handed to a new run, never above 3300. Default: 3300
//   GITHUB_API_URL             the API root. Default: https://api.github.com

using System.Globalization;
using System.Text.Json;

var environment = new Dictionary<string, string>(StringComparer.Ordinal);
foreach (System.Collections.DictionaryEntry entry in Environment.GetEnvironmentVariables())
    environment[(string)entry.Key] = (string?)entry.Value ?? "";

try
{
    var kind = EnvVars.Optional(environment, "FORGE_KIND");
    var subject = new IssueRef(EnvVars.Required(environment, "TARGET"), EnvVars.Required(environment, "ISSUE"));
    if (!InputRules.IsRepository(subject.Target) || !InputRules.IsNumber(subject.Issue))
        throw new Refused("bad inputs");

    var apiBase = new Uri(Optional("GITHUB_API_URL", "https://api.github.com"));
    var targetToken = EnvVars.Required(environment, "TARGET_TOKEN");
    var targetClient = GitHubClients.Create(targetToken, apiBase);
    var engineClient = GitHubClients.Create(EnvVars.Required(environment, "ENGINE_TOKEN"), apiBase);
    var ports = new OrchestratorPorts(
        new GitHubRequestBoard(targetClient),
        new GitHubAccessRegistry(targetClient),
        new GitHubHost(targetToken, apiBase),
        new GitHubAgentRuns(engineClient, EnvVars.Required(environment, "ENGINE_REPO"), EnvVars.Required(environment, "ENGINE_REF")));

    var context = new RequestContext(
        subject,
        EnvVars.Required(environment, "FORGE_BOT_LOGIN"),
        EnvVars.Required(environment, "RUN_URL"),
        new ApprovalPolicy(Optional("FORGE_ALLOW_SELF_APPROVAL", "false") == "true", Optional("FORGE_SENSITIVE_PATHS", "")));
    var scope = new OrchestrationScope(context, ports, new ResultReader(ports, context), new RequestStages(ports, context));
    var agents = new AgentResults(scope);
    var waits = new RunWaits(scope, agents, WaitPolicyFromEnvironment(), WaitBudgetFromEnvironment());
    var orchestrate = new Orchestrate(new HumanEvents(scope, new ApprovalUseCase(scope), agents), waits);
    var cancellation = CancellationToken.None;

    switch (kind)
    {
        case "human":
            await orchestrate.RunHumanAsync(
                new HumanEvent(Optional("P_LABEL", ""), Optional("P_SENDER", "")), cancellation);
            return 0;
        case "resume":
            var resume = new ResumeState(
                Optional("P_AGENT", ""), Optional("P_SINCE", ""),
                AgentYaml.AsCount(Optional("P_STAGES", "")), AgentYaml.AsCount(Optional("P_WAITED", "")));
            return await orchestrate.RunResumeAsync(resume, cancellation) ? 0 : 1;
        default:
            ForgeLog.Info($"unknown kind {kind}");
            return 1;
    }
}
catch (Exception e) when (e is Refused or ForgeError or MissingVariable or KeyNotFoundException or JsonException
                              or FormatException or OverflowException or IOException)
{
    ForgeLog.Info($"error: {e.GetType().Name}: {e.Message}");
    return 1;
}

// The optional variable, or its default when it is unset or empty.
string Optional(string name, string fallback)
{
    var value = EnvVars.Optional(environment, name);
    return value == "" ? fallback : value;
}

// A positive whole number from the environment, or the fallback.
int Number(string name, int fallback) =>
    int.TryParse(Optional(name, ""), NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value > 0
        ? value
        : fallback;

WaitPolicy WaitPolicyFromEnvironment() => new(
    Optional("FORGE_AWAIT", "0") == "1",
    TimeSpan.FromSeconds(Number("AWAIT_INTERVAL", 20)),
    Number("AWAIT_FIND_TRIES", 9),
    TimeSpan.FromSeconds(Number("AWAIT_MAX", 5400)));

WaitBudget WaitBudgetFromEnvironment() => new(
    RunTiming.TokenBudget(Optional("FORGE_TOKEN_BUDGET", "")),
    Number("FORGE_MAX_STAGES", 12));
