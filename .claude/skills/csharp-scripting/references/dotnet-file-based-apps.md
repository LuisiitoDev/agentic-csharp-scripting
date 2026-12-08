# .NET 10+ File-Based Applications

Introduced in **.NET 10 SDK**, **file-based apps** let you build, run, debug, and publish C# programs directly from a `.cs` file without creating a `.csproj` or `.sln` file.

> **Do Not Confuse with `.csx`:** File-based apps are **standard compiled C# programs** built via an SDK-synthesized virtual MSBuild project. They use `#:` directives (not `#r`/`#load`), lowercase `args` (not `Args`), support `namespace` declarations, and compile with **Native AOT enabled by default** (`PublishAot=true`).

---

## CLI Workflow

| Command | Behavior |
| :--- | :--- |
| `dotnet run app.cs` | Restores (if needed), compiles, and runs `app.cs`. |
| `dotnet app.cs` | Shorthand for `dotnet run app.cs` (`.NET 10+` CLI). |
| `dotnet run app.cs -- --flag val` | Passes `--flag val` into `string[] args`. |
| `dotnet build app.cs` | Compiles `app.cs` without running it. |
| `dotnet publish app.cs` | Publishes a deployable executable (Native AOT by default). |
| `dotnet clean app.cs` | Cleans cached artifacts for `app.cs`. |
| `dotnet clean file-based-apps` | Removes stale file-based app build caches (e.g., `--days 30`). |
| `dotnet project convert app.cs` | Converts `app.cs` into a standard `.csproj` directory (`--dry-run`, `--force`, `-o <dir>`). |

### Build Artifact Caching
Because there is no local `bin/` or `obj/` folder next to standalone `.cs` files by default, the .NET SDK places generated build artifacts in the OS temp directory (under `<temp>/dotnet/runfile/<appname>-<hash>/`) unless overridden with `#:property OutputPath=...` or `--output`.

---

## Top-of-File `#:` Directives

Directives must appear at the top of the file before C# statements or `using` declarations (a Unix shebang `#!` may precede them on line 1).

### 1. `#:package` — NuGet Dependencies
```csharp
#:package Spectre.Console@0.50.0
#:package Humanizer@2.14.1
```
- Pin exact versions (`@1.2.3`) for reproducible scripts.
- Wildcard / floating versions (e.g., `@*`) are supported by MSBuild package syntax, though pinning is recommended for stability.

### 2. `#:sdk` — MSBuild Project SDK
Default SDK is `Microsoft.NET.Sdk`. Switch SDKs for Minimal APIs or worker services:
```csharp
#:sdk Microsoft.NET.Sdk.Web

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();
app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
app.Run();
```

### 3. `#:property` — MSBuild Properties
Configure compiler, runtime, or publish settings inline:
```csharp
#:property TargetFramework=net10.0
#:property Nullable=enable
#:property ImplicitUsings=enable
#:property PublishAot=false
#:property LangVersion=latest
```

### 4. `#:project` — Reference a Traditional `.csproj`
Reuse domain libraries or shared assemblies from an existing project or directory:
```csharp
#:project ../src/MyDomain/MyDomain.csproj
```

### 5. `#:include` & `#:exclude` (SDK `10.0.300+` / `.NET 11`)
Added in `.NET 11` and backported to `.NET SDK 10.0.300+`, allowing multi-file file-based apps without a `.csproj`:
```csharp
#:include helpers.cs
#:include models/**/*.cs
#:include appsettings.json CopyToOutputDirectory=PreserveNewest
#:exclude scratch/**
```
Extension mapping is automatic (`*.cs` -> `Compile`, `*.json` -> `None`, `*.resx` -> `EmbeddedResource`, `*.dll` -> `Reference`).

### 6. `#:ref` (`.NET 11+`)
In `.NET 11+`, `#:ref ./library.cs` builds another `.cs` file as a separate assembly reference (combining well with `#:property OutputType=Library` in the referenced file).

---

## Native AOT Default (`PublishAot=true`)

File-based apps enable **`PublishAot=true` by default** when publishing (`dotnet publish app.cs`), producing fast-starting, self-contained native executables.

**Practical impact:**
- **Compatible out of the box:** Standard BCL, `LINQ`, `HttpClient`, `System.Text.Json` with `[JsonSerializable]` source generators.
- **Incompatible with AOT trimming:** Reflection-based `JsonSerializer.Serialize(obj)` without a `JsonSerializerContext`, `Newtonsoft.Json` reflection, `Microsoft.CodeAnalysis.CSharp.Scripting`, dynamic `Assembly.Load`, or EF Core without AOT precompilation.
- **Fix:** Either add a `[JsonSerializable]` `JsonSerializerContext` **or** opt out explicitly:
  ```csharp
  #:property PublishAot=false
  ```

---

## Unix / macOS Executable Shebangs

Make a `.cs` file directly executable as a shell command:

```csharp
#!/usr/bin/env dotnet
#:property PublishAot=false

Console.WriteLine($"Args count: {args.Length}");
return 0;
```

```bash
chmod +x tool.cs
./tool.cs hello world
```

Note: Line 1 must use LF (`\n`), not CRLF (`\r\n`), on Linux/macOS.

---

## Graduating to a Full Project (`dotnet project convert`)

When a file-based app grows into a multi-file solution or needs unit tests:

```bash
dotnet project convert app.cs --dry-run   # preview generated .csproj
dotnet project convert app.cs             # creates ./app/app.csproj + moves app.cs
```

The CLI translates `#:sdk`, `#:package`, and `#:property` directives into standard `<Project>`, `<PackageReference>`, and `<PropertyGroup>` elements and strips the `#:` directives from the `.cs` file.

## Official Sources
- File-based apps (.NET SDK, Microsoft Learn): https://learn.microsoft.com/en-us/dotnet/core/sdk/file-based-apps
- `dotnet project convert` (.NET CLI, Microsoft Learn): https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-project-convert
- `dotnet clean` (.NET CLI, Microsoft Learn): https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-clean
