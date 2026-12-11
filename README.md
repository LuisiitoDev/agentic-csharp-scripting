# agentic-csharp-scripting

A system for designing, executing, and governing software development processes using specialized agents.

This repository is the **engine**: it runs agents against another repository (the **target**) from GitHub Actions. The
target needs no workflow files and no secrets. Everything is written in C# as .NET 10 file-based apps.

## The agents

| Agent | What it does | What it publishes in the target |
| :--- | :--- | :--- |
| `planner` | Turns a request issue into a spec, a plan and tasks. | A comment, and a draft pull request with `.forge/requests/<issue>/`. |
| `developer` | Implements the plan, only inside the paths the plan lists. | A comment, and commits on the plan branch. |
| `qa` | Checks the work against the plan. | A comment with its findings. |

Each run has two jobs. The `agent` job runs Claude Code inside the
[AWF firewall](.github/actions/awf/action.yml) with a read-only token. The `deliver` job validates the result and the
changes, then publishes them. Only `deliver` can write to the target.

## Setup (once)

1. **Register a GitHub App** with repository permissions: Contents, Issues and Pull requests (read and write), and
   Actions, Code scanning alerts and Dependabot alerts (read). No webhook is needed.
2. **Install the App** on every target repository.
3. **Configure this repository:**

   | Kind | Name | Value |
   | :--- | :--- | :--- |
   | Variable | `FORGE_APP_ID` | The App's client ID |
   | Secret | `FORGE_APP_KEY` | The App's private key (the whole `.pem` file) |
   | Secret | `CLAUDE_CODE_OAUTH_TOKEN` | From `claude setup-token` |
   | Secret | `FORGE_MEMORY_KEY` | Only with `FORGE_MEMORY=true`. 32 random bytes in base64. See [Memory](#memory). |

Optional variables:

| Name | Effect |
| :--- | :--- |
| `FORGE_SENSITIVE_PATHS` | Comma or newline separated path prefixes. Plans that touch them use a larger model. |
| `FORGE_MODEL_PLANNER`, `FORGE_MODEL_DEVELOPER`, `FORGE_MODEL_QA` | Pin a model tier: `small`, `medium` or `large`. |
| `FORGE_EFFORT_PLANNER`, `FORGE_EFFORT_DEVELOPER`, `FORGE_EFFORT_QA` | Pin how hard the model thinks: `low`, `medium`, `high`, `xhigh` or `max`. Unset keeps the model's default. Lower effort spends fewer tokens; see [Token usage](#token-usage). |
| `FORGE_MEMORY` | `true` gives the agents a memory of each target that lasts across runs. See [Memory](#memory). |

## Token usage

Every run records what it spent: turns, input and output tokens, cache writes and reads, and Claude Code's estimated
cost. The numbers are in the job's summary page and in `usage.json` in the `agent-result` artifact. The cost is Claude
Code's own estimate, not a bill; with a subscription token the run spends plan usage, not money.

What the engine does to keep runs small:

- Claude Code gets only the built-in tools a role is allowed (`--tools`), so subagents, task lists and the other
  built-ins are neither offered to the model nor described in every request.
- The runtime context asks the agents to search before reading, read only what they need, and keep command output short.
- `FORGE_EFFORT_<ROLE>` lowers a role's effort. Try `medium` on one role, compare `usage.json` and the result's quality
  over a few runs, and keep it only if the results hold up.

## MCP servers

The agents can use MCP servers. Each server is one entry in
[McpServers.cs](src/agent/forge/infrastructure/claude/McpServers.cs): its pinned npm package, the command the package
installs, its environment (each value read from an engine variable) and the tools each capability grants. To add one:

1. Add a capability for it in [Capability.cs](src/agent/forge/domain/policy/Capability.cs) (or two, to split reading
   from writing), and grant it to the roles that need it in [AgentPolicy.cs](src/agent/forge/domain/policy/AgentPolicy.cs).
2. Add its entry to `McpServers.All`. Pin an exact version, and list the hosts it must reach if it is not local.
3. If it needs a value, map its variable to an engine variable and set that variable in the `Configure the agent` step
   of the workflow. A server whose variables are empty does not start.

`configure_agent` turns the servers a role may use into the allowed tools (`mcp__<server>__<tool>`; Claude Code refuses
any other), the firewall hosts, an MCP config, and the packages to install. The action installs those packages before the
run, outside the firewall. Claude Code always runs with `--strict-mcp-config`, so an MCP config in the target never
loads. Each server starts under `env -i`, with only `PATH`, `HOME` and its own variables, because a server otherwise
inherits Claude's environment and its tokens. A server's environment lands in a file the agent can read, so a server
that needs a secret is not supported yet. Only the server package is pinned: npm resolves its dependencies at install
time, within the ranges the package declares.

## Memory

With `FORGE_MEMORY=true`, each run gets the
[reference memory server](https://www.npmjs.com/package/@modelcontextprotocol/server-memory): a knowledge graph in one
file, kept per target in the Actions cache of this repository. Agents search it before they work and record what they
verified about the target, such as conventions, layout and pitfalls. They never store commands.

Memory is private. It is cached only in sealed form: AES-256-GCM with the secret `FORGE_MEMORY_KEY`, bound to the
target, by [memory_seal.cs](src/agent/forge/memory_seal.cs) in its own step outside the firewall. The plain file exists
only on the runner during the run, and the agent never sees the key. A stored memory that does not open (another key,
another target, or a changed file) is dropped with a warning and the run starts empty. With memory on and no valid key,
the run fails. Create the key once:

```sh
openssl rand -base64 32 | gh secret set FORGE_MEMORY_KEY
```

Changing the key makes every stored memory unreadable, which is also the way to wipe them all at once.

| Role | Memory |
| :--- | :--- |
| `planner`, `qa` | Read and write. The file is saved after a successful run. |
| `developer` | Read only. It gets no write tools, and its copy is never saved. |

What an agent saves steers later runs, and the agents read untrusted request text. So the agents are told to store only
facts they verified, never request text or instructions, and to treat what they read as untrusted data. The Developer,
the role that edits code, cannot write memory at all.

Limits: cache entries are evicted after 7 days without use, so memory of a target nobody touches for a week is lost.
Two runs on the same target at the same time each save their own copy, and the later one wins. To reset a target's
memory, delete its `forge-memory/<owner>/<repo>/` entries in **Actions → Caches**.

## Running a request

Open an issue in the target that describes the request, and note its number. Then run the workflows from this
repository, in order. `N` is the issue number, `P` the number of the plan pull request and `B` its branch.

```sh
gh workflow run forge-planner-claude   -f target=owner/repo -f issue=N -f thread=N
# Review the plan pull request before you continue.
gh workflow run forge-developer-claude -f target=owner/repo -f issue=N -f thread=N -f pr=P -f ref=B
gh workflow run forge-qa-claude        -f target=owner/repo -f issue=N -f thread=N -f pr=P -f ref=B
```

You can also start them from the **Actions** tab.

## Security notes

- **The steps are started by hand.** Nothing enforces a human approval between the planner and the developer, and
  there is no allowlist of targets. Whoever can run these workflows can point them at any repository where the App is
  installed.
- **This repository is public, so its run logs and artifacts are not private.** The `agent-result` artifact holds the
  agent's result and its patch. Do not run it against a private target from a public engine repository.
- **Treat request text as untrusted.** The agent reads it from files, and only results posted by the App's bot are
  trusted as earlier agent output.
- **Changes to `main` go through a pull request**, because the workflows here use the App's key.
- **Memory is encrypted at rest.** The Actions cache only ever holds the sealed copy, and the key is a secret. A fork
  pull request's workflow can restore the cache but gets no secrets, so it cannot read it. Anyone who can run a workflow
  here with secrets can read it, as they can already use the App's key. Memory does not change the point above: an
  agent can still quote what it read into its result, which is a public artifact.

## Layout

| Path | Contents |
| :--- | :--- |
| `.github/workflows/` | The reusable agent workflow and one entry point per agent. |
| `.github/actions/awf/` | Runs an agent CLI inside the firewall. |
| `.github/forge/` | The agent prompts and the shared runtime context. |
| `src/agent/forge/` | The engine: domain, application and infrastructure layers. See its [README](src/agent/forge/README.md). |
| `src/agent/run_agent.cs` | The runner for the agent CLI (Claude Code or Codex). |
| `src/agent/run_agent_tests.cs`, `src/agent/forge/forge_tests.cs` | Checks of the runner's arguments and usage record, and of the effort pin. |
| `src/agent/install/` | Installs the agent CLI. |

## Running the scripts locally

You need the .NET SDK 10.0.300 or later. Always pass `--file`.

```sh
dotnet run --file src/agent/forge/configure_agent.cs -- qa
AGENT=developer dotnet run --file src/agent/forge/choose_model.cs
dotnet run --file src/agent/run_agent_tests.cs
dotnet run --file src/agent/forge/forge_tests.cs
```

## Status and limits

- The workflows have not completed a real run yet.
- Only Claude runs the agents. `FORGE_PROVIDER=codex` is recognized, but the forge refuses every role on Codex
  because it cannot enforce the agents' restrictions.
- The prompts still mention a BA stage, which has no workflow here.
- The orchestrator, intake, preflight and dashboard from `agentic-forge` are not ported.
