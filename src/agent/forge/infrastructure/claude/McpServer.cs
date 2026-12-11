// One MCP server the agents may use. Name is the server key, so its tools are `mcp__<Name>__<tool>`. Tools lists the
// tools each capability grants: a role gets only the tools of the capabilities its policy grants, and Claude Code refuses
// the rest. Hosts are the domains the server itself must reach through the firewall (none for a local server).
sealed record McpServer(string Name, McpLaunch Launch, (Capability Capability, string[] Tools)[] Tools, string[] Hosts);
