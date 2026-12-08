#!/usr/bin/env dotnet
// Host compatibility: .NET 10+ SDK (file-based app hosting the Roslyn Scripting API).
// Prerequisites: NuGet access on first restore for Microsoft.CodeAnalysis.CSharp.Scripting@5.0.0.
// Notice `PublishAot=false`: Roslyn Scripting emits dynamic IL at runtime and is not AOT-compatible.
// Run: dotnet run examples/roslyn-evaluation.cs

#:package Microsoft.CodeAnalysis.CSharp.Scripting@5.0.0
#:property Nullable=enable
#:property ImplicitUsings=enable
#:property PublishAot=false

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Scripting;
using Microsoft.CodeAnalysis.Scripting;

using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));

// 1. Simple one-shot expression evaluation
int sum = await CSharpScript.EvaluateAsync<int>("1 + 2 * 3", cancellationToken: cts.Token);
Console.WriteLine($"[1] EvaluateAsync: 1 + 2 * 3 = {sum}");

// 2. Stateful execution & submission chaining
ScriptState<object> state = await CSharpScript.RunAsync("var count = 10;", cancellationToken: cts.Token);
state = await state.ContinueWithAsync("count += 5;", cancellationToken: cts.Token);
int doubled = (await state.ContinueWithAsync<int>("count * 2", cancellationToken: cts.Token)).ReturnValue;
Console.WriteLine($"[2] ContinueWithAsync: count * 2 = {doubled}");

// 3. Strongly-typed public globals + ScriptOptions
// Note: ScriptOptions.Default does NOT reference System.Linq automatically; add both reference & import.
var options = ScriptOptions.Default
    .WithReferences(typeof(Enumerable).Assembly)
    .WithImports("System", "System.Linq");

var globals = new PricingGlobals { TaxRate = 0.08m, Items = [12.50m, 7.50m] };
decimal totalWithTax = await CSharpScript.EvaluateAsync<decimal>(
    "Items.Sum() * (1m + TaxRate)",
    options,
    globals: globals,
    cancellationToken: cts.Token);
Console.WriteLine($"[3] Globals evaluation: total = {totalWithTax:F2}");

// 4. Compile once and reuse ScriptRunner<T> delegate (prevents dynamic assembly memory leaks)
Script<decimal> compiledRule = CSharpScript.Create<decimal>(
    "Items.Sum() * (1m + TaxRate)",
    options,
    globalsType: typeof(PricingGlobals));

ScriptRunner<decimal> runner = compiledRule.CreateDelegate(cts.Token);
decimal batchResult = await runner(new PricingGlobals { TaxRate = 0.10m, Items = [100m, 50m] }, cts.Token);
Console.WriteLine($"[4] Cached ScriptRunner<T>: batchResult = {batchResult:F2}");

// 5. CompilationErrorException diagnostics handling
try
{
    await CSharpScript.EvaluateAsync<int>("int broken = \"not-an-int\";", cancellationToken: cts.Token);
}
catch (CompilationErrorException ex)
{
    Console.WriteLine("[5] Caught CompilationErrorException:");
    foreach (Diagnostic diag in ex.Diagnostics)
    {
        Console.WriteLine($"    {diag.Id}: {diag.GetMessage()}");
    }
}

return 0;

// IMPORTANT: Globals types exposed to Roslyn scripts MUST be public.
public sealed class PricingGlobals
{
    public decimal TaxRate { get; init; }
    public decimal[] Items { get; init; } = [];
}
