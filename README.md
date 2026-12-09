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

Optional variables:

| Name | Effect |
| :--- | :--- |
| `FORGE_SENSITIVE_PATHS` | Comma or newline separated path prefixes. Plans that touch them use a larger model. |
| `FORGE_MODEL_PLANNER`, `FORGE_MODEL_DEVELOPER`, `FORGE_MODEL_QA` | Pin a model tier: `small`, `medium` or `large`. |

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

## Layout

| Path | Contents |
| :--- | :--- |
| `.github/workflows/` | The reusable agent workflow and one entry point per agent. |
| `.github/actions/awf/` | Runs an agent CLI inside the firewall. |
| `.github/forge/` | The agent prompts and the shared runtime context. |
| `src/agent/forge/` | The engine: domain, application and infrastructure layers. See its [README](src/agent/forge/README.md). |
| `src/agent/run_agent.cs` | The runner for the agent CLI (Claude Code or Codex). |
| `src/agent/install/` | Installs the agent CLI. |

## Running the scripts locally

You need the .NET SDK 10.0.300 or later. Always pass `--file`.

```sh
dotnet run --file src/agent/forge/configure_agent.cs -- qa
AGENT=developer dotnet run --file src/agent/forge/choose_model.cs
```

## Status and limits

- The workflows have not completed a real run yet.
- Only Claude runs the agents. `FORGE_PROVIDER=codex` is recognized, but the forge refuses every role on Codex
  because it cannot enforce the agents' restrictions.
- The prompts still mention a BA stage, which has no workflow here.
- The orchestrator, intake, preflight and dashboard from `agentic-forge` are not ported.
