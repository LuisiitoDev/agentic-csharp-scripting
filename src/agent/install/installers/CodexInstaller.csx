// Installer: OpenAI Codex CLI from npm. The `codex` bin is a Node launcher, so Node must be on PATH as well.

#load "../core/AgentInstaller.csx"

sealed class CodexInstaller : AgentInstaller
{
    public override string Name => "codex";
    public override string Package => "@openai/codex@0.174.0";
    public override string Binary => "codex";
}
