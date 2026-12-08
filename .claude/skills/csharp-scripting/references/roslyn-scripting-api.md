# Roslyn Scripting API Quick Reference

Concise API map for `Microsoft.CodeAnalysis.CSharp.Scripting` and `Microsoft.CodeAnalysis.Scripting`.

## `CSharpScript` (`Microsoft.CodeAnalysis.CSharp.Scripting`)

Static factory and helper methods for creating, running, and evaluating C# scripts:

| Method | Return Type | When to Use |
| :--- | :--- | :--- |
| `Create(code, options?, globalsType?, assemblyLoader?)` | `Script<object>` | Pre-compile once, inspect diagnostics, or build a `ScriptRunner<object>`. |
| `Create<T>(code, options?, globalsType?, assemblyLoader?)` | `Script<T>` | Strongly typed script compilation and delegate creation. |
| `RunAsync(code, options?, globals?, globalsType?, cancellationToken?)` | `Task<ScriptState<object>>` | Run statements and retain `ScriptState` for `Variables` or `ContinueWithAsync`. |
| `RunAsync<T>(code, options?, globals?, globalsType?, cancellationToken?)` | `Task<ScriptState<T>>` | Run and capture both `ScriptState<T>` and typed `ReturnValue`. |
| `EvaluateAsync(code, options?, globals?, globalsType?, cancellationToken?)` | `Task<object>` | One-shot evaluation returning `object`. |
| `EvaluateAsync<T>(code, options?, globals?, globalsType?, cancellationToken?)` | `Task<T>` | One-shot evaluation returning `T`. |

All `Create` / `RunAsync` / `EvaluateAsync` overloads also accept a `Stream` instead of `string code` for loading script text from streams/files.

---

## `Script<T>` (`Microsoft.CodeAnalysis.Scripting`)

Represents a compiled or compilable script submission:

- `ImmutableArray<Diagnostic> Compile(CancellationToken cancellationToken = default)` — Compiles the script without executing it and returns compiler diagnostics (errors + warnings).
- `ScriptRunner<T> CreateDelegate(CancellationToken cancellationToken = default)` — Compiles and returns a reusable `Func<object?, CancellationToken, Task<T>>` delegate (`ScriptRunner<T>`).
- `Task<ScriptState<T>> RunAsync(object? globals = null, CancellationToken cancellationToken = default)` — Executes from a clean state.
- `Task<ScriptState<T>> RunFromAsync(ScriptState previousState, CancellationToken cancellationToken = default)` — Executes a compiled `Script<T>` chained onto an existing `ScriptState`.
- `Script<object> ContinueWith(string code, ScriptOptions? options = null)` / `ContinueWith<TResult>(...)` — Appends another submission to the script chain prior to execution.
- `Compilation GetCompilation()` — Exposes the underlying Roslyn `Compilation` for advanced analysis or syntax inspection.

---

## `ScriptState<T>` & `ScriptVariable`

Returned by `RunAsync` / `ContinueWithAsync`:

| Member | Type | Description |
| :--- | :--- | :--- |
| `ReturnValue` | `T` | Result of the final expression or `return` statement (`default` if trailing `;`). |
| `Exception` | `Exception?` | Exception thrown by script execution when caught via `catchException` predicate. |
| `Variables` | `ImmutableArray<ScriptVariable>` | All top-level variables declared in the script chain. |
| `GetVariable(string name)` | `ScriptVariable?` | Looks up a declared script variable by name (case-sensitive). |
| `Script` | `Script<T>` | The `Script<T>` instance that produced this state. |
| `ContinueWithAsync(code, options?, cancellationToken?)` | `Task<ScriptState<object>>` | Evaluates a follow-up snippet preserving all prior variables and functions. |
| `ContinueWithAsync<TResult>(code, options?, cancellationToken?)` | `Task<ScriptState<TResult>>` | Typed follow-up continuation. |

`ScriptVariable` properties:
- `string Name` — Variable identifier.
- `Type Type` — Declared CLR type.
- `object? Value` — Current value (also gettable/settable on non-`readonly` variables).
- `bool IsReadOnly` — Whether declared `readonly` or `const`.

---

## `ScriptOptions` (`Microsoft.CodeAnalysis.Scripting`)

Immutable configuration starting from `ScriptOptions.Default`:

| Method | Purpose |
| :--- | :--- |
| `WithReferences(...)` / `AddReferences(...)` | Replace or append `MetadataReference`, `Assembly`, or file path references. |
| `WithImports(...)` / `AddImports(...)` | Replace or append `using` namespaces or static types (e.g., `"System.Math"`). |
| `WithMetadataResolver(MetadataReferenceResolver)` | Controls `#r` resolution (e.g., `ScriptMetadataResolver.Default.WithBaseDirectory(dir)`). |
| `WithSourceResolver(SourceReferenceResolver)` | Controls `#load` resolution (e.g., `new SourceFileResolver(searchPaths, baseDir)`). |
| `WithLanguageVersion(LanguageVersion)` | Sets C# language version (e.g., `LanguageVersion.Latest`). |
| `WithOptimizationLevel(OptimizationLevel)` | `Debug` (default for scripts) vs `Release`. |
| `WithAllowUnsafe(bool)` | Enables `unsafe` code blocks inside scripts. |
| `WithCheckOverflow(bool)` | Enables checked arithmetic by default. |
| `WithWarningLevel(int)` | Compiler warning level (`0`–`4+`). |
| `WithEmitDebugInformation(bool)` | Emits PDB debug info for stack traces and debugging. |
| `WithFilePath(string)` | Associates a file path for relative `#r`/`#load` diagnostics and stack traces. |
| `WithFileEncoding(Encoding)` | Encoding used when reading `#load`ed files. |

---

## `InteractiveAssemblyLoader` (`Microsoft.CodeAnalysis.Scripting.Hosting`)

Manages runtime assembly loading and dependency tracking across dynamic script submissions:

```csharp
using var loader = new InteractiveAssemblyLoader();
var script = CSharpScript.Create<int>("1 + 1", assemblyLoader: loader);
```

Register assemblies already loaded in the host or loaded via custom `AssemblyLoadContext`:

```csharp
loader.RegisterDependency(typeof(MyPluginType).Assembly);
```

---

## Exceptions

- `CompilationErrorException`: Thrown by `RunAsync` / `EvaluateAsync` / `ContinueWithAsync` when C# syntax or semantic errors occur. Inspect `ex.Diagnostics` (`ImmutableArray<Diagnostic>`).
- `ArgumentException` / `InvalidOperationException`: Thrown when `globals` does not match `globalsType`, or `globalsType` is not publicly accessible to the dynamic script assembly.
- Unhandled runtime exceptions thrown *inside* script code propagate normally (or are captured into `ScriptState.Exception` if a `catchException` filter returns `true` on `RunAsync` overloads that accept it).

## Official Sources
- `CSharpScript.cs`: https://github.com/dotnet/roslyn/blob/main/src/Scripting/CSharp/CSharpScript.cs
- `ScriptOptions.cs`: https://github.com/dotnet/roslyn/blob/main/src/Scripting/Core/ScriptOptions.cs
- `ScriptState.cs`: https://github.com/dotnet/roslyn/blob/main/src/Scripting/Core/ScriptState.cs
- Scripting API Samples: https://github.com/dotnet/roslyn/blob/main/docs/wiki/Scripting-API-Samples.md
