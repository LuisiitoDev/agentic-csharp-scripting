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
model provider, reach the change host, reach package registries, make general network calls. Two capabilities,
web access and reading the process environment, are withheld from every role. No tool name, host, or permission
syntax appears in the domain or the application layer. `infrastructure/claude/ClaudeAgentRuntime.cs` translates a policy
into Claude Code's settings (tools, permission patterns, hosts), and it is the only place those names live.

## Model tiers

The router picks a tier, not a model: `small`, `medium` or `large`. A pin (`FORGE_MODEL_<ROLE>`) takes one of those tier names. It used to take `haiku`, `sonnet` or `opus`, so any repository variable that still says those will now be refused. The mapping from tier to model is in `infrastructure/claude/ClaudeModelCatalog.cs`, the only file that names a Claude model. Changing provider means writing a new catalog and passing it to `choose_model.cs`.

Two things outside this folder must match:

- The prompts are read from `<ENGINE_DIR>/.github/forge/agents/<role>.md`, so the engine needs `planner.md`,
  `developer.md` and `qa.md`.
- `schemas/agent-result.v1.schema.json` is this port's copy of the contract. The upstream copy in `agentic-forge` still
  lists the old roles and must be changed to match.

## Layers (dependencies point inward)

Files group related types together: a port sits with the records it returns, an enum with the table that uses it, and each folder holds the types of one concern. A file may hold several types when they belong together, such as an interface with its records or a set of exceptions. Each layer folder is grouped by concern. The grouping is only a folder name: everything compiles into one global namespace.

| Folder | Contents | Depends on |
| :--- | :--- | :--- |
| `domain/` | Pure rules, no IO. `json/` (`Json`, `JObject`, `JNumber`), `contracts/` (`Contract` with `ContractError`, `Contracts`, `ResultBlock` with `Fence`, `AgentYaml`), `safety/` (`Guard`, `ChangeValidation`), `routing/` (`ModelRouter` with the routing facts and tier strategies), `policy/` (`AgentPolicy` with `Capability` and the role table), `roles/` (`Roles`, the role names), `prompts/` (`PromptBuilder`), `text/` (`PyCompat`), `errors/` (`Errors.cs`, the failure types). | nothing |
| `application/ports/` | The ports the use cases need, each file with the records it returns: `IChangeHost` (with `Comment`, `Snapshot`, `ProposalHead`), `IRepository`, `IWorkspace`, `IAgentRuntime` (with `RuntimeSettings`), `IModelCatalog`. Each is named by what it does (`DefaultBranch`, `PostComment`, `ComparePatch`, ...). | domain |
| `application/usecases/` | The use cases: `FetchRequest`, `CollectChanges`, `Deliver`, and the `*UseCase` classes for configure, choose-model, build-prompt and validate-changes. Use cases never see a command, a flag, or a field of a host's JSON. | domain, ports |
| `infrastructure/process/` | `ProcessRunner.cs`: the `IProcessRunner` port, its `ProcessResult`, and the implementation. Runs commands without a shell. | domain |
| `infrastructure/git/` | `GitCliRepository` (implements `IRepository`): git's commands, `a/`/`b/` naming and NUL-separated output. | application, `process/` |
| `infrastructure/github/` | `GitHubCliHost` (implements `IChangeHost`): the GitHub commands, field lists and JSON shape. | application, `process/` |
| `infrastructure/claude/` | `ClaudeAgentRuntime` (implements `IAgentRuntime`) and `ClaudeModelCatalog` (implements `IModelCatalog`). The only files that name Claude tools, hosts or models. | application |
| `infrastructure/filesystem/` | `FileWorkspace` (implements `IWorkspace`): file system, environment, standard streams. | application |
| `schemas/` | The two engine contracts (`agent-result.v1`, `change-set.v1`), copied from `src/AgenticForge.Domain/Contracts/Schemas`. | — |
| `*.cs` (this folder) | One thin composition root per Python entry point. Each one includes the three layer folders with `#:include` globs (`domain/**/*.cs`, `application/**/*.cs`, `infrastructure/**/*.cs`), so no file lists them by hand and new subfolders need no registration. | all |

The compiler does not enforce the layers, so check them by hand: `domain/` must not name a type from `application/` or `infrastructure/`, and `application/` must not name a type from `infrastructure/`.

Library-only Python modules (`guard.py`, `result_block.py`, `contract.py`) have no entry script: they are domain code.

## Verification

Each port was run next to its Python original (`python3 -I`), on the same inputs and the same environment (`env -i`).
Stdout, stderr and the exit code are compared, and so are the files a script writes.

- `configure_agent`, `choose_model`, `build_prompt`, `validate_changes`, `collect_changes` (usage): 51 invocations. 50 are
  identical in stdout, stderr and exit code; the 51st is the crash case described below. The cases cover every agent and the error paths (unknown agent, bad pin, bad issue, a
  missing file, a missing argument).
- `collect_changes`: the patch and names files compared byte for byte (exec bit, symlinks, nested `.git`, binary files).
- The pure logic (guard, contract validation, result block rebuild): 51 shared cases, identical output. They include
  duplicate fields, the Unicode tag block (U+E0000–E007F), and control characters.
- `deliver`: result handling, refusals, and the publishing paths, run against a local bare repository with a stubbed
  `gh`. Covered: a planner's first pass, a developer change in scope, a developer change out of scope, a developer whose plan branch
  gained a foreign commit, a developer whose plan branch was reset, a `Plan commit:` line hidden behind U+2028, U+0085 and a
  vertical tab, and a secret in a patch. The pushed trees, posted bodies, `gh` call sequences and stderr match.
- `fetch_request`: the four written files compared byte for byte, with and without a pull request. The trust rules hold:
  a human's forged `## Planner result` is not trusted, hidden text is cleaned, and equal timestamps keep their order.

**Known difference.** When the original crashes on an unhandled error (for example a missing `ENGINE_DIR/context.md`),
both sides print nothing to stdout, but the crash text differs: a Python traceback against a .NET exception. The exit code
differs too. On an unhandled exception the .NET runtime aborts and exits 134 on macOS, where Python exited 1. A caller that
only checks for failure still sees one; a caller that tests for exit code 1 does not. Catching the exception in each entry
point and returning 1 would restore the old code. That was not done. This is the only comparison that does not match exactly.

**Port to .NET 10 file-based apps.** The entry points were moved from `dotnet-script` (`.csx`) to file-based apps (`.cs`),
built with SDK 10.0.401. The `.csx` originals are in this repository's history at commit `d94acf9`. A parity harness ran 37
cases against the original `dotnet-script` scripts and the port. The cases cover the usage and error paths of every entry
point, each role of `configure_agent`, `build_prompt` and `validate_changes` on fixtures, `choose_model` with and without a
result file, `collect_changes` on a pair of directories, and the failure paths of `fetch_request`, `deliver`, `run_agent` and
`install_agent`. `gh` was stubbed, and no agent CLI or `awf` was started. Each side ran with the same cleared environment and
inputs. The exit code, stdout, stderr and every file left behind were compared after normalising paths. 37 of 38 cases are
identical. The exception is the crash case above. Three more cases ran with `GITHUB_ACTIONS=true CI=true` set, and
`deliver` still finds its schema there. Not covered: the success paths of `fetch_request` and `deliver`, which need
a GitHub stub that returns real data, and the `awf` step of `run_agent`.

**Encoding.** Non-ASCII text (dashes, accented letters, CJK, emoji) in prompts and in stdin paths is identical under
`env -i`, `LANG=C.UTF-8` and `LANG=POSIX`. On this macOS machine the `dotnet` CLI itself crashes under `LANG=C`, before any
script runs, so the port cannot run in that locale here. Python can.

**Upstream behaviour kept as it is.** `names.txt` lists a deleted file as `ev/null`, not as its path: the `n[2:]` slice in
`collect_changes.py` cuts `/dev/null`. The consequence is that `validate_changes` refuses the `ev/null` entry (it is outside
the plan's paths), so a Planner or Developer patch that deletes a file is always refused. The deleted path itself is never
checked against the plan scope. The port reproduces this exactly; changing it is a decision for the owners.

These checks used stub `gh` binaries and local repositories. No real GitHub call was made. The check scripts live in the
scratch directory, outside this repository.
