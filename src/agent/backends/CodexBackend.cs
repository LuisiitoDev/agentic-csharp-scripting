// Backend: OpenAI Codex (`codex exec`). Codex has no per-tool allow or deny list, so the runner refuses those settings.


using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

// Codex has no per-tool allow or deny list. Its closest control is the sandbox, which is fixed to read-only here.
// The success path (exit code 0 plus the -o file) is assumed from the CLI help. The failure path (turn.failed plus
// a non-zero exit) was seen in a real run.
sealed class CodexBackend : AgentBackend
{
    private static readonly Regex ModelRegex = new(@"\A[A-Za-z0-9][A-Za-z0-9._:/-]*\z");

    public override string Name => "codex";
    public override string DisplayName => "Codex";
    public override string Binary => "codex";
    public override Regex ModelPattern => ModelRegex;

    // Codex reads CODEX_API_KEY in exec mode (verified: OPENAI_API_KEY is ignored). Both names are secrets, so both are
    // stripped from awf's own environment.
    public override string[] RequiredVars => ["CODEX_API_KEY"];
    public override string[] SecretVars => ["CODEX_API_KEY", "OPENAI_API_KEY"];
    public override string[] Unsupported => ["ALLOWED_TOOLS", "DISALLOWED_TOOLS", "MAX_TURNS", "MCP_CONFIG", "EFFORT"];
    // Only the domain default: Codex cannot enforce tool or turn limits, so those must stay empty.
    public override Dictionary<string, string> Defaults =>
        new() { ["ALLOW_DOMAINS"] = "api.openai.com" };

    public override List<string> EnvLines(Dictionary<string, string> env) =>
        [$"CODEX_API_KEY={env["CODEX_API_KEY"]}"];

    public override List<string> Argv(string binary, Dictionary<string, string> env, string resultFile) =>
    [
        binary, "exec", "--json", "-s", "read-only", "--skip-git-repo-check", "--ephemeral",
        "-m", env["MODEL"], "-o", resultFile, "-",
    ];

    public override RunOutcome Parse(string stdout, string? resultText, int exitCode) =>
        ParseCodex(stdout, resultText, exitCode);

    // Codex: a `turn.failed` event or a non-zero exit means failure. Success needs the -o file, which holds the last message.
    private static RunOutcome ParseCodex(string stdout, string? resultText, int exitCode)
    {
        bool turnFailed = false;
        foreach (var line in stdout.Split('\n'))
        {
            if (!line.StartsWith('{')) continue;
            var evt = OutputParsing.ParseObject(line);
            if (evt is not null && OutputParsing.AsString(evt["type"]) == "turn.failed") turnFailed = true;
        }

        if (!turnFailed && exitCode != 0) return new();
        if (!turnFailed && resultText is null) return new();

        var outcome = new RunOutcome
        {
            Found = true,
            IsError = turnFailed,
            Text = turnFailed ? "" : resultText ?? "",
        };
        outcome.Summary = new()
        {
            ["is_error"] = outcome.IsError,
            ["subtype"] = turnFailed ? "turn.failed" : "success",
            ["api_error_status"] = null,
        };
        return outcome;
    }
}
