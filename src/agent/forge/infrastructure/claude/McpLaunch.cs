// How one MCP server starts inside the firewall: its npm package, pinned to an exact version and installed before the
// run; the command that package installs; and its environment. Each environment entry maps the server's variable to the
// engine variable that holds its value. The server sees only those, plus PATH and HOME (see ClaudeAgentRuntime). Values
// land in a config file the agent can read, so never map a secret here.
sealed record McpLaunch(string Package, string Command, IReadOnlyDictionary<string, string> Env);
