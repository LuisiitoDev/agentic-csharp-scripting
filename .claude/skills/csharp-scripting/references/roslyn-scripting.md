# Embedded Roslyn Scripting (`Microsoft.CodeAnalysis.CSharp.Scripting`)

Use the Roslyn Scripting API when your .NET application needs to evaluate C# expressions, execute user/admin-configured business rules, or host an embedded REPL in-process.

## Package & Prerequisites

Install the official NuGet package (current major lines include `4.14.x` for VS 2022 / .NET 8–9 tooling and `5.0.0` / `5.3.0` for Roslyn 5 / .NET 10):

```bash
dotnet add package Microsoft.CodeAnalysis.CSharp.Scripting --version 5.0.0
```

Or in a `.NET 10+` file-based app (note `PublishAot=false`, because Roslyn Scripting emits IL dynamically at runtime):

```csharp
#:package Microsoft.CodeAnalysis.CSharp.Scripting@5.0.0
#:property PublishAot=false
```

Namespaces used:
- `Microsoft.CodeAnalysis.CSharp.Scripting` (`CSharpScript`)
- `Microsoft.CodeAnalysis.Scripting` (`Script<T>`, `ScriptOptions`, `ScriptState<T>`, `ScriptRunner<T>`, `CompilationErrorException`, `ScriptVariable`)
- `Microsoft.CodeAnalysis.Scripting.Hosting` (`InteractiveAssemblyLoader`)

---

## Core Execution Patterns

### 1. One-Shot Expression Evaluation (`EvaluateAsync`)

Use `EvaluateAsync<T>` for simple, stateless expressions that return a typed result:

```csharp
int sum = await CSharpScript.EvaluateAsync<int>("1 + 2 * 3");
```

### 2. Stateful Execution & Submission Chaining (`RunAsync` / `ContinueWithAsync`)

Use `RunAsync` when you need to inspect variables or run multiple incremental submissions sharing state:

```csharp
ScriptState<object> state = await CSharpScript.RunAsync("var total = 10;");
state = await state.ContinueWithAsync("total += 5;");
int result = (int)(await state.ContinueWithAsync<int>("total * 2")).ReturnValue; // 30

foreach (ScriptVariable v in state.Variables)
{
    Console.WriteLine($"{v.Name} ({v.Type.Name}) = {v.Value}");
}
```

### 3. Passing Strongly-Typed Host Context (`globals`)

Expose host state and APIs to scripts via a **public** `globals` class or interface (non-public types or internal members cannot be bound by the emitted script assembly):

```csharp
public sealed class ScriptGlobals
{
    public required string Environment { get; init; }
    public Func<string, string> Lookup { get; init; } = _ => "";
}

var globals = new ScriptGlobals
{
    Environment = "prod",
    Lookup = key => key == "region" ? "us-east" : "unknown"
};

string value = await CSharpScript.EvaluateAsync<string>(
    "$\"{Environment}:{Lookup(\"region\")}\"",
    globals: globals);
```

> **Visibility gotcha:** The `globalsType` and its exposed members must be `public`. If the host class is `internal` (common when writing top-level types in a console app without `public`), Roslyn throws a `CompilationErrorException` or binding error at runtime.

### 4. High-Throughput Repeated Execution (`Create` + `CreateDelegate`)

Never call `CSharpScript.EvaluateAsync` inside a hot loop with the same script string. Instead, compile once and cache the `ScriptRunner<T>` delegate:

```csharp
var script = CSharpScript.Create<decimal>(
    "Amount * (1m - Discount)",
    globalsType: typeof(PricingGlobals));

ScriptRunner<decimal> runner = script.CreateDelegate();

// Invoke thousands of times without recompiling or retaining syntax trees
decimal price = await runner(new PricingGlobals { Amount = 100m, Discount = 0.15m });
```

Why `CreateDelegate()` matters:
- Compiles the script once and returns a lightweight delegate.
- Does not keep heavy Roslyn `Compilation` / `SyntaxTree` objects alive across invocations.
- Avoids emitting a new dynamic assembly per call (preventing unbounded memory growth).

---

## Configuring `ScriptOptions`

`ScriptOptions` is **immutable**. Every `With*` / `Add*` method returns a new `ScriptOptions` instance:

```csharp
var options = ScriptOptions.Default
    .WithReferences(
        typeof(object).Assembly,
        typeof(Enumerable).Assembly,
        typeof(System.Net.Http.HttpClient).Assembly,
        typeof(System.Text.Json.JsonSerializer).Assembly)
    .WithImports(
        "System",
        "System.Collections.Generic",
        "System.Linq",
        "System.Net.Http",
        "System.Text.Json")
    .WithOptimizationLevel(Microsoft.CodeAnalysis.OptimizationLevel.Release)
    .WithWarningLevel(4);
```

### Static Type Imports & File Resolvers

- `WithImports("System.Math")` acts like `using static System.Math;`, enabling `Sqrt(16)` directly in script code.
- To enable `#r "MyLib.dll"` and `#load "Helper.csx"` inside embedded scripts, configure resolvers explicitly:

```csharp
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Scripting;

var options = ScriptOptions.Default
    .WithSourceResolver(new SourceFileResolver(ImmutableArray<string>.Empty, scriptDir))
    .WithMetadataResolver(ScriptMetadataResolver.Default.WithBaseDirectory(scriptDir));
```

---

## Error Handling & Diagnostics

Separate **compilation errors** (`CompilationErrorException`) from **runtime script exceptions** and **pre-execution validation** (`script.Compile()`):

```csharp
var script = CSharpScript.Create<int>("int x = \"wrong\";", options);
ImmutableArray<Diagnostic> diagnostics = script.Compile();

var errors = diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
if (errors.Count > 0)
{
    foreach (var err in errors)
    {
        Console.Error.WriteLine(err.ToString());
    }
    return;
}

try
{
    var state = await script.RunAsync(cancellationToken: cts.Token);
}
catch (CompilationErrorException ex)
{
    // Triggered if RunAsync/EvaluateAsync is called directly on invalid code
    foreach (var diag in ex.Diagnostics)
    {
        Console.Error.WriteLine(diag);
    }
}
```

---

## Dynamic C# Execution (`dynamic`)

Scripts can use C# `dynamic` (`ExpandoObject`, dynamic JSON/COM interop) **only if** the `Microsoft.CSharp` assembly and `System.Dynamic` namespace are available in `ScriptOptions`:

```csharp
var options = ScriptOptions.Default
    .WithReferences(typeof(Microsoft.CSharp.RuntimeBinder.Binder).Assembly)
    .WithImports("System.Dynamic");

dynamic res = await CSharpScript.EvaluateAsync(
    "dynamic d = new ExpandoObject(); d.Name = \"Roslyn\"; return d.Name;",
    options);
```

Without referencing `Microsoft.CSharp`, using `dynamic` inside `CSharpScript` fails compilation with `CS0656: Missing compiler required member 'Microsoft.CSharp.RuntimeBinder.CSharpArgumentInfo.Create'`.

---

## Security & Isolation Warning

> **Roslyn `CSharpScript` and `AssemblyLoadContext` are NOT a security sandbox.**

Even if you pass a minimal `WithReferences(...)` allowlist or use a custom `AssemblyLoadContext`:
1. **Same Process & Memory:** Script code executes inside the host process with the host OS identity, file system permissions, environment variables, and network access.
2. **Reflection & Type Traversal Escapes:** Given `System.Object` and `Type.GetType` / `Assembly.Load`, scripts can reflect across loaded assemblies, invoke `Environment.Exit`, or call P/Invoke if unsafe/unrestricted types are reached.
3. **DoS Risk:** An infinite loop (`while (true) {}`) or huge allocation (`new byte[int.MaxValue]`) can starve ThreadPool threads or crash the host process. Passing `CancellationToken` only cancels cooperative checkpoints and `RunAsync` steps—it does **not** preempt a tight CPU loop inside user script code.
4. **Assembly Memory Leaks:** Each new `CSharpScript.RunAsync` / `EvaluateAsync` emits a dynamic assembly into the default load context that cannot be unloaded.

### Safe Architecture for Untrusted Scripts
- **Trusted scripts only** (internal ops, developer tools, admin-authored formulas): Running in-process via `CSharpScript` is appropriate; still apply `CancellationToken` timeouts and `CreateDelegate()` caching.
- **Untrusted user-submitted code**: Execute in an **isolated OS process or container** (Docker / micro-VM) with CPU, memory, timeout, and network quotas, communicating over stdin/stdout JSON, named pipes, or gRPC. Kill the child process on timeout.

## Official Sources
- Roslyn Scripting API Samples (`dotnet/roslyn`): https://github.com/dotnet/roslyn/blob/main/docs/wiki/Scripting-API-Samples.md
- `CSharpScript.cs` Source (`dotnet/roslyn`): https://github.com/dotnet/roslyn/blob/main/src/Scripting/CSharp/CSharpScript.cs
- `Microsoft.CodeAnalysis.CSharp.Scripting` on NuGet: https://www.nuget.org/packages/Microsoft.CodeAnalysis.CSharp.Scripting/
