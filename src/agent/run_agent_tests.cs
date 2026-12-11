#!/usr/bin/env -S dotnet --
#:include core/**/*.cs
#:include backends/**/*.cs
#:property PublishAot=false
#:property Nullable=enable
// Host: .NET 10 file-based app (SDK 10.0.300+). Run: dotnet run --file src/agent/run_agent_tests.cs
//
// Checks what the runner gives Claude Code and what it reads back, without starting awf or any agent CLI: the
// built-in tool list (--tools), the optional --effort, and the usage record parsed from Claude Code's result line.
// Prints one line per failed check and exits 1 when any fails.

using System.Text.Json.Nodes;

var failures = new List<string>();

void Check(bool condition, string name)
{
    if (!condition) failures.Add(name);
}

Dictionary<string, string> Env(params (string Key, string Value)[] pairs)
{
    var env = new Dictionary<string, string>
    {
        ["MODEL"] = "claude-sonnet-5-5",
        ["MAX_TURNS"] = "40",
        ["ALLOWED_TOOLS"] = "Read,Grep,Glob,Edit,Write,Bash(git:*),Bash,mcp__memory__search_nodes",
        ["DISALLOWED_TOOLS"] = "WebFetch,WebSearch",
    };
    foreach (var (key, value) in pairs) env[key] = value;
    return env;
}

string? ValueAfter(List<string> argv, string flag)
{
    var at = argv.IndexOf(flag);
    return at < 0 || at + 1 >= argv.Count ? null : argv[at + 1];
}

var claude = new ClaudeBackend();

// --tools: built-in names only, patterns dropped, no duplicates, MCP tools left to --allowed-tools.
Check(ClaudeBackend.BuiltInTools(Env()) == "Read,Grep,Glob,Edit,Write,Bash", "tools: built-ins from ALLOWED_TOOLS");
Check(ClaudeBackend.BuiltInTools(Env(("MCP_CONFIG_FILE", ".claude-run/mcp.json")))
    == "Read,Grep,Glob,Edit,Write,Bash,ToolSearch", "tools: ToolSearch kept with MCP servers");
Check(ClaudeBackend.BuiltInTools(Env(("ALLOWED_TOOLS", "mcp__memory__read_graph"))) == "",
    "tools: only MCP tools gives no built-in");
var argv = claude.Argv("claude", Env(), "out.txt");
Check(ValueAfter(argv, "--tools") == "Read,Grep,Glob,Edit,Write,Bash", "argv: --tools passed");
Check(ValueAfter(argv, "--allowed-tools") == Env()["ALLOWED_TOOLS"], "argv: --allowed-tools unchanged");

// --effort: absent unless set, and only a known level passes validation.
Check(!argv.Contains("--effort"), "argv: no --effort by default");
Check(ValueAfter(claude.Argv("claude", Env(("EFFORT", "medium")), "out.txt"), "--effort") == "medium",
    "argv: --effort when set");
Check(claude.Validate(Env()) is null, "validate: no effort is fine");
Check(claude.Validate(Env(("EFFORT", "low"))) is null, "validate: low is fine");
Check(claude.Validate(Env(("EFFORT", "Low"))) == "bad effort", "validate: effort is case-sensitive");
Check(claude.Validate(Env(("EFFORT", "low\nmodel=x"))) == "bad effort", "validate: effort with a newline");
Check(new CodexBackend().Unsupported.Contains("EFFORT"), "codex: effort unsupported");

// Usage: copied from the result line when present; the summary keeps its three fields.
const string resultLine = """
{"type":"result","subtype":"success","is_error":false,"result":"done","num_turns":12,"duration_ms":40000,"total_cost_usd":0.4321,"usage":{"input_tokens":1200,"output_tokens":3400,"cache_creation_input_tokens":25000,"cache_read_input_tokens":310000},"modelUsage":{"claude-sonnet-5-5":{"inputTokens":1200}}}
""";
var outcome = claude.Parse("awf banner\n" + resultLine + "\n", null, 0);
Check(outcome.Found && !outcome.IsError && outcome.Text == "done", "parse: result read");
Check(outcome.Summary.Count == 3, "parse: summary keeps three fields");
Check(outcome.Usage?["num_turns"]?.GetValue<int>() == 12, "parse: num_turns");
Check(outcome.Usage?["usage"]?["cache_read_input_tokens"]?.GetValue<int>() == 310000, "parse: cache reads");
Check(outcome.Usage?["modelUsage"] is JsonObject, "parse: per-model usage");
Check(outcome.Usage?["result"] is null, "parse: usage holds no result text");
var bare = claude.Parse("""{"type":"result","is_error":false,"result":"ok"}""", null, 0);
Check(bare.Found && bare.Usage is null, "parse: no usage fields gives null");

// Step summary table.
var table = UsageReport.Markdown("Claude", outcome.Usage!);
Check(table.Contains("| 12 | 1,200 | 3,400 | 25,000 | 310,000 | 0.4321 |"), "report: numbers in the table");
var partial = UsageReport.Markdown("Claude", new JsonObject { ["num_turns"] = 3 });
Check(partial.Contains("| 3 | - | - | - | - | - |"), "report: missing fields show as -");

foreach (var failure in failures) Console.WriteLine($"FAIL {failure}");
Console.WriteLine(failures.Count == 0 ? "all run_agent checks passed" : $"{failures.Count} check(s) failed");
return failures.Count == 0 ? 0 : 1;
