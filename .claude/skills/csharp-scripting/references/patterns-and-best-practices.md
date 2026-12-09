# Practical Development Patterns & Security Best Practices

Production-grade C# scripts follow the same engineering discipline as full services: proper resource disposal, cooperative cancellation, zero hardcoded secrets, structured error handling, and clear exit codes.

---

## 1. HTTP Clients & REST APIs

Reuse a single `HttpClient` instance per script execution (never instantiate `new HttpClient()` inside a loop), set a `Timeout` and `User-Agent`, and pass `CancellationToken` *(in `.csx` top-level scope, use block-scoped `using (...)` instead of `using var`)*:

```csharp
using System.Net.Http;
using System.Net.Http.Json;

using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
http.DefaultRequestHeaders.UserAgent.ParseAdd("csharp-script/1.0");

var data = await http.GetFromJsonAsync<ApiStatus>("https://api.example.com/status", cts.Token);
```

---

## 2. JSON Serialization & AOT Compatibility

Prefer `System.Text.Json`. In **`.NET 10+` file-based apps** (where `PublishAot=true` is the default):
- **Option A (AOT-ready):** Define a `partial class AppJsonContext : JsonSerializerContext` with `[JsonSerializable(typeof(MyRecord))]`.
- **Option B (Reflection-based):** Set `#:property PublishAot=false` at the top of the `.cs` file when using reflection-based `JsonSerializer.Deserialize<T>(...)` or `Newtonsoft.Json`.

```csharp
using System.Text.Json;
using System.Text.Json.Serialization;

[JsonSerializable(typeof(List<JobItem>))]
internal partial class AppJsonContext : JsonSerializerContext { }

public record JobItem(string Id, string Status);
```

---

## 3. LINQ & Streaming File Processing

Avoid `File.ReadAllLines` on huge logs or CSVs. Stream line-by-line with `File.ReadLines` or `File.ReadLinesAsync` combined with `Directory.EnumerateFiles`:

```csharp
var errors = Directory.EnumerateFiles("./logs", "*.log", SearchOption.AllDirectories)
    .SelectMany(path => File.ReadLines(path)
        .Select((line, idx) => new { path, LineNumber = idx + 1, line }))
    .Where(x => x.line.Contains("ERROR", StringComparison.OrdinalIgnoreCase))
    .Take(50);
```

---

## 4. Database Access (Parameterized SQL & Disposal)

Always parameterize queries and wrap connections/commands in `await using`:

```csharp
// In .NET 10+ file-based app: #:package Microsoft.Data.Sqlite@9.0.0
// #:property PublishAot=false (or AOT-compatible ADO.NET)
using Microsoft.Data.Sqlite;

await using var conn = new SqliteConnection("Data Source=metrics.db");
await conn.OpenAsync(cts.Token);

await using var cmd = conn.CreateCommand();
cmd.CommandText = "SELECT id, name FROM jobs WHERE status = $status;";
cmd.Parameters.AddWithValue("$status", "pending");

await using var reader = await cmd.ExecuteReaderAsync(cts.Token);
while (await reader.ReadAsync(cts.Token))
{
    Console.WriteLine($"{reader.GetInt32(0)}: {reader.GetString(1)}");
}
```

---

## 5. Configuration & Secrets Management

**Never hardcode API keys, tokens, or connection strings inside scripts.**

1. **Environment variables** (portable across `dotnet-script`, `.NET 10` file-based apps, and CI):
   ```csharp
   string? token = Environment.GetEnvironmentVariable("API_TOKEN");
   if (string.IsNullOrWhiteSpace(token))
   {
       Console.Error.WriteLine("Missing required environment variable: API_TOKEN");
       return 2;
   }
   ```
2. **Structured configuration** (`Microsoft.Extensions.Configuration.Json` + `EnvironmentVariables`):
   ```csharp
   #:package Microsoft.Extensions.Configuration.Json@9.0.0
   #:package Microsoft.Extensions.Configuration.EnvironmentVariables@9.0.0
   #:property PublishAot=false

   var config = new ConfigurationBuilder()
       .SetBasePath(AppContext.BaseDirectory)
       .AddJsonFile("appsettings.json", optional: true)
       .AddEnvironmentVariables("MYAPP_")
       .Build();
   ```
3. **User Secrets in `.NET 10+` file-based apps:** Store them with `dotnet user-secrets set "Key" "value" --file app.cs`. The secrets ID is derived from a hash of the file's full path (Learn page). `dotnet user-secrets list --file app.cs` prints the values, so keep it out of shared or CI scripts.

---

## 6. Async/Await, Cancellation & Automation Workflows

Wire `Console.CancelKeyPress` (SIGINT / Ctrl+C) to a `CancellationTokenSource` so long-running scripts clean up gracefully:

```csharp
using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true; // allow graceful shutdown instead of abrupt abort
    cts.Cancel();
};
```

Return meaningful Unix exit codes:
- `0` — Success
- `1` — Operational/runtime error
- `2` — Invalid CLI arguments or missing configuration

---

## 7. Logging & Exception Handling

- Write operational diagnostics and errors to `Console.Error` (`stderr`), keeping `Console.Out` (`stdout`) clean for JSON/piped output.
- For richer scripts, use `Microsoft.Extensions.Logging.Console` (`ILogger`).
- Catch specific exceptions (`HttpRequestException`, `OperationCanceledException`, `JsonException`, `CompilationErrorException`) rather than swallowing `Exception` silently.

---

## 8. Security & Isolation for Dynamic Execution

### Roslyn Scripting Is NOT a Security Sandbox
- `CSharpScript` and `AssemblyLoadContext` run **in-process** with the host's OS user, file system, network, and memory space.
- Restricting `ScriptOptions.WithReferences(...)` does **not** prevent reflection escapes, `Environment.Exit`, memory exhaustion, or infinite CPU loops.
- **Rule:**
  - **Trusted scripts** (developer/admin automation): Run via `CSharpScript` with `CancellationToken` timeouts and `CreateDelegate()` caching.
  - **Untrusted scripts** (external users / multi-tenant rules): Execute out-of-process in an isolated container (Docker / micro-VM) or low-privilege subprocess with OS cgroups/ulimits, no network/filesystem mounts, and hard process kill on timeout.

### Performance Checklist
1. Compile once and reuse `ScriptRunner<T>` via `script.CreateDelegate()` in embedded hosts.
2. Prefer `.NET 10+` `dotnet publish app.cs` (Native AOT) for frequently executed CLI automation scripts where startup latency (< 10 ms) matters.
3. Prefer `dotnet-script` (`dotnet script --no-cache` only when debugging cache) for cached `.csx` runs.

## Official Sources
- .NET Cryptography & Security Guidelines: https://learn.microsoft.com/en-us/dotnet/standard/security/
- `System.Text.Json` Source Generation: https://learn.microsoft.com/en-us/dotnet/standard/serialization/system-text-json/source-generation
- Roslyn Scripting API Samples: https://github.com/dotnet/roslyn/blob/main/docs/wiki/Scripting-API-Samples.md
