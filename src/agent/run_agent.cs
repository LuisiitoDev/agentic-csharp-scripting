#!/usr/bin/env -S dotnet --
#:include core/**/*.cs
#:include backends/**/*.cs
#:property PublishAot=false
#:property Nullable=enable
// Host: .NET 10 file-based app (SDK 10.0.300+). Run: dotnet run --file src/agent/run_agent.cs
//
// C# port of the runner that starts an agent CLI inside AWF (the Agentic Workflow Firewall) and writes its final
// message to a file. Called by the composite action `claude-awf`. Everything comes from the environment (the action
// sets it from its inputs), nothing is interpolated into a shell:
//   AGENT                    which agent CLI to run: `claude` (default) or `codex`
//   CLAUDE_CODE_OAUTH_TOKEN  Claude subscription token (AGENT=claude). Reaches the container through a private env
//                            file, never a command line, and the file is deleted afterwards
//   CODEX_API_KEY            Codex API key (AGENT=codex). Same handling as the Claude token
//   AGENT_GH_TOKEN           optional read-only GitHub token, given to the agent as GH_TOKEN (the Reviewer)
//   PROMPT_FILE, MODEL, ALLOWED_TOOLS, DISALLOWED_TOOLS, ALLOW_DOMAINS, MAX_TURNS, OUTPUT_FILE
//   EFFORT                   optional, Claude only: low, medium, high, xhigh or max. Empty keeps the model's default
//   USAGE_FILE               optional: where to write what the run spent (turns, tokens, estimated cost) as JSON.
//                            When the agent reports it, it is also added to the job's step summary
//   MCP_CONFIG               optional, Claude only. The MCP config JSON from configure_agent. It is written to a file
//                            for --mcp-config and deleted afterwards; it must hold no secret, as the agent can read it
//   RUNNER_TEMP, RUNNER_TOOL_CACHE, GITHUB_WORKSPACE   set by GitHub Actions
//
// Layout (dependencies point inward; this file is the composition root):
//   core/       RunOutcome, AgentBackend (abstract strategy): the contract. No agent-specific code.
//   backends/   one subclass of AgentBackend per agent CLI, OutputParsing helpers,
//               AgentRegistry: the only place backends are listed and selected.
//   run_agent.cs: the runner. It resolves a backend by AGENT and runs it inside awf.
// Codex cannot enforce per-tool allow or deny lists, so with AGENT=codex those variables must be empty; the run fails
// instead of silently dropping them.

using System.Collections;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

// Squid access.log lines come in two shapes; both carry `<host>:443 ... CONNECT <code>`, and denied ones say TCP_DENIED.
// Only used to count: the host is never printed.
var hostLinePattern = new Regex(@"[A-Za-z0-9.-]+:443\b.*?\bCONNECT \d{3}\b");
var domainsPattern = new Regex(@"\A[A-Za-z0-9.,-]+\z");
string[] commonRequired = ["PROMPT_FILE", "ALLOW_DOMAINS", "OUTPUT_FILE", "MODEL", "RUNNER_TEMP", "RUNNER_TOOL_CACHE", "GITHUB_WORKSPACE"];

int Fail(string message)
{
    Console.WriteLine($"::error::{message}");
    return 1;
}

// Stand-in for Python's shutil.which.
string? Which(string name)
{
    var dirs = (Environment.GetEnvironmentVariable("PATH") ?? "")
        .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
    foreach (var dir in dirs)
    {
        var candidate = Path.Combine(dir, name);
        if (!File.Exists(candidate)) continue;
        if (OperatingSystem.IsWindows() || (File.GetUnixFileMode(candidate) & UnixFileMode.UserExecute) != 0)
        {
            return candidate;
        }
    }
    return null;
}

// Mirrors Python's shlex.quote: safe words pass through, everything else is single-quoted.
string ShellQuote(string value)
{
    if (value.Length == 0) return "''";
    if (Regex.IsMatch(value, @"\A[A-Za-z0-9_@%+=:,./-]+\z")) return value;
    return "'" + value.Replace("'", "'\"'\"'") + "'";
}

// An MCP config is one object, {"mcpServers": {...}}, whose every server is an object with a command.
bool IsMcpConfig(string text)
{
    JsonNode? root;
    try
    {
        root = JsonNode.Parse(text);
    }
    catch (JsonException)
    {
        return false;
    }
    if (root is not JsonObject top || top.Count != 1 || top["mcpServers"] is not JsonObject servers) return false;
    return servers.All(pair => pair.Value is JsonObject server && server["command"] is JsonValue command
        && command.TryGetValue<string>(out var name) && name.Length > 0);
}

// The command the container runs, every value quoted. It reads the prompt from a file in the workspace.
string RunnerScript(List<string> argv, string promptFile)
{
    return "#!/usr/bin/env bash\nexec " + string.Join(" ", argv.Select(ShellQuote))
        + " < " + ShellQuote(promptFile) + "\n";
}

string EnvFileText(AgentBackend backend, Dictionary<string, string> env)
{
    var lines = backend.EnvLines(env);
    if (!string.IsNullOrEmpty(env.GetValueOrDefault("AGENT_GH_TOKEN")))
    {
        lines.Add($"GH_TOKEN={env["AGENT_GH_TOKEN"]}");
    }
    return string.Join("\n", lines) + "\n";
}

// Creates the file before writing, so its permissions are set before any secret lands in it.
void WritePrivateFile(string path, string text, UnixFileMode mode)
{
    using (File.Create(path)) { }
    if (!OperatingSystem.IsWindows())
    {
        File.SetUnixFileMode(path, mode);
    }
    File.WriteAllText(path, text);
}

// The last lines of a stream, for the job log when the agent left no result. Each line is cut, so a long one cannot flood it.
void PrintTail(string label, string text, int lines)
{
    var tail = text.Replace("\r", "").TrimEnd('\n').Split('\n').TakeLast(lines)
        .Select(line => line.Length > 300 ? line[..300] : line);
    Console.WriteLine($"--- {label} (last {lines} lines)");
    Console.WriteLine(string.Join("\n", tail));
}

// Counts only: how many connections the firewall allowed and denied. No host name or address is printed, so the
// job log shows nothing about what the agent talked to.
string FirewallSummary(string accessLog)
{
    string[] lines;
    try
    {
        lines = File.ReadAllText(accessLog, Encoding.UTF8).Split('\n');
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
    {
        return "";
    }

    int allowed = 0, denied = 0;
    foreach (var line in lines)
    {
        if (!hostLinePattern.IsMatch(line)) continue;
        if (line.Contains("TCP_DENIED")) denied++;
        else allowed++;
    }
    return $"{allowed} connections allowed, {denied} denied";
}

// What the run spent: to USAGE_FILE as JSON when set, and to the step summary. Only numbers and model names, no text
// from the run. USAGE_FILE is in the agent's workspace, so a file there is deleted first: only the runner writes it.
// Best effort: a write that fails never fails the run.
void WriteUsage(Dictionary<string, string> env, string displayName, JsonObject? usage)
{
    try
    {
        var usageFile = env.GetValueOrDefault("USAGE_FILE") ?? "";
        if (usageFile.Length > 0) File.Delete(usageFile);
        if (usage is null) return;
        if (usageFile.Length > 0)
        {
            File.WriteAllText(usageFile, usage.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        }
        var stepSummary = env.GetValueOrDefault("GITHUB_STEP_SUMMARY") ?? "";
        if (stepSummary.Length > 0)
        {
            File.AppendAllText(stepSummary, UsageReport.Markdown(displayName, usage));
        }
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
    {
        Console.WriteLine("::warning::could not record usage");
    }
}

int Run(Dictionary<string, string> sourceEnv)
{
    var backend = AgentRegistry.Resolve(sourceEnv.GetValueOrDefault("AGENT") ?? "");
    // The input value is never echoed: a newline in it could inject workflow commands.
    if (backend is null) return Fail("bad agent");

    var env = new Dictionary<string, string>(sourceEnv);
    foreach (var pair in backend.Defaults)
    {
        // GitHub passes an unset input as "", so an empty value counts as unset and takes the default.
        if (string.IsNullOrEmpty(env.GetValueOrDefault(pair.Key))) env[pair.Key] = pair.Value;
    }

    foreach (var name in backend.RequiredVars.Concat(commonRequired))
    {
        if (string.IsNullOrEmpty(env.GetValueOrDefault(name)))
        {
            return Fail($"{name} is not set");
        }
    }

    if (!backend.ModelPattern.IsMatch(env["MODEL"])) return Fail("bad model");
    var validationError = backend.Validate(env);
    if (validationError is not null) return Fail(validationError);
    if (!domainsPattern.IsMatch(env["ALLOW_DOMAINS"])) return Fail("bad allow-domains");
    var mcpConfig = env.GetValueOrDefault("MCP_CONFIG") ?? "";
    if (mcpConfig.Length > 0 && !IsMcpConfig(mcpConfig)) return Fail("bad mcp-config");
    foreach (var name in backend.Unsupported)
    {
        if (!string.IsNullOrEmpty(env.GetValueOrDefault(name)))
        {
            return Fail($"AGENT={backend.Name} cannot enforce {name}; leave it empty or use AGENT=claude");
        }
    }

    var binPath = Which(backend.Binary);
    var prereqPaths = backend.Prerequisites.Select(Which).ToArray();
    if (binPath is null || prereqPaths.Any(path => path is null))
    {
        var needed = new[] { backend.Binary }.Concat(backend.Prerequisites);
        return Fail($"{string.Join(" and ", needed)} must be installed");
    }
    // The container PATH gets the directory of the first prerequisite (node for claude), or of the agent itself.
    var containerBin = Path.GetDirectoryName(prereqPaths.Length > 0 ? prereqPaths[0] : binPath) ?? "";

    var temp = env["RUNNER_TEMP"];
    var toolCache = env["RUNNER_TOOL_CACHE"];
    var envPath = Path.Combine(temp, "awf.env");
    const string runDir = ".claude-run";
    var logs = Path.Combine(temp, "awf-logs");
    var script = Path.Combine(runDir, "run.sh");
    var resultFile = Path.Combine(runDir, $"{backend.Name}-last-message.txt");
    var mcpFile = Path.Combine(runDir, "mcp.json");
    // Set here only: the backend adds --mcp-config when this names a file, so no input can point it elsewhere.
    env["MCP_CONFIG_FILE"] = mcpConfig.Length > 0 ? mcpFile : "";

    Directory.CreateDirectory(runDir);
    Directory.CreateDirectory(logs);

    // awf itself must not inherit any agent's secret: the container gets them from the env file only.
    var secretNames = AgentRegistry.AllSecretVars();
    var childEnv = env
        .Where(pair => !secretNames.Contains(pair.Key))
        .ToDictionary(pair => pair.Key, pair => pair.Value);

    List<string> command =
    [
        "sudo", "-E", "env", $"PATH={env.GetValueOrDefault("PATH") ?? ""}", "awf",
        "--allow-domains", env["ALLOW_DOMAINS"],
        "--container-workdir", env["GITHUB_WORKSPACE"],
        "--mount", $"{toolCache}:{toolCache}:ro",
        "--env-file", envPath,
        "--env", $"PATH={containerBin}:/usr/local/bin:/usr/bin:/bin",
        "--proxy-logs-dir", logs, "--log-level", "info",
        "--", "bash", script,
    ];

    string stdout, stderr;
    string? resultText;
    int exitCode;
    try
    {
        // The token goes to the container through a private file (mode 0600), never on a command line.
        WritePrivateFile(envPath, EnvFileText(backend, env), UnixFileMode.UserRead | UnixFileMode.UserWrite);
        if (mcpConfig.Length > 0)
        {
            WritePrivateFile(mcpFile, mcpConfig, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
        WritePrivateFile(script, RunnerScript(backend.Argv(binPath, env, resultFile), env["PROMPT_FILE"]),
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

        var startInfo = new ProcessStartInfo(command[0])
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var argument in command.Skip(1))
        {
            startInfo.ArgumentList.Add(argument);
        }
        startInfo.Environment.Clear();
        foreach (var pair in childEnv)
        {
            startInfo.Environment[pair.Key] = pair.Value;
        }

        using var proc = Process.Start(startInfo)!;
        var stderrTask = proc.StandardError.ReadToEndAsync();
        stdout = proc.StandardOutput.ReadToEnd();
        stderr = stderrTask.Result;
        proc.WaitForExit();
        exitCode = proc.ExitCode;
        // Read the last-message file before the finally block deletes it.
        resultText = File.Exists(resultFile) ? File.ReadAllText(resultFile) : null;
    }
    finally
    {
        // Delete the secret file and the generated files even when the run fails.
        foreach (var path in new[] { envPath, script, resultFile, mcpFile })
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Best effort, as in the original.
            }
        }
    }

    File.WriteAllText(Path.Combine(temp, $"{backend.Name}.out"), stdout);
    File.WriteAllText(Path.Combine(temp, $"{backend.Name}.err"), stderr);

    Console.WriteLine($"awf exit code: {exitCode}");
    Console.WriteLine("--- firewall: " + FirewallSummary(Path.Combine(logs, "access.log")));

    var outcome = backend.Parse(stdout, resultText, exitCode);
    var displayName = backend.DisplayName;
    // Recorded before the checks, so a failed run still says what it spent.
    WriteUsage(env, displayName, outcome.Usage);
    if (!outcome.Found)
    {
        PrintTail("stdout", stdout, 20);
        PrintTail("stderr", stderr, 80);
        return Fail($"{displayName} produced no result line");
    }

    Console.WriteLine(outcome.Summary.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
    if (outcome.IsError)
    {
        return Fail($"{displayName} reported an error");
    }
    if (string.IsNullOrWhiteSpace(outcome.Text))
    {
        return Fail($"{displayName}'s result is empty");
    }
    File.WriteAllText(env["OUTPUT_FILE"], outcome.Text);

    return exitCode;
}

var processEnv = Environment.GetEnvironmentVariables()
    .Cast<DictionaryEntry>()
    .ToDictionary(entry => (string)entry.Key, entry => entry.Value?.ToString() ?? "");

return Run(processEnv);
