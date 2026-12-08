// Installer: Claude Code from npm. The package needs Node 22 or newer (its engines field), which the action sets up.

#load "../core/AgentInstaller.csx"

sealed class ClaudeInstaller : AgentInstaller
{
    public override string Name => "claude";
    public override string Package => "@anthropic-ai/claude-code@2.1.317";
    public override string Binary => "claude";
}
