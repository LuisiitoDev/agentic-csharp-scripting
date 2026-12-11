// Infrastructure: the Codex runtime. Codex has no per-tool deny list, so it cannot withhold the capabilities that every
// role lacks (web access, reading the process environment). Its sandbox is read-only, so it cannot edit files either.
// It therefore refuses every role, and no settings are produced for it.

sealed class CodexAgentRuntime : IAgentRuntime
{
    public RuntimeSettings Settings(AgentPolicy policy, IDictionary<string, string> env) =>
        throw new Unsupported(
            "codex has no deny list, so it cannot withhold web access or reading the process environment, and its sandbox is read-only");
}
