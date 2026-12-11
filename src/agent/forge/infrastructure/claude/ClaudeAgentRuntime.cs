// Infrastructure: the Claude Code runtime. The only place that names its tools, its permission patterns, or the hosts an
// agent may reach. Each capability lists its entries in the order the settings must carry them. The MCP servers are listed
// in McpServers.cs; this class turns the ones a role may use into tools, hosts and Claude Code's --mcp-config JSON.

using System.Text.Json.Nodes;


sealed class ClaudeAgentRuntime : IAgentRuntime
{
    static readonly (Capability Capability, string[] Tools)[] ToolsByCapability =
    [
        (Capability.ReadFiles, ["Read", "Grep", "Glob"]),
        (Capability.EditFiles, ["Edit", "Write"]),
        (Capability.RunCommands, ["Bash"]),
    ];

    static readonly (Capability Capability, string[] Hosts)[] HostsByCapability =
    [
        (Capability.ReachModelProvider, ["api.anthropic.com"]),
        (Capability.ReachChangeHost, ["api.github.com", "github.com"]),
        (Capability.ReachPackageRegistries,
        [
            "registry.npmjs.org", "registry.yarnpkg.com", "api.nuget.org", "www.nuget.org",
            "dotnetcli.azureedge.net", "builds.dotnet.microsoft.com", "pypi.org", "files.pythonhosted.org",
        ]),
    ];

    // The fetch and shell patterns of the general network tools, refused unless a role is granted them.
    static readonly string[] NetworkCallPatterns = ["Bash(curl:*)", "Bash(wget:*)"];

    public RuntimeSettings Settings(AgentPolicy policy, IDictionary<string, string> env)
    {
        var servers = McpServers.All.Where(server => Starts(server, policy, env)).ToList();

        var tools = ToolsByCapability
            .Where(entry => policy.Allows(entry.Capability))
            .SelectMany(entry => entry.Tools)
            .Concat(servers.SelectMany(server => server.Tools
                .Where(entry => policy.Allows(entry.Capability))
                .SelectMany(entry => entry.Tools.Select(tool => $"mcp__{server.Name}__{tool}"))))
            .ToList();

        var domains = HostsByCapability
            .Where(entry => policy.Allows(entry.Capability))
            .SelectMany(entry => entry.Hosts)
            .Concat(servers.SelectMany(server => server.Hosts))
            .Distinct()
            .ToList();

        IEnumerable<string> disallowed = AgentPolicy.Forbidden.SelectMany(PatternsWithheldBy);
        if (!policy.Allows(Capability.GeneralNetworkCalls))
        {
            disallowed = disallowed.Concat(NetworkCallPatterns);
        }

        var mcp = servers.Count == 0
            ? McpSetup.None
            : new McpSetup(McpConfig(servers, env), servers.Select(server => server.Launch.Package).ToList());
        return new RuntimeSettings(tools, disallowed.ToList(), domains, mcp);
    }

    // A server starts when the role is granted one of its tools and every engine variable it reads is set.
    static bool Starts(McpServer server, AgentPolicy policy, IDictionary<string, string> env) =>
        server.Tools.Any(entry => policy.Allows(entry.Capability))
        && server.Launch.Env.Values.All(name => EnvVars.Optional(env, name).Length > 0);

    // Claude Code's --mcp-config: {"mcpServers": {"<name>": {"type": "stdio", "command", "args", "env"}}}, on one line.
    //
    // A server Claude Code starts inherits Claude's whole environment, tokens included (ADR-0026 withholds that from
    // every role). So each server starts under `env -i`, with PATH and HOME (expanded by Claude Code from its own) and
    // its mapped variables only. A value with a control character is refused: it would break the key=value output this
    // config travels in. A `$` is refused too: Claude Code would expand it.
    static string McpConfig(IEnumerable<McpServer> servers, IDictionary<string, string> env)
    {
        var entries = new JsonObject();
        foreach (var server in servers)
        {
            var args = new JsonArray("-i", "PATH=${PATH}", "HOME=${HOME}");
            foreach (var (variable, source) in server.Launch.Env)
            {
                var value = EnvVars.Optional(env, source);
                if (value.Any(char.IsControl)) throw new Unsupported($"{source} must be a single line");
                if (value.Contains('$')) throw new Unsupported($"{source} must not contain $");
                args.Add($"{variable}={value}");
            }
            args.Add(server.Launch.Command);
            entries[server.Name] = new JsonObject
            {
                ["type"] = "stdio",
                ["command"] = "env",
                ["args"] = args,
            };
        }
        return new JsonObject { ["mcpServers"] = entries }.ToJsonString();
    }

    static string[] PatternsWithheldBy(Capability capability) => capability switch
    {
        Capability.WebAccess => ["WebFetch", "WebSearch"],
        Capability.ReadProcessEnvironment => ["Read(//proc/**)", "Bash(printenv:*)", "Bash(env:*)"],
        _ => [],
    };
}
