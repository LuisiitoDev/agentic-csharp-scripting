// The MCP servers one run starts: the runtime's config for them (one line of JSON, empty when there are none) and the
// pinned packages that must be installed before the run, outside the firewall.
sealed record McpSetup(string Config, IReadOnlyList<string> Packages)
{
    public static readonly McpSetup None = new("", []);
}
