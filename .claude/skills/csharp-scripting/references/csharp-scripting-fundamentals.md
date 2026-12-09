# C# Scripting Fundamentals

## Historical Context: Visual Studio 2015 Update 1 & the 2016 Article

In January 2016, Mark Michaelis published [*Essential .NET — C# Scripting*](https://learn.microsoft.com/en-us/archive/msdn-magazine/2016/january/essential-net-csharp-scripting) in *MSDN Magazine* following the release of Visual Studio 2015 Update 1. That release introduced Roslyn-backed interactive C# tooling:

- **`csi.exe`**: A command-line Read-Evaluate-Print Loop (REPL) and `.csx` runner shipped with MSBuild (`MSBuild\14.0\bin\csi.exe` in VS 2015, later under VS Build Tools / MSBuild paths).
- **Visual Studio C# Interactive Window**: An IDE-hosted REPL (`View | Other Windows | C# Interactive`) adding syntax highlighting, IntelliSense, and error squiggles on top of the same Roslyn scripting engine.
- **`.csx` Script Files**: Text files written in C# script dialect without `csproj` project files, `Program` classes, or explicit `Main` entrypoints.

### What Has Changed Since 2016

| Aspect | 2016 (`csi.exe` / VS Interactive) | Modern Ecosystem (2024–2026) |
| :--- | :--- | :--- |
| **Target Runtime** | .NET Framework (Windows / Visual Studio) | Cross-platform .NET 8 / 9 / 10+ (`dotnet-script`, `CSharpScript`, .NET 10 file-based apps) |
| **NuGet Resolution** | Manual download + `#r "path/to/Pkg.dll"` | `#r "nuget: Pkg, Ver"` (`dotnet-script`) or `#:package Pkg@Ver` (.NET 10 file-based apps) |
| **Default CLI Experience** | VS Developer Command Prompt (`csi`) | `dotnet run app.cs` (built into .NET 10+ SDK) or `dotnet script app.csx` (`dotnet-script`) |
| **Native Compilation** | JIT submission only | .NET 10+ file-based apps compile as full C# programs (Native AOT is the default for `publish`) |

> **Important:** `csi.exe` and the Visual Studio C# Interactive window remain Windows/.NET Framework heritage tools tied to Visual Studio/MSBuild. For cross-platform automation on modern .NET, use **.NET 10+ file-based apps** (`*.cs`) or **`dotnet-script`** (`*.csx`).

---

## Roslyn Scripting Architecture & `.csx` Execution Model

Roslyn C# Scripting is **not** an interpreted AST evaluator—it compiles C# script submissions into IL assemblies in memory and executes them via the CLR JIT.

### Submission Chains and Synthesized Classes

When Roslyn compiles a `.csx` script or REPL submission:
1. Each submission is wrapped in an internal compiler-generated class (conceptually `Submission#0`, `Submission#1`, etc.).
2. Top-level statements execute inside a synthesized async entry method (`Task<object>`), which is why **`await` works directly at top level** in `.csx` files and REPL prompts.
3. Top-level variables become fields on the submission instance, and top-level methods become methods on that submission class—allowing subsequent REPL submissions (`Submission#1`) to access state declared in `Submission#0`. Because top-level variables are **fields** (not method locals), `using var x = ...;` declarations are invalid at `.csx` top level (`CS1002`); use `using (var x = ...)` blocks or wrap `using var` inside a script function.
4. **Top-level `namespace` declarations are disallowed** in `.csx` scripts because the script body itself is already nested inside the generated submission type (unlike standard `.cs` files). You *can* declare `class`, `record`, `struct`, `enum`, and `interface` types inside a `.csx` file, and they compile as nested types of the submission class.

### Expression vs. Statement Return Semantics

A classic feature highlighted in the 2016 article and preserved in Roslyn scripting today:
- **Trailing semicolon omitted (`1 + 2` or `x = 42`)**: Treated as an expression whose value is returned (and printed by REPL hosts).
- **Trailing semicolon included (`Console.WriteLine("hi");`)**: Treated as a statement; returns `null` (unless an explicit `return value;` is executed).
- **Explicit `return`:** Valid at top level in `.csx` scripts to yield a `ScriptState.ReturnValue` (or exit a script submission early). Note that in `dotnet-script`, `return 0;` sets exit code when returning an `int`; in `.NET 10` file-based `.cs` apps, `return 1;` sets the process exit code just like top-level `Program.cs`.

---

## C# Interactive & REPL Commands

### `csi.exe` and Visual Studio C# Interactive
- `#help` — Lists available REPL commands and keyboard shortcuts (`Enter`, `Escape`, `UpArrow`, `DownArrow`, `Ctrl+Z` + `Enter` in 2016 `csi.exe` to abort multi-line input).
- `#r "Assembly.dll"` — Adds a metadata reference to an assembly.
- `#load "Script.csx"` — Loads and executes another `.csx` file in the current session.
- `#cls` / `#clear` — Clears the VS Interactive window.
- `#reset` — Resets the VS C# Interactive execution state back to a clean session while keeping command history.

Note from the 2016 article: `#load` brings declarations into the submission, whereas interactive `#reset` wipes runtime state. Also, `using` directives in a `#load`ed `.csx` file are scoped to that file and do **not** automatically leak into the calling script or REPL session.

### `dotnet-script` REPL (`dotnet script`)
- Launch REPL directly: `dotnet script`
- Seed REPL after running a script (preserves top-level symbols in the interactive session): `dotnet script myscript.csx -i`
- Multi-line input: Incomplete statements automatically continue on a `*` prompt.
- Supports `#r "nuget: Package, Version"` and `#load "nuget: ..."` dynamically inside the REPL.

---

## Comparing the Four Execution Models

| Dimension | `csi.exe` / VS Interactive | `dotnet-script` (`.csx`) | Embedded Roslyn (`CSharpScript`) | .NET 10+ File-Based App (`.cs`) |
| :--- | :--- | :--- | :--- | :--- |
| **Compiler Mode** | Roslyn Script | Roslyn Script | Roslyn Script | Standard Roslyn Program (`Program` top-level statements) |
| **File Extension** | `.csx` | `.csx` | `.csx` or string | `.cs` |
| **Directives** | `#r`, `#load` | `#r`, `#r "nuget:..."`, `#r "sdk:..."`, `#load` | `#r`, `#load` (if resolvers configured) | `#:package`, `#:sdk`, `#:property`, `#:project`, `#:include` (10.0.300+), `#:ref` (.NET 11+) |
| **Namespaces** | No top-level `namespace` | No top-level `namespace` | No top-level `namespace` | Full `namespace` support |
| **CLI Arguments** | `Args` (`IList<string>`) | `Args` (`IList<string>`) | Host-provided via `globals` | `args` (`string[]`) |
| **Debugger / IDE** | VS Interactive | VS Code OmniSharp / `.csx` | Host debugger | Full .NET SDK (`dotnet`, VS, VS Code C# Dev Kit) |
| **Publish / Binary** | None | `dotnet script publish` | Host app binary | `dotnet publish app.cs` (Native AOT by default) |

---

## Script Composition & Execution Order

In `.csx` scripts:
1. `#r` and `#load` directives must appear at the top of the script before regular C# code (after any `#!` shebang line).
2. `#load "helper.csx"` logically inserts the loaded file's declarations and top-level statements into the compilation in directive order.
3. Each `.csx` file maintains its own `using` namespace imports—a `#load`ed file's `using` directives do **not** apply to the parent script, and the parent's `using` directives do **not** automatically apply inside the `#load`ed file.
4. Repeatedly `#load`ing the same file in a diamond dependency graph is deduplicated by Roslyn's script loader so it executes once per submission.
5. In **embedded `CSharpScript`**, `#r` and `#load` only work if `ScriptOptions` has a `MetadataReferenceResolver` / `SourceReferenceResolver` configured with appropriate base paths (see [roslyn-scripting.md](roslyn-scripting.md)).

## Official Sources
- Mark Michaelis, *Essential .NET - C# Scripting* (MSDN Magazine, Jan 2016): https://learn.microsoft.com/en-us/archive/msdn-magazine/2016/january/essential-net-csharp-scripting
- Roslyn Scripting API Samples (`dotnet/roslyn`): https://github.com/dotnet/roslyn/blob/main/docs/wiki/Scripting-API-Samples.md
- `dotnet-script` Repository: https://github.com/dotnet-script/dotnet-script
- .NET File-Based Apps (Microsoft Learn): https://learn.microsoft.com/en-us/dotnet/core/sdk/file-based-apps
