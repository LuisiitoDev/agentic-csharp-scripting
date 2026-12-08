# Dependencies, Assembly Resolution & NuGet

Managing assemblies and NuGet packages differs fundamentally across Roslyn scripting hosts, `dotnet-script`, and `.NET 10+` file-based apps. Always match the dependency mechanism to the host.

## Dependency Mechanisms by Host

| Host / Model | Local DLL Reference | NuGet Package Reference | File / Project Composition |
| :--- | :--- | :--- | :--- |
| **`csi.exe` / VS C# Interactive (2016+)** | `#r "path/to/Lib.dll"` | Not built-in (download DLL locally first, then `#r`) | `#load "other.csx"` |
| **Embedded `CSharpScript`** | `ScriptOptions.WithReferences(...)` or `#r` with `MetadataReferenceResolver` | Not built-in (host resolves assemblies or uses custom resolver) | `#load` (only if `SourceReferenceResolver` is configured) |
| **`dotnet-script` (`.csx`)** | `#r "path/to/Lib.dll"` | `#r "nuget: Package, 1.2.3"` | `#load "other.csx"`, `#load "nuget: ..."` |
| **`.NET 10+` File-Based App (`.cs`)** | `#:include path/to/Lib.dll` (SDK 10.0.300+) or `#:project` | `#:package Package@1.2.3` | `#:project ../Lib/Lib.csproj`, `#:include` (10.0.300+), `#:ref` (.NET 11+) |

---

## 1. `#r` Assembly References (`.csx` & Roslyn Hosts)

In `.csx` scripts, `#r` adds a compile-time and runtime assembly reference:

```csharp
// Relative or absolute DLL path
#r "./libs/MyUtilities.dll"

// Framework assembly name (primarily .NET Framework / csi.exe)
#r "System.Net.Http"
```

### Host-Specific Extensions in `dotnet-script`
`dotnet-script` extends `#r` with two community prefixes (not part of raw `CSharpScript` or `csi.exe`):
- **NuGet packages:** `#r "nuget: Newtonsoft.Json, 13.0.3"` (comma separator, **not** `@`)
- **Framework SDKs:** `#r "sdk:Microsoft.NET.Sdk.Web"` (brings ASP.NET Core shared framework assemblies into scope)

---

## 2. `#load` Script Composition (`.csx`)

`#load` pulls another `.csx` source file into the script compilation:

```csharp
#load "shared/helpers.csx"
#load "nuget: Some.Script.Package, 1.0.0" // dotnet-script only
```

### Key Behavioral Rules for `#load`
1. **Execution order:** Top-level statements in `#load`ed files run before the statements that follow `#load` in the parent script.
2. **Scoped `using` imports:** `using` statements inside a `#load`ed file apply *only* to that file; they do not pollute or propagate into the caller.
3. **Deduplication:** If `a.csx` and `b.csx` both `#load "common.csx"`, Roslyn deduplicates `common.csx` within the same submission.
4. **Embedded host requirement:** Bare `CSharpScript.RunAsync` uses `ScriptOptions.Default` without a directory-bound `SourceFileResolver`. Configure `.WithSourceResolver(...)` and `.WithMetadataResolver(...)` to support relative `#load` and `#r` paths.

---

## 3. `#:package` & MSBuild Resolution (`.NET 10+` File-Based Apps)

`.NET 10+` file-based apps use MSBuild and NuGet restore directly via the .NET SDK—not Roslyn's script directive parser:

```csharp
#:package Microsoft.Data.Sqlite@9.0.0
#:package Dapper@2.1.66
#:project ../Shared/Shared.csproj
```

Key differences from `dotnet-script`:
- **Syntax:** Uses `#:package Name@Version` (`@` separator, no quotes).
- **Full MSBuild graph:** Transitive dependencies, native assets (`runtimes/osx-arm64/native/*.dylib`, `win-x64`, `linux-x64`), source generators, and analyzers all work identically to a `.csproj` project.
- **Caching:** Restored assets and compiled binaries are cached under `<temp>/dotnet/runfile/<name>-<hash>/`. Clean stale caches with `dotnet clean file-based-apps`.

---

## 4. Assembly Resolution & Isolation in Embedded Roslyn Hosts

When hosting `Microsoft.CodeAnalysis.CSharp.Scripting` inside a larger application:

### Providing Base Paths for `#r` and `#load`
```csharp
var baseDir = Path.Combine(AppContext.BaseDirectory, "scripts");
var options = ScriptOptions.Default
    .WithFilePath(Path.Combine(baseDir, "main.csx"))
    .WithSourceResolver(new SourceFileResolver(ImmutableArray<string>.Empty, baseDir))
    .WithMetadataResolver(ScriptMetadataResolver.Default.WithBaseDirectory(baseDir));
```

### Avoiding Diamond Dependency Conflicts
- `CSharpScript` loads assemblies via `InteractiveAssemblyLoader` into the host `AssemblyLoadContext` by default.
- If the host already loaded `Newtonsoft.Json` v13.0.1 and a script `#r`s v13.0.3 from disk, version mismatches can occur.
- Register shared host assemblies explicitly via `loader.RegisterDependency(typeof(JsonConvert).Assembly)` and align versions with the host app.

### Version Compatibility Checklist
1. **Pin exact NuGet versions** in production scripts (`13.0.3`, not `*`) so builds remain deterministic.
2. **Check target framework alignment:** `Microsoft.CodeAnalysis.CSharp.Scripting` 5.0.x targets modern .NET / .NET Standard 2.0; `dotnet-script` 1.6.0 targets .NET 8.0 (rolling forward onto .NET 9/10 runtimes when roll-forward applies).
3. **Check `dotnet script --no-cache`:** If `dotnet-script` caches a stale NuGet resolution or script compilation after changing dependencies or SDKs, run `dotnet script --no-cache app.csx` to force a clean restore and compile.
4. **Native dependencies:** Embedded `CSharpScript` scripts that `#r` managed wrappers around native libraries (e.g., `Microsoft.Data.Sqlite` -> `e_sqlite3`) require the native `runtimes/<rid>/native/*` binary to be discoverable by the host's `.deps.json` or `AssemblyLoadContext.LoadUnmanagedDll`. For scripts needing native NuGet assets without writing a custom resolver, prefer `.NET 10+` file-based apps (`#:package`) or `dotnet-script` (`#r "nuget:..."`).

## Official Sources
- Roslyn Scripting API Samples (`dotnet/roslyn`): https://github.com/dotnet/roslyn/blob/main/docs/wiki/Scripting-API-Samples.md
- `dotnet-script` Documentation: https://github.com/dotnet-script/dotnet-script
- .NET File-Based Apps (`#:package`, `#:project`, `#:include`): https://learn.microsoft.com/en-us/dotnet/core/sdk/file-based-apps
