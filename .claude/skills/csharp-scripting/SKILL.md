---
name: csharp-scripting
description: >-
  Write, execute, debug, embed, and organize C# scripts and lightweight single-file C# programs
  without full .csproj boilerplate. Use when working with .csx scripts, dotnet-script, C#
  Interactive (csi), .NET 10+ file-based apps (dotnet run --file app.cs with #: directives),
  porting .csx scripts to file-based apps, or the Roslyn Scripting API (Microsoft.CodeAnalysis.CSharp.Scripting / CSharpScript).
license: MIT
compatibility: >-
  Requires the .NET 10 SDK 10.0.300+ for file-based apps (#:include), dotnet-script (global tool) for modern .csx execution,
  or Microsoft.CodeAnalysis.CSharp.Scripting for embedded Roslyn evaluation.
argument-hint: "[script-task-or-file-path]"
metadata:
  author: Senior .NET & Roslyn Engineering
  version: "1.1.0"
---

# C# Scripting & Lightweight Execution

Use C# as a first-class scripting, automation, and dynamic evaluation language without forcing every task into a multi-file `.csproj` solution.

> **Critical Architectural Rule:** Never conflate **Roslyn `.csx` scripts** (`#r`, `#load`, `Args`, submission classes) with **.NET 10+ file-based apps** (`.cs` files using `#:package`, `#:sdk`, `#:property`, `#:include`, `args`, compiled as standard C# top-level programs). They have different compilers/hosts, directive syntaxes, entry semantics, and AOT behavior. Porting between them is a rewrite of the directives and the entry point, not a rename: see [references/migrating-csx-to-file-based-apps.md](references/migrating-csx-to-file-based-apps.md).

## When to Use This Skill

Activate this skill whenever the user wants to:
- Write or run a quick C# automation script, CLI utility, HTTP probe, file processor, or data transformer without creating a `.csproj`.
- Author, debug, or organize `.csx` scripts using `dotnet-script`, `csi`, or Visual Studio C# Interactive.
- Build or troubleshoot **.NET 10+ file-based apps** (`dotnet run --file app.cs`, `#:` directives, `dotnet project convert`).
- Port `.csx` / `dotnet-script` code to **.NET 10+ file-based apps** (`#load` → `#:include`, `Args` → `args`, CI and action changes).
- Embed dynamic C# evaluation, expression engines, or REPLs inside a .NET host using `Microsoft.CodeAnalysis.CSharp.Scripting` (`CSharpScript`).
- Choose between `.csx`, .NET 10+ file-based apps, embedded Roslyn scripting, or a full `.csproj` project.

## Technology Decision Workflow

Follow this decision path before writing code or suggesting CLI commands:

```
Need C# without a full .csproj?
│
├─ 1. Embedding dynamic C# evaluation inside an existing .NET application?
│     └─ Use Roslyn Scripting API (`Microsoft.CodeAnalysis.CSharp.Scripting`)
│        • APIs: `CSharpScript`, `ScriptOptions`, `ScriptState<T>`, `ScriptRunner<T>`
│        • Note: NOT a security sandbox; isolate untrusted code out-of-process.
│
├─ 2. Running standalone C# CLI scripts / automation on .NET 10+ SDK?
│     └─ Prefer .NET 10+ File-Based Apps (`*.cs` + `dotnet run --file app.cs`)
│        • Built into the official .NET SDK (zero extra tools required).
│        • Directives: `#:package`, `#:sdk`, `#:property`, `#:project`, `#:include` (SDK 10.0.300+), `#:ref` (.NET 11+).
│        • Compiled C# program; Native AOT on `publish` (`PublishAot=true` default); `dotnet project convert`.
│
├─ 3. Need `.csx` script semantics, REPL (`dotnet script`), `#load` script composition,
│     or existing `dotnet-script` / Polyglot / Cake `.csx` compatibility?
│     └─ Use `dotnet-script` (`dotnet tool install -g dotnet-script`)
│        • Directives: `#r "nuget: Pkg, Ver"`, `#r "sdk:..."`, `#load "file.csx"`.
│        • Global `Args`, interactive REPL (`dotnet script` / `-i`), `#!/usr/bin/env dotnet-script`.
│
├─ 4. Windows / Visual Studio Interactive window or legacy MSBuild `csi.exe`?
│     └─ Use `csi.exe` / VS C# Interactive
│        • Historical (.NET Framework / VS Developer Command Prompt).
│        • Supports `#r "path.dll"`, `#load`, `#help`, `#reset`; NO built-in `#r "nuget:..."`.
│
└─ 5. Multi-project architecture, unit test suites, complex MSBuild targets, or team libraries?
      └─ Use a standard `.csproj` / `.sln` (or convert via `dotnet project convert app.cs`).
```

## Quick Syntax & Host Comparison

| Feature | Roslyn Scripting (`CSharpScript` / `csi`) | `dotnet-script` (`.csx`) | .NET 10+ File-Based App (`.cs`) |
| :--- | :--- | :--- | :--- |
| **Execution Model** | Roslyn script submission chain | Roslyn scripting host on modern .NET | Compiled C# program via virtual MSBuild project |
| **File Extension** | `.csx` (or in-memory string) | `.csx` | `.cs` |
| **CLI Command** | `csi script.csx` (VS/.NET Fx) or host app | `dotnet script app.csx` | `dotnet run --file app.cs -- args` (or `dotnet app.cs`) |
| **Shebang (Unix)** | N/A | `#!/usr/bin/env dotnet-script` | `#!/usr/bin/env -S dotnet --` |
| **NuGet Directive** | Not built-in (host provides refs) | `#r "nuget: Pkg, 1.2.3"` | `#:package Pkg@1.2.3` |
| **SDK Directive** | N/A | `#r "sdk:Microsoft.NET.Sdk.Web"` | `#:sdk Microsoft.NET.Sdk.Web` |
| **File Inclusion** | `#load "other.csx"` (if `SourceResolver` set) | `#load "other.csx"` | `#:include other.cs` or `#:include folder/**/*.cs` (SDK 10.0.300+) / `#:project` |
| **CLI Args Variable** | Host-defined (`globals`) or `Args` (`csi`) | `Args` (`IList<string>`) | `args` (`string[]`) |
| **Top-level `namespace`** | Disallowed in `.csx` | Disallowed in `.csx` | Allowed (standard C# file rules) |
| **Nullable Default** | Host-defined | Disabled (verified) | Enabled (verified): add `#:property Nullable=disable` when porting |
| **Native AOT Default** | Not supported (runtime Roslyn emit) | Not supported | On for `publish` (`PublishAot=true`); add `PublishAot=false` so `run` output stays clean |

## Coding Standards & Execution Guidelines

1. **Declare host prerequisites explicitly:** Always state whether a snippet targets `.NET 10+` (`dotnet run --file file.cs`, SDK 10.0.300+ when it uses `#:include`), `dotnet-script` (`dotnet script file.csx`), `csi`, or an embedded Roslyn host.
2. **Pin package versions:** Use explicit versions in `#r "nuget: Pkg, 1.2.3"` and `#:package Pkg@1.2.3` for reproducible scripts.
3. **Keep stdout clean in file-based apps:** Build diagnostics (warnings and errors) go to **stdout** (verified). With the default `PublishAot=true`, `dotnet run` also restores `Microsoft.DotNet.ILCompiler` and prints `NU1903` warnings there. For any script whose output is consumed (JSON, prompts, `$GITHUB_OUTPUT` lines), add `#:property PublishAot=false`, and in CI set `DOTNET_NOLOGO=1` and `DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1`. Native AOT still applies to `dotnet publish`, so reflection-heavy packages (`Microsoft.CodeAnalysis.CSharp.Scripting`, `Newtonsoft.Json`, non-source-generated `System.Text.Json`) need `System.Text.Json` source generation (`JsonSerializerContext`) before you publish them.
4. **Never treat Roslyn as a security sandbox:** `CSharpScript` and `AssemblyLoadContext` run in-process with host privileges. Never execute untrusted user code in-process; isolate untrusted scripts in containers or restricted worker processes with resource limits.
5. **Prevent assembly memory leaks in embedded hosts:** Repeatedly calling `CSharpScript.EvaluateAsync` with varying script text emits non-unloadable dynamic assemblies. Compile once with `CSharpScript.Create<T>` and reuse `ScriptRunner<T>` (`CreateDelegate()`).
6. **Manage resources and cancellation cleanly:** Pass `CancellationToken` to `RunAsync`/`EvaluateAsync` and async I/O calls, dispose `HttpClient` or reuse a single script-scoped instance, and return non-zero exit codes on failure.
7. **Keep secrets out of script source:** Read credentials from environment variables, secret vaults, or `dotnet user-secrets` (`dotnet user-secrets set "Key" "value" --file app.cs` for file-based apps) — never hardcode tokens or connection strings.
8. **Validate before claiming execution:** Only report a script or command as tested if you actually ran it in the target runtime (`dotnet run --file`, `dotnet script`, etc.). A project's `.csproj` in the working directory changes what `dotnet run app.cs` does, so use `--file` when you run from a folder that may have one.
9. **Nullable when porting:** `.csx` code written for dotnet-script assumes nullable is disabled. File-based apps enable it, so the same code gets `CS86xx` warnings on stdout. Add `#:property Nullable=disable`, or fix the annotations.

## Progressive Disclosure: Reference & Example Index

Load only the reference document needed for the user's specific task:

### Reference Guides
- **Foundations, REPL, `.csx` semantics & 2016 vs modern history:** Read [references/csharp-scripting-fundamentals.md](references/csharp-scripting-fundamentals.md)
- **Embedded Roslyn scripting architecture, state, globals, security & performance:** Read [references/roslyn-scripting.md](references/roslyn-scripting.md)
- **Roslyn Scripting API quick reference (`CSharpScript`, `ScriptOptions`, `ScriptState`, resolvers, diagnostics):** Read [references/roslyn-scripting-api.md](references/roslyn-scripting-api.md)
- **.NET 10+ file-based apps (`#:` directives, CLI, `--file`, AOT and stdout, shebangs, caching, `dotnet project convert`):** Read [references/dotnet-file-based-apps.md](references/dotnet-file-based-apps.md)
- **Porting `.csx` / dotnet-script code to file-based apps (mapping table, traps, parity checks, CI changes):** Read [references/migrating-csx-to-file-based-apps.md](references/migrating-csx-to-file-based-apps.md)
- **Dependencies, `#r` vs `#load` vs `#:package`, NuGet resolution & isolation:** Read [references/dependencies-and-assemblies.md](references/dependencies-and-assemblies.md)
- **Production patterns (HTTP, JSON, LINQ, files, DB, config, logging, security, disposal):** Read [references/patterns-and-best-practices.md](references/patterns-and-best-practices.md)
- **Diagnostics and fixes for common scripting, dependency, SDK, and host errors:** Read [references/troubleshooting.md](references/troubleshooting.md)

### Runnable Examples
- [examples/hello-world.csx](examples/hello-world.csx) — Minimal `.csx` script with `Args` handling (`dotnet-script` / `csi` compatible).
- [examples/http-client.csx](examples/http-client.csx) — Async REST API probing with `HttpClient`, timeouts, and `CancellationToken`.
- [examples/json-processing.csx](examples/json-processing.csx) — JSON parsing and serialization with `System.Text.Json` and LINQ.
- [examples/async-workflow.csx](examples/async-workflow.csx) — Multi-step async pipeline with cancellation, retry/backoff, and exit codes.
- [examples/script-composition.csx](examples/script-composition.csx) & [examples/script-helpers.csx](examples/script-helpers.csx) — `#load` composition and reusable utilities.
- [examples/file-based-app.cs](examples/file-based-app.cs) — Modern .NET 10+ compiled file-based app with `#:property`, shebang, JSON/LINQ, and `args` (runs with `dotnet run --file`).
- [examples/roslyn-evaluation.cs](examples/roslyn-evaluation.cs) — Embedded `CSharpScript` host demonstrating `ScriptOptions`, globals, state continuation, `CreateDelegate()`, and `CompilationErrorException` diagnostics.
