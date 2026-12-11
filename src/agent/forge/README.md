# Forge agent scripts (C# port)

C# port of the Python scripts in `.github/forge/claude/` of the `agentic-forge` repository, plus
`.github/forge/agent_yaml.py` (the result-YAML reader that `choose_model` and `deliver` depend on). Each entry script
keeps the name, arguments, environment variables, output lines and exit codes of the Python script it replaces.

Host: .NET 10 file-based apps (SDK 10.0.300 or later, no `.csproj`). Run from the repository root, for example:

```sh
dotnet run --file src/agent/forge/configure_agent.cs -- qa
dotnet run --file src/agent/forge/deliver.cs         # with AGENT, TARGET, ISSUE, THREAD, ART, ... in the environment
```

Always pass `--file`. Without it, `dotnet run <file>` builds the `.csproj` in the current directory, when there is one,
and runs that instead. The `--` separates the arguments for the app from the `dotnet` options.

## Agents

The engine has three agents: `planner`, `developer` and `qa`. The BA agent is gone. The original `coder` is now
`developer`, and the original `reviewer` is now `qa`. Everything that names a role follows: the result heading
(`## Developer result:`, `## QA result:`), the role in `configure_agent`, `build_prompt`, `validate_changes` and
`choose_model`, the schema's role enum, and the model override variables (`FORGE_MODEL_DEVELOPER`, `FORGE_MODEL_QA`).

## Agent policy

A role's policy is stated as capabilities in one table in `domain/policy/AgentPolicy.cs`, keyed by the role names in `domain/roles/Roles.cs` and read through `AgentPolicy.For`: read files, edit files, run commands, reach the
model provider, reach the change host, reach package registries, make general network calls, read memory, write memory. Two capabilities,
web access and reading the process environment, are withheld from every role. No tool name, host, or permission
syntax appears in the domain or the application layer. `infrastructure/claude/ClaudeAgentRuntime.cs` translates a policy
into Claude Code's settings (tools, permission patterns, hosts), and it is the only place those names live.
`infrastructure/codex/CodexAgentRuntime.cs` refuses every role: Codex has no deny list, so it cannot withhold web access
or the process environment, and its sandbox is read-only, so it cannot edit files. A refusal is reported as `::error::`
with exit 1.

## Provider

`FORGE_PROVIDER` picks the provider: `claude` (the default when it is unset or empty) or `codex`. Any other value is
refused with `::error::` and exit 1. The names and their adapters are in one table, `infrastructure/providers/Providers.cs`,
which both entry points use. `AGENT` is not the provider: in the forge it names the role.

## Model tiers

`choose_model` also writes `effort=`: empty, or the level `FORGE_EFFORT_<ROLE>` pins (`low`, `medium`, `high`, `xhigh` or `max`, exact match). The runner passes it to Claude Code as `--effort`. The router picks a tier, not a model: `small`, `medium` or `large`. A pin (`FORGE_MODEL_<ROLE>`) takes one of those tier names. It used to take `haiku`, `sonnet` or `opus`, so any repository variable that still says those will now be refused. The mapping from tier to model is in `infrastructure/claude/ClaudeModelCatalog.cs` for Claude, the only file that names a Claude model, and in `infrastructure/codex/CodexModelCatalog.cs` for Codex. The Codex model ids are not set yet, so `choose_model` refuses a Codex tier until they are added. A new provider means one runtime, one catalog, and one line each in `infrastructure/providers/Providers.cs`.

Two things outside this folder must match:

- The prompts are read from `<ENGINE_DIR>/.github/forge/agents/<role>.md`, so the engine needs `planner.md`,
  `developer.md` and `qa.md`.
- `schemas/agent-result.v1.schema.json` is this port's copy of the contract. The upstream copy in `agentic-forge` still
  lists the old roles and must be changed to match.

## Layers (dependencies point inward)

Each file declares one type, named after it: an interface, a record, an enum, an exception and a class each get their own file.
Folders group the files by concern, and the grouping is only a folder name: everything compiles into one global namespace.

No method or constructor takes more than four parameters. When an input has more, it is a record that groups the values, such as `DeliveryRequest` (an `IssueRef` and a `PlanRef`, plus the bot), `PromptRequest`, `ProposedChange`, `RoutingInput` and `DraftChangeProposal`. A record's primary constructor counts as a constructor, so each record is kept to four members or fewer by nesting the groups that always travel together.

| Folder | Contents | Depends on |
| :--- | :--- | :--- |
| `domain/` | Pure rules, no IO. `json/` (`Json`, `JObject`, `JNumber`), `contracts/` (`Contract`, `ContractError`, `Contracts`, `ResultBlock`, `Fence`, `AgentYaml`), `requests/` (`IssueRef`, `PlanRef`), `safety/` (`Guard`, `ChangeValidation`, `ProposedChange`), `routing/` (`ModelRouter`, `RoutingFacts`, `RoutingInput`, `Tier`), `memory/` (`MemorySeal`), `policy/` (`AgentPolicy`, `Capability`), `roles/` (`Roles`), `prompts/` (`PromptBuilder`, `PromptRequest`), `text/` (`PyCompat`), `errors/` (one file per failure type). | nothing |
| `application/ports/` | The ports the use cases need, and the records they return, one per file: `IChangeHost` (with `Comment`, `Snapshot`, `ProposalHead`), `IRepository`, `IWorkspace`, `IAgentRuntime` (with `RuntimeSettings` and `McpSetup`), `IModelCatalog`. Each is named by what it does (`DefaultBranch`, `PostComment`, `ComparePatch`, ...). | domain |
| `application/` (shared) | `EnvVars`: the `Required` and `Optional` reads of the environment. `InputRules`: the shapes of a repository name and a number. `MemoryStore`: the memory file variable, and what a role may do with it. | domain |
| `application/usecases/` | The use cases: `FetchRequest`, `CollectChanges`, `Deliver`, and the `*UseCase` classes for configure, choose-model, build-prompt, validate-changes and seal-memory. Use cases never see a command, a flag, or a field of a host's JSON. | domain, ports, `application/` (shared) |
| `infrastructure/process/` | `IProcessRunner`, `ProcessResult` and `ProcessRunner`, one file each. Runs commands without a shell. | domain |
| `infrastructure/git/` | `GitCliRepository` (implements `IRepository`): git's commands, `a/`/`b/` naming and NUL-separated output. | application, `process/` |
| `infrastructure/github/` | `GitHubHost` (implements `IChangeHost`) over the Octokit REST client: the requests, paging and JSON shape. Reads `GH_TOKEN` and `GITHUB_API_URL` (default `https://api.github.com`, so GitHub Enterprise Server works too). | application, Octokit |
| `infrastructure/claude/` | `ClaudeAgentRuntime` (implements `IAgentRuntime`), `ClaudeModelCatalog` (implements `IModelCatalog`), and `McpServers` (with `McpServer`, `McpLaunch`): the MCP servers and the tools each capability grants. The only files that name Claude tools, hosts, models or MCP servers. | application |
| `infrastructure/codex/` | `CodexAgentRuntime` (refuses every role) and `CodexModelCatalog` (implements `IModelCatalog`; ids not yet set). The only files that name Codex. | domain, application |
| `infrastructure/providers/` | `Providers`: the `FORGE_PROVIDER` names mapped to their runtime and catalog. The only file that lists providers. | application, `claude/`, `codex/` |
| `infrastructure/filesystem/` | `FileWorkspace` (implements `IWorkspace`): file system, environment, standard streams. | application |
| `schemas/` | The two engine contracts (`agent-result.v1`, `change-set.v1`), copied from `src/AgenticForge.Domain/Contracts/Schemas`. | — |
| `*.cs` (this folder) | One thin composition root per Python entry point. Each one includes the three layer folders with `#:include` globs (`domain/**/*.cs`, `application/**/*.cs`, `infrastructure/**/*.cs`), so no file lists them by hand and new subfolders need no registration. | all |

The compiler does not enforce the layers, so check them by hand: `domain/` must not name a type from `application/` or `infrastructure/`, and `application/` must not name a type from `infrastructure/`.

Library-only Python modules (`guard.py`, `result_block.py`, `contract.py`) have no entry script: they are domain code.

## Verification

Two file-based test apps cover the token-usage settings: `src/agent/run_agent_tests.cs` (the arguments the runner
gives Claude Code and the usage record it reads back) and `forge_tests.cs` here (the effort pin and what `choose_model`
writes for it). Each exits 1 when a check fails. The rest of the behaviour is checked with a golden-output harness that
lives outside the repository.
It runs each case in its own work directory, under `env -i` with a fixed `PATH` and stub `npm`, `claude` and `codex`
binaries. GitHub calls go to a local mock REST server, selected with `GITHUB_API_URL`. The cases cover the usage and error paths of every entry point, each role of `configure_agent`,
`build_prompt` and `validate_changes`, `choose_model` with and without a result file, `collect_changes` on a pair of
directories, `fetch_request`, and `deliver`'s refusal and publishing paths against a local bare repository.

For each case the harness records stdout, stderr, the exit code, and the hash and contents of every file the run leaves
behind. A change is accepted when a run before it and a run after it produce identical output, checked with
`diff -r` on the two output directories.

**Unhandled errors.** An unhandled exception aborts the .NET runtime with exit code 134 on macOS, and the stack trace goes
to stderr. The entry points do not catch it, so a caller that tests for exit code 1 will not match.

**Encoding.** Non-ASCII text (dashes, accented letters, CJK, emoji) in prompts and in stdin paths is identical under
`env -i`, `LANG=C.UTF-8` and `LANG=POSIX`. On this macOS machine the `dotnet` CLI itself crashes under `LANG=C`, before any
script runs, so the port cannot run in that locale here. Python can.

**Upstream behaviour kept as it is.** `names.txt` lists a deleted file as `ev/null`, not as its path: the `n[2:]` slice in
`collect_changes.py` cuts `/dev/null`. The consequence is that `validate_changes` refuses the `ev/null` entry (it is outside
the plan's paths), so a Planner or Developer patch that deletes a file is always refused. The deleted path itself is never
checked against the plan scope. The port reproduces this exactly; changing it is a decision for the owners.
