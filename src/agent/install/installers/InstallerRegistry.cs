// The only place agent installers are listed. Selection is computed here, so the runner never names a concrete installer.
// Adding an agent means one class in this file plus one line in Installers below.

// Installer: Claude Code from npm. The package needs Node 22 or newer (its engines field), which the action sets up.
sealed class ClaudeInstaller : AgentInstaller
{
    public override string Name => "claude";
    public override string Package => "@anthropic-ai/claude-code@2.1.317";
    public override string Binary => "claude";
}

// Installer: OpenAI Codex CLI from npm. The `codex` bin is a Node launcher, so Node must be on PATH as well.
sealed class CodexInstaller : AgentInstaller
{
    public override string Name => "codex";
    public override string Package => "@openai/codex@0.174.0";
    public override string Binary => "codex";
}

static class InstallerRegistry
{
    public const string DefaultAgent = "claude";

    private static readonly AgentInstaller[] Installers = [new ClaudeInstaller(), new CodexInstaller()];

    // Every name the registry accepts, for error messages.
    public static IEnumerable<string> Names => Installers.Select(i => i.Name);

    // Unset or empty selects the default. Matching is exact. Returns null for an unknown name.
    public static AgentInstaller Resolve(string name)
    {
        var wanted = string.IsNullOrEmpty(name) ? DefaultAgent : name;
        return Installers.FirstOrDefault(i => i.Name == wanted);
    }
}
