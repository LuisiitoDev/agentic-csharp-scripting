# Migrating `.csx` (dotnet-script) to .NET 10+ File-Based Apps

Use this guide when a project runs `.csx` scripts through `dotnet-script` and should move to `.cs` file-based apps
(`dotnet run --file app.cs`). The steps and traps come from porting the `src/agent` tree in this repository: 9 entry
points and about 60 library files, from `dotnet-script` 2.0.1 to SDK 10.0.401.

Requires **SDK 10.0.300 or later** for `#:include`.

---

## Mapping

| dotnet-script (`.csx`) | File-based app (`.cs`) | Notes |
| :--- | :--- | :--- |
| `#!/usr/bin/env dotnet-script` | `#!/usr/bin/env -S dotnet --` | Line 1, LF line endings, no BOM. |
| `#load "Lib.csx"` | `#:include Lib.cs` | Paths are relative to the file that has the directive. |
| `#load` of many files, through an aggregator such as `layers.csx` | Glob lines: `#:include domain/**/*.cs` | Globs turn off build caching (Learn page). Explicit lists keep caching but are long. |
| `#r "nuget: Pkg, 1.2.3"` | `#:package Pkg@1.2.3` | Pin the version. |
| `#r "sdk:Microsoft.NET.Sdk.Web"` | `#:sdk Microsoft.NET.Sdk.Web` | |
| `#r "path/Lib.dll"` | `#:include path/Lib.dll` | Learn page. Not tested here. |
| (a `.csproj` dependency) | `#:project ../Lib/Lib.csproj` | |
| `Args` (`IList<string>`), `Args.Count`, `Args[0]` | `args` (`string[]`), `args.Length`, `args[0]` | Passing `args` where `IList<string>` is expected compiles. Nothing else changes. |
| `dotnet script app.csx a b` | `dotnet run --file app.cs -- a b` | `--file` is needed when the working directory has a `.csproj` (verified). |
| Nullable off (dotnet-script default) | Nullable **on** | Add `#:property Nullable=disable` to match, or fix the annotations. |
| Default imports of the script host | Implicit usings are on, and you add the rest | `System.Text` and `System.Text.RegularExpressions` are not implicit (verified). |
| Top-level `return n;` | Same | Exit code. |
| Unhandled exception: exit 1 | **Exit 134** on macOS (the .NET runtime aborts) | Verified. If a caller checks for exit 1, catch exceptions in the entry point and return 1. |
| Build warnings do not reach stdout | Build diagnostics **go to stdout** | See the stdout trap below. |

---

## Traps (verified unless marked)

1. **Build noise on stdout.** The default `PublishAot=true` makes `dotnet run` restore `Microsoft.DotNet.ILCompiler`, and
   it prints `NU1903` warnings to stdout. A warning from the compiler does the same. Add `#:property PublishAot=false` to
   any script whose stdout is consumed. Check the output of a cold build.
2. **Nullable.** Code that compiled under dotnet-script with nullable off gets `CS86xx` warnings in a file-based app. Those
   warnings are printed to stdout (trap 1). Add `#:property Nullable=disable` first. Enable it later as a separate change.
3. **Top-level members in loaded files.** A `.csx` file can declare a top-level method, field or extension method outside
   any class, and it is a member of the script's submission class. In a `.cs` file, a method or field outside a type is not
   allowed, and top-level code is local to `Main`. A library type therefore cannot call a function defined in the entry
   file's top level. Move the helper into a static class in its own file (one type per file). The compiler reports every
   case. The port found none: its library files declared types only.
4. **Included files cannot have top-level statements.** `CS8802: Only one compilation unit can have top-level statements`
   (verified). Only the entry file runs code.
5. **Directive placement.** Directives must be at the top of the file, after the `#!` line. A `#:` directive below C#
   code is an error.
6. **`[CallerFilePath]` and caching.** The path is compiled into the app. A cached build can keep the old path after the
   file moves. Glob includes turn caching off, so the path is current. If you switch to explicit includes, a moved file
   could load a stale path. Learn page: "Moving files to different directories doesn't invalidate cache."
7. **Metadata on `#:include`.** `#:include x.json CopyToOutputDirectory=PreserveNewest` fails on SDK 10.0.401 with
   "Unrecognized file extension" (verified). Keep the glob includes, so the cache stays off, and locate data files through
   `[CallerFilePath]`, as `deliver` does. Or embed the data in the app.
8. **Parallel runs.** Run `dotnet build app.cs` once, then `dotnet run app.cs --no-build` in parallel (Learn page).
9. **The CLI banner.** Set `DOTNET_NOLOGO=1` and `DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1` in CI, so that output captured from
   `dotnet run` contains only the program's output. In a session with the first-run sentinel set, `dotnet run` printed no
   banner (verified), so this is for fresh machines.
10. **Working directory.** `Environment.CurrentDirectory` stays the caller's directory, and piped stdin reaches `Console.In`
    (verified). Nothing to change for scripts that read relative paths.

---

## Procedure

1. Rename each `.csx` to `.cs` with `git mv`. This keeps history.
2. Replace the shebang. Replace `#load` with `#:include`. Delete aggregator files (`layers.csx`) and their `#load` lines.
3. Add `#:property PublishAot=false` and `#:property Nullable=disable` to every entry point. Remove `#load` lines from the
   library files too.
4. Replace `Args` with `args` and `Args.Count` with `args.Length`.
5. Build each entry point cold: `dotnet build <file>`. It must print nothing on success.
6. Update the callers: CI steps, composite actions, and READMEs. Use `dotnet run --file <file> -- <args>`. Drop the
   dotnet-script install step. Set `DOTNET_NOLOGO`. Require `10.0.300` or later.
7. Run a parity check against the old scripts. Run both with the same cleared environment, the same inputs and the same
   working directory. Compare the exit code, stdout, stderr and the files each run leaves behind. The check should cover
   the usage and error paths, and it needs stubs for `gh` and the agent CLIs. Never let a test run something that changes
   the outside world.

---

## What the port in this repository chose

- **Glob includes** (`#:include domain/**/*.cs`) instead of explicit lists. Each entry point uses three glob lines. The
  cost is that every run compiles. A small app took 867 ms on a second run with globs and 208 ms with an explicit include
  (one timing, not a benchmark).
- **`[CallerFilePath]` kept** for the schema lookup in `deliver`. The alternative, copying the schema with
  `CopyToOutputDirectory`, is not available on SDK 10.0.401 (trap 7).
- **`.csx` example scripts left as they were** under `.claude/skills/csharp-scripting/examples`. They still document
  `dotnet-script`.
