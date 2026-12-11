// The only place agent installers are listed. Selection is computed here, so the runner never names a concrete installer.
// Adding an agent means one line in Installers below.
static class InstallerRegistry
{
    public const string DefaultAgent = "claude";

    // Claude Code from npm. The package needs Node 22 or newer (its engines field), which the action sets up.
    // Codex: the `codex` bin is a Node launcher, so Node must be on PATH as well.
    private static readonly AgentInstaller[] Installers =
    [
        new("claude", "@anthropic-ai/claude-code@2.1.317", "claude"),
        new("codex", "@openai/codex@0.174.0", "codex"),
    ];

    // Every name the registry accepts, for error messages.
    public static IEnumerable<string> Names => Installers.Select(i => i.Name);

    // Unset or empty selects the default. Matching is exact. Returns null for an unknown name.
    public static AgentInstaller? Resolve(string name)
    {
        var wanted = string.IsNullOrEmpty(name) ? DefaultAgent : name;
        return Installers.FirstOrDefault(i => i.Name == wanted);
    }
}
