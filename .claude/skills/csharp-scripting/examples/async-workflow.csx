#!/usr/bin/env dotnet-script
// Host compatibility: dotnet-script (.NET 8/9/10+).
// Demonstrates: Top-level async/await, SemaphoreSlim bounded concurrency, exponential backoff,
// CancellationToken wired to Ctrl+C, and clean exit codes.
// Run: dotnet script examples/async-workflow.csx

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

// Top-level `.csx` variables become fields on the submission class, so wrap disposable
// orchestration in an async function (where `using var` is valid) or use `using (...)` blocks.
async Task<int> RunWorkflowAsync()
{
    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
    Console.CancelKeyPress += (_, e) =>
    {
        e.Cancel = true;
        cts.Cancel();
    };

    var items = new[] { "config", "users", "orders", "inventory", "metrics" };
    using var gate = new SemaphoreSlim(initialCount: 2);

    async Task<string> ProcessWithRetryAsync(string item, CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try
        {
            for (int attempt = 1; attempt <= 3; attempt++)
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    await Task.Delay(120, ct);
                    if (item == "orders" && attempt == 1)
                    {
                        throw new InvalidOperationException("Transient simulated failure");
                    }
                    return $"{item}:ok(attempt={attempt})";
                }
                catch (Exception ex) when (attempt < 3 && ex is not OperationCanceledException)
                {
                    int delayMs = 100 * (1 << (attempt - 1));
                    Console.Error.WriteLine($"Retry {attempt} for '{item}' after {delayMs}ms: {ex.Message}");
                    await Task.Delay(delayMs, ct);
                }
            }
            throw new InvalidOperationException($"Exhausted retries for '{item}'");
        }
        finally
        {
            gate.Release();
        }
    }

    try
    {
        IEnumerable<Task<string>> tasks = items.Select(item => ProcessWithRetryAsync(item, cts.Token));
        string[] results = await Task.WhenAll(tasks);

        foreach (string result in results)
        {
            Console.WriteLine(result);
        }
        return 0;
    }
    catch (OperationCanceledException)
    {
        Console.Error.WriteLine("Workflow cancelled.");
        return 1;
    }
}

return await RunWorkflowAsync();
