// The settings one agent runtime takes for a role: the tools it may use, the tool patterns it must refuse, the hosts it
// may reach, and the MCP servers it starts.
sealed record RuntimeSettings(
    IReadOnlyList<string> Tools, IReadOnlyList<string> Disallowed, IReadOnlyList<string> Domains, McpSetup Mcp);
