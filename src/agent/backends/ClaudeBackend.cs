// Backend: Claude Code (`claude --print --output-format json`). This is the default agent.


using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

sealed class ClaudeBackend : AgentBackend
{
    private static readonly Regex ModelRegex = new(@"\A(claude-haiku-5-5|claude-sonnet-5-5|claude-opus-5-5)\z");
    private static readonly Regex NumericRegex = new(@"\A[0-9]+\z");

    public override string Name => "claude";
    public override string DisplayName => "Claude";
    public override string Binary => "claude";
    public override Regex ModelPattern => ModelRegex;
    public override string[] Prerequisites => ["node"];
    public override string[] RequiredVars => ["CLAUDE_CODE_OAUTH_TOKEN", "ALLOWED_TOOLS", "MAX_TURNS"];
    public override string[] SecretVars => ["CLAUDE_CODE_OAUTH_TOKEN"];
    public override Dictionary<string, string> Defaults =>
        new()
        {
            ["MAX_TURNS"] = "20",
            ["ALLOW_DOMAINS"] = "api.anthropic.com",
            ["DISALLOWED_TOOLS"] = "WebFetch,WebSearch",
        };

    public override string? Validate(Dictionary<string, string> env) =>
        NumericRegex.IsMatch(env["MAX_TURNS"]) ? null : "bad max-turns";

    public override List<string> EnvLines(Dictionary<string, string> env) =>
    [
        $"CLAUDE_CODE_OAUTH_TOKEN={env["CLAUDE_CODE_OAUTH_TOKEN"]}",
        "DISABLE_TELEMETRY=1",
        "DISABLE_ERROR_REPORTING=1",
        "CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC=1",
    ];

    public override List<string> Argv(string binary, Dictionary<string, string> env, string resultFile) =>
    [
        binary, "--print", "--output-format", "json",
        "--model", env["MODEL"],
        "--max-turns", env["MAX_TURNS"],
        "--allowed-tools", env["ALLOWED_TOOLS"],
        "--disallowed-tools", env["DISALLOWED_TOOLS"],
        // Only the engine's MCP servers load: a .mcp.json or settings file in the untrusted target is ignored.
        .. (string.IsNullOrEmpty(env.GetValueOrDefault("MCP_CONFIG_FILE"))
            ? Array.Empty<string>()
            : ["--mcp-config", env["MCP_CONFIG_FILE"]]),
        "--strict-mcp-config",
    ];

    public override RunOutcome Parse(string stdout, string? resultText, int exitCode) => ParseClaude(stdout);

    // Claude: awf prints its own banner on stdout. The last JSON object of type `result` is what claude wrote.
    private static JsonObject? ResultLine(string stdout)
    {
        JsonObject? found = null;
        foreach (var line in stdout.Split('\n'))
        {
            if (!line.StartsWith('{')) continue;
            var candidate = OutputParsing.ParseObject(line);
            if (candidate is not null && OutputParsing.AsString(candidate["type"]) == "result")
            {
                found = candidate;
            }
        }
        return found;
    }

    private static RunOutcome ParseClaude(string stdout)
    {
        var result = ResultLine(stdout);
        if (result is null) return new();

        return new()
        {
            Found = true,
            // Python's `is not False`: only the JSON literal false counts as success.
            IsError = result["is_error"]?.ToJsonString() != "false",
            Text = OutputParsing.AsString(result["result"]) ?? "",
            Summary = new()
            {
                ["is_error"] = result["is_error"]?.DeepClone(),
                ["subtype"] = result["subtype"]?.DeepClone(),
                ["api_error_status"] = result["api_error_status"]?.DeepClone(),
            },
        };
    }
}
