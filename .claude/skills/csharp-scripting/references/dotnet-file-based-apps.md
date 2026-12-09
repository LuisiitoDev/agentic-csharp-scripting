# .NET 10+ File-Based Applications

File-based apps let you build, run, and publish a C# program from a single `.cs` file, with no `.csproj` or `.sln`. The
SDK synthesizes a virtual MSBuild project for the file. They have been in the .NET 10 SDK since release. The
`#:include` directive needs **SDK 10.0.300 or later**.

Sources: the Microsoft Learn page [File-based apps](https://learn.microsoft.com/en-us/dotnet/core/sdk/file-based-apps)
(its front matter shows `updated_at: 2026-11-23`), plus the checks noted as **(verified)**, run on SDK 10.0.401 on macOS.
Anything without that marker comes from the Learn page only.

> **Do Not Confuse with `.csx`:** File-based apps are standard compiled C# programs. They use `#:` directives (not
> `#r`/`#load`), lowercase `args` (not `Args`), and allow `namespace` declarations. Porting guide:
> [migrating-csx-to-file-based-apps.md](migrating-csx-to-file-based-apps.md).

---

## CLI

| Command | Behavior |
| :--- | :--- |
| `dotnet run --file app.cs` | Builds and runs `app.cs`. **Use `--file` in scripts** (see the next section). |
| `dotnet run --file app.cs -- a "b c"` | Passes `a` and `b c` to `args`. The `--` ends the `dotnet` options (verified). |
| `dotnet run app.cs` | Same as above, but runs the project in the current directory if there is one. |
| `dotnet app.cs` | Shorthand for `dotnet run app.cs`. |
| `echo 'Console.WriteLine(1);' \| dotnet run -` | Takes the program text from stdin. Stdin is the source, not data. |
| `dotnet build app.cs` | Builds only. **`--file` is not valid for `build`**: it fails with MSB1001 (verified). |
| `dotnet run app.cs --no-build` | Runs without rebuilding. Use after `dotnet build` for concurrent runs. |
| `dotnet publish app.cs` | Publishes to `artifacts/<name>/` next to the file. Native AOT by default. |
| `dotnet pack app.cs` | File-based apps set `PackAsTool=true` by default. Turn it off with `#:property PackAsTool=false`. |
| `dotnet clean app.cs` | Removes the build output of one app. |
| `dotnet clean file-based-apps [--days N]` | Removes cached output unused for N days (default 30). |
| `dotnet project convert app.cs [--dry-run] [-o dir]` | Copies the app into `<name>/<name>.csproj`. The original file is left in place. |
| `dotnet restore app.cs` | Restore also runs implicitly. `--no-restore` works with `build` and `run`. |
| `dotnet user-secrets set "Key" "value" --file app.cs` | Secrets ID is a hash of the file path. `user-secrets list` **prints the values**. |
| `dotnet nuget why app.cs <pkg>`, `dotnet package add\|list\|update\|remove --file app.cs` | Package management for the file (versions not stated on the page). |
| `dotnet reference add\|list\|remove --file app.cs ...`, `dotnet format app.cs` | Listed on the Learn page as .NET 11+. |

Launch profiles: a flat `app.run.json` next to the file is read by `dotnet run`. The profile is chosen by
`--launch-profile`, then `DOTNET_LAUNCH_PROFILE`, then the first profile in the file. A traditional
`Properties/launchSettings.json` wins if both exist (Learn page).

### Pitfall: a `.csproj` in the working directory (verified)

`dotnet run app.cs` looks at the current directory first. If it holds a `.csproj`, the command builds and runs that
project, and passes `app.cs` as an argument. In a test, the build failed. `dotnet run --file app.cs` always runs the file
(verified). Scripts and CI should always pass `--file`.

---

## Directives (top of the file)

Directives go at the top of the file, after an optional `#!` line (Learn page: "Place these directives at the top of the C# file").

| Directive | Purpose | Notes |
| :--- | :--- | :--- |
| `#:package Name@1.2.3` | NuGet package | `@*` takes the latest version. Omitting the version works only with `Directory.Packages.props`. |
| `#:sdk Microsoft.NET.Sdk.Web` | MSBuild SDK | Default `Microsoft.NET.Sdk`. `Microsoft.NET.Sdk.Web` also adds `*.json` as items. |
| `#:property Name=Value` | MSBuild property | Common: `Nullable`, `ImplicitUsings`, `PublishAot`, `TargetFramework`, `OutputPath`. Conditional form: `#:property LogLevel=$([MSBuild]::ValueOrDefault('$(LOG_LEVEL)', 'Information'))`. Quoted values with spaces need .NET 11. |
| `#:project ../Lib/Lib.csproj` | Reference a project or a directory that has one | |
| `#:include path` | Add files to the same compilation | **SDK 10.0.300+.** Globs are allowed, for example `#:include models/**/*.cs`. Paths are relative to the file that has the directive. Extension mapping: `.cs` → Compile, `.json` → None, `.resx` → EmbeddedResource, `.razor` → Content, `.dll` → Reference. |
| `#:ref path.cs` | Build another file as its own assembly and reference it | .NET 11+. Add `#:property OutputType=Library` to a library file that has no entry point. |
| `#:exclude pattern` | Not on the Learn page's list of directives | SDK 10.0.401 accepts it with a pattern that includes an extension (`lib/infra/**/*.cs`). A pattern without one (`lib/**`) fails with "Unrecognized file extension" (verified). Do not rely on it. |

Notes:
- Included `.cs` files can hold types, methods, and namespaces, but **not top-level statements**. Adding one gives
  `CS8802: Only one compilation unit can have top-level statements` (verified).
- Metadata on `#:include` (for example `CopyToOutputDirectory=PreserveNewest`) is rejected on SDK 10.0.401 with
  "Unrecognized file extension" (verified). The Learn page shows this form, so it may be a newer-SDK feature. Item
  metadata is listed as .NET 11+ for `#:package`, `#:project` and `#:ref`. Don't rely on it for `#:include`.
- Glob patterns in `#:include` **turn off file-based build caching** (Learn page). Explicit file lists keep caching.
- `#:sdk`, `#:property` and `#:package` may repeat across included files if the values match (Learn page).
- Aliases: `#:package System.CommandLine@2.0.1 Aliases=CommandLine` (.NET 11+), used with an `extern alias` declaration.

### Implicit build files

These apply to every file-based app beneath them, from the same directory and parent directories: `Directory.Build.props`,
`Directory.Build.targets`, `Directory.Packages.props`, `nuget.config`, `global.json`. Changes to them do not trigger a
rebuild (Learn page). Keep file-based apps out of a `.csproj` tree, or isolate them with their own `Directory.Build.props`.

---

## Language defaults (verified on SDK 10.0.401)

| Setting | Default for a file-based app | What to do |
| :--- | :--- | :--- |
| **Nullable** | **Enabled.** `string? x = null; return x;` gives `CS8603` without any directive. | dotnet-script code is nullable-oblivious. Add `#:property Nullable=disable` or fix the annotations. |
| **ImplicitUsings** | Enabled. `List<>`, LINQ, `Path`, `Task` and `Thread` compile with no `using`. | `System.Text` (`StringBuilder`) and `System.Text.RegularExpressions` (`Regex`) are **not** implicit. Add the `using`. |
| **PublishAot** | `true`. It applies to `publish`, but see the next section for `run`. | `#:property PublishAot=false` for scripts that run and print. |
| **args** | `string[]`. Top-level `return n;` sets the exit code. | |

---

## Native AOT and stdout (verified)

- `PublishAot` defaults to `true`, so publishing is Native AOT. Reflection-heavy code breaks under trimming or AOT. That
  means `JsonSerializer.Serialize(obj)` without a `JsonSerializerContext`, Newtonsoft.Json, and Roslyn scripting. Use
  `[JsonSerializable]` source generation, or set `PublishAot=false`.
- **`dotnet run` is affected too.** With the default, `dotnet run` restored `Microsoft.DotNet.ILCompiler` and printed
  `NU1903` ("known high severity vulnerability") warnings **to stdout**. With `#:property PublishAot=false` the output was
  clean.
- Build diagnostics, including warnings, go to **stdout**. Any warning that a build emits lands in a program's output
  stream. Keep scripts whose output is consumed free of warnings: set `Nullable` and `PublishAot` deliberately, then check
  a cold build's stdout.
- `CA2266` ("File-based program entry point should start with '#!'") appeared on a file that started with `#:include` and
  had no shebang. Give every entry point a shebang on line 1.

---

## Shebang (Unix)

```csharp
#!/usr/bin/env -S dotnet --
#:package Spectre.Console@0.50.0

using Spectre.Console;
AnsiConsole.MarkupLine("[green]Hello[/]");
```

- `-S` lets `env` split the rest of the line. Where `-S` is missing, use `#!/usr/bin/env dotnet`, but then `dotnet` may
  take arguments that match its own options.
- Line 1 must use LF. A CRLF line gives `env: dotnet\r: No such file or directory`. No BOM.
- `chmod +x app.cs && ./app.cs a b` works (verified with `-S`).

---

## Build output, caching, and concurrency

- Build output: `<temp>/dotnet/runfile/<appname>-<hash>/bin/<config>/`. `AppContext.BaseDirectory` is inside that folder
  (verified). Override with `--output` or `#:property OutputPath=...`.
- Publish output: `artifacts/<name>/` next to the file.
- The cache key covers the source content, the directives, the SDK version, and the implicit build files. Moving the file
  does not invalidate it (Learn page). So a cached build can keep a `[CallerFilePath]` value that points at the old
  location. A glob `#:include` turns the cache off, which avoids that.
- Two parallel runs can clash on output. Run `dotnet build app.cs` first, then start the parallel runs with
  `dotnet run app.cs --no-build`.
- Clear with `dotnet clean app.cs` or `dotnet clean file-based-apps`.

### Runtime facts (verified)

- `Environment.CurrentDirectory` stays the caller's working directory.
- Piped stdin reaches `Console.In`, under `dotnet run --file`, from any working directory.
- The exit code of `return n;` is passed through.

---

## Pattern: layered folders with `#:include`

The forge entry points in `src/agent/forge` use this layout (the port is in this repository):

```csharp
#!/usr/bin/env -S dotnet --
#:include domain/**/*.cs
#:include application/**/*.cs
#:include infrastructure/**/*.cs
#:property PublishAot=false
#:property Nullable=disable

var workspace = new FileWorkspace();
return ConfigureAgentUseCase.Execute(args, workspace.EnvironmentVariables(), workspace, new ClaudeAgentRuntime());
```

Only the entry file has top-level statements (an included file with them fails with CS8802). The library files declare one
type each. The glob lines replace an aggregator file such as `layers.csx`, but they turn off build caching.

---

## Graduating to a project

```bash
dotnet project convert app.cs --dry-run   # preview the .csproj
dotnet project convert app.cs             # writes ./app/app.csproj and copies the source
```

The conversion turns `#:sdk`, `#:package` and `#:property` into `<Project>`, `<PackageReference>` and `<PropertyGroup>`
elements. The original file is left in place.

---

## Official sources
- File-based apps: https://learn.microsoft.com/en-us/dotnet/core/sdk/file-based-apps
- `dotnet project convert`: https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-project-convert
- `dotnet clean`: https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-clean
