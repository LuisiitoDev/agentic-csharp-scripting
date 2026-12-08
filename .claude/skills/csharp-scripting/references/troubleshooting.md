# Troubleshooting C# Scripting & File-Based Apps

Diagnostic guide for the most common errors across `.csx` scripts, `dotnet-script`, embedded `CSharpScript`, and `.NET 10+` file-based apps.

---

## 1. Unsupported Directives or Mixed Syntax

### Symptom: `CS1024: Preprocessor directive expected` or `Invalid directive '#:package'`
- **Cause:** Using `.NET 10+` directives (`#:package`, `#:sdk`, `#:property`, `#:include`) inside a `.csx` file (`dotnet-script` / `csi`), or placing `#:` directives *below* C# `using` statements or code.
- **Fix:**
  - In `.NET 10+` `.cs` file-based apps: place `#:` directives at the very top of the `.cs` file (only a `#!` shebang or leading comments/blank lines may precede them) and run with `dotnet run file.cs`.
  - In `.csx` scripts: use `#r "nuget: Package, Version"` (`dotnet-script`) instead of `#:package`.

### Symptom: `CS0103: The name 'Args' does not exist` (or `'args' does not exist`)
- **Cause:** Mixing up `Args` (capital `A`, `dotnet-script` / `csi` `.csx` global) with `args` (lowercase `a`, `.NET 10+` file-based `.cs` top-level program).
- **Fix:** Use `Args` in `.csx` scripts and `args` in `.cs` file-based apps.

### Symptom: `error CS7021: Cannot declare namespace in script code`
- **Cause:** Writing `namespace MyApp;` or `namespace MyApp { ... }` inside a `.csx` script.
- **Fix:** Remove the `namespace` wrapper in `.csx` files (Roslyn wraps script code inside a synthesized submission class), **or** switch to a `.NET 10+` `.cs` file-based app where `namespace` declarations are valid.

### Symptom: `error CS1002: ; expected` on `using var ...` at `.csx` top level
- **Cause:** In `.csx` script files, top-level variables are compiled as fields on the synthesized `Submission#0` class, and C# `using var` declarations are only valid for local variables inside a method or block.
- **Fix:** Use a block-scoped `using (var x = ...)` statement, or move `using var` inside a script function (`async Task<int> RunAsync()`). (In `.NET 10+` `.cs` file-based apps, `using var` works at top level because top-level statements compile inside `Program.<Main>$`).

---

## 2. Missing Assemblies & NuGet Resolution Failures

### Symptom: `CS0246` or `CS0234` (`'Linq'` / type not found) in embedded `CSharpScript`
- **Cause:** `ScriptOptions.Default` only includes core `System.Private.CoreLib` / minimal runtime references; assemblies like `System.Linq`, `System.Net.Http`, `System.Text.Json`, or `Microsoft.CSharp` are not referenced or imported automatically.
- **Fix:** Explicitly pass `.WithReferences(typeof(Enumerable).Assembly, typeof(HttpClient).Assembly, ...)` AND `.WithImports("System.Linq", "System.Net.Http", ...)` on `ScriptOptions`.

### Symptom: `CS0656: Missing compiler required member 'Microsoft.CSharp.RuntimeBinder.CSharpArgumentInfo.Create'`
- **Cause:** Using `dynamic` inside `CSharpScript` without referencing `Microsoft.CSharp`.
- **Fix:** Add `.WithReferences(typeof(Microsoft.CSharp.RuntimeBinder.Binder).Assembly)` and `.WithImports("System.Dynamic")`.

### Symptom: `#r "nuget: ..."` fails with `MetadataReference` / directive error in `csi.exe` or `CSharpScript`
- **Cause:** Native `csi.exe` and bare `Microsoft.CodeAnalysis.CSharp.Scripting` do **not** implement the `nuget:` resolver protocol.
- **Fix:** Run the script via `dotnet-script` (`dotnet script file.csx`), convert to a `.NET 10+` file-based app with `#:package`, or pass pre-resolved assembly paths via `ScriptOptions.WithReferences(...)`.

### Symptom: `#load` or `#r "local.dll"` fails in embedded `CSharpScript`
- **Cause:** `ScriptOptions.Default` has no directory-configured `SourceReferenceResolver` or `MetadataReferenceResolver`.
- **Fix:** Set `.WithSourceResolver(new SourceFileResolver(ImmutableArray<string>.Empty, baseDir))` and `.WithMetadataResolver(ScriptMetadataResolver.Default.WithBaseDirectory(baseDir))`.

---

## 3. Native AOT & Trimming Errors in `.NET 10+` File-Based Apps

### Symptom: `IL2026` / `IL3050` warnings or runtime `MissingMethodException` / `NotSupportedException` during `dotnet publish app.cs`
- **Cause:** `.NET 10+` file-based apps enable `PublishAot=true` by default. Reflection-heavy serialization (`JsonSerializer.Serialize(obj)` without a `JsonSerializerContext`, `Newtonsoft.Json`) or runtime code emission (`Microsoft.CodeAnalysis.CSharp.Scripting`) is incompatible with Native AOT trimming/compilation.
- **Fix:**
  - For `System.Text.Json`: generate a `JsonSerializerContext` (`[JsonSerializable]`), **or**
  - Disable Native AOT in the file header:
    ```csharp
    #:property PublishAot=false
    ```

---

## 4. SDK Version & Runtime Mismatches

### Symptom: `dotnet run app.cs` tries to look for a `.csproj` or fails to parse `#:` directives
- **Cause:** Running an SDK older than `.NET 10` (e.g., `.NET 8` or `.NET 9` SDK, possibly pinned by an ancestor `global.json`).
- **Fix:** Check `dotnet --version` and `dotnet --info`. Ensure `.NET 10.0.100+` is active (and `.NET SDK 10.0.300+` if using `#:include` or `#:exclude`).

### Symptom: `#:include` unrecognized in `.NET 10`
- **Cause:** `#:include` and `#:exclude` were introduced in `.NET 11` and backported to `.NET SDK 10.0.300+`; earlier `10.0.100`–`10.0.2xx` SDKs only support `#:package`, `#:sdk`, `#:property`, and `#:project`.
- **Fix:** Upgrade to `.NET SDK 10.0.300+` (or `.NET 11`), or convert to a standard `.csproj` with `dotnet project convert`.

### Symptom: Stale cache in `dotnet-script` or file-based apps
- **Fix:**
  - For `dotnet-script`: run `dotnet script --no-cache myscript.csx`.
  - For file-based apps: run `dotnet clean app.cs` (single app) or `dotnet clean file-based-apps` (directory cache).

---

## 5. Embedded `CSharpScript` Host Errors

### Symptom: `CompilationErrorException: error CS0122: '...' is inaccessible due to its protection level` for `globals`
- **Cause:** The `globalsType` class (or one of its properties/methods) was declared `internal` or `private` (for example, a type declared inside `Program` or a non-public top-level class).
- **Fix:** Declare the globals class and all exposed members `public`.

### Symptom: Host process memory climbs continuously across repeated evaluations
- **Cause:** Calling `CSharpScript.EvaluateAsync(dynamicCode)` repeatedly emits a new non-unloadable dynamic assembly on every call.
- **Fix:** Cache compiled `ScriptRunner<T>` delegates via `CSharpScript.Create<T>(...).CreateDelegate()` keyed by script hash, or isolate dynamic evaluations in a disposable worker process.

### Symptom: Shebang script fails on macOS/Linux with `env: dotnet\r: No such file or directory`
- **Cause:** CRLF (`\r\n`) line endings on line 1 (`#!/usr/bin/env dotnet`).
- **Fix:** Convert the file to LF (`\n`) line endings and ensure executable bit is set (`chmod +x script.cs`).
