// Translates a role's policy into the settings of one agent runtime. The adapter for a runtime names its tools and hosts.
interface IAgentRuntime
{
    RuntimeSettings Settings(AgentPolicy policy);
}

// The settings one agent runtime takes for a role: the tools it may use, the tool patterns it must refuse, and the hosts
// it may reach.
sealed record RuntimeSettings(IReadOnlyList<string> Tools, IReadOnlyList<string> Disallowed, IReadOnlyList<string> Domains);
