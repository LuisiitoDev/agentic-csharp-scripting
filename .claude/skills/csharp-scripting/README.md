# `csharp-scripting` Claude Code Skill

A comprehensive Claude Code skill for writing, executing, debugging, embedding, and organizing C# scripts and lightweight single-file C# programs without unnecessary `.csproj` boilerplate.

## What It Covers

- **Historical & Modern Context:** Bridges Mark Michaelis's foundational January 2016 *MSDN Magazine* article (*Essential .NET — C# Scripting*) with modern cross-platform tooling.
- **Four Execution Models Compared:**
  1. **`.NET 10+` File-Based Apps (`.cs`)** — Built-in SDK support (`dotnet run --file app.cs -- args`, `#:package`, `#:sdk`, `#:property`, `#:project`, `#:include` on SDK 10.0.300+, Native AOT on `publish`, `dotnet project convert`).
  - **Porting `.csx` to `.cs`:** a migration guide with a mapping table, the traps found in a real port, and a parity-check procedure.
  2. **`dotnet-script` (`.csx`)** — Cross-platform Roslyn `.csx` CLI and REPL (`#r "nuget: ..."`, `#load`, `Args`, `#!/usr/bin/env dotnet-script`).
  3. **Embedded Roslyn Scripting (`Microsoft.CodeAnalysis.CSharp.Scripting`)** — `CSharpScript`, `ScriptOptions`, `ScriptState<T>`, `CreateDelegate()`, `globals`, `CompilationErrorException`, and security boundaries.
  4. **`csi.exe` / Visual Studio C# Interactive** — Historical .NET Framework / Visual Studio REPL context.
- **Production Engineering & Security:** Explicit warnings that Roslyn/`AssemblyLoadContext` is **not** a security sandbox, assembly leak prevention via `ScriptRunner<T>`, Native AOT source generation, secret hygiene, `CancellationToken`, and troubleshooting.

## Structure

```text
csharp-scripting/
├── SKILL.md
├── references/
│   ├── csharp-scripting-fundamentals.md
│   ├── roslyn-scripting.md
│   ├── roslyn-scripting-api.md
│   ├── dotnet-file-based-apps.md
│   ├── migrating-csx-to-file-based-apps.md
│   ├── dependencies-and-assemblies.md
│   ├── patterns-and-best-practices.md
│   └── troubleshooting.md
├── examples/
│   ├── hello-world.csx
│   ├── http-client.csx
│   ├── json-processing.csx
│   ├── async-workflow.csx
│   ├── script-helpers.csx
│   ├── script-composition.csx
│   ├── file-based-app.cs
│   └── roslyn-evaluation.cs
└── README.md
```

## Installation

### Personal Skill (Available Across All Projects)

```bash
mkdir -p ~/.claude/skills
cp -R csharp-scripting ~/.claude/skills/csharp-scripting
```

### Project Skill (Shared via Git)

```bash
mkdir -p .claude/skills
cp -R csharp-scripting .claude/skills/csharp-scripting
```

## Usage in Claude Code

- **Automatic activation:** Ask Claude Code to write a standalone C# script, automate a CLI task in C#, create a `.NET 10` file-based app, debug a `.csx` directive error, or embed `CSharpScript`.
- **Explicit slash invocation:**
  ```text
  /csharp-scripting write a .NET 10 file-based script that audits log files and outputs JSON
  /csharp-scripting port this dotnet-script project to .NET 10 file-based apps and check the output against the originals
  /csharp-scripting debug CS0246 in my embedded CSharpScript evaluator
  ```
