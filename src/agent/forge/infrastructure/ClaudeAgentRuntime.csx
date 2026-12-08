// Infrastructure: the Claude Code runtime. The only place that names its tools, its permission patterns, or the hosts an
// agent may reach. Each capability lists its entries in the order the settings must carry them.

using System.Collections.Generic;
using System.Linq;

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

    public RuntimeSettings Settings(AgentPolicy policy)
    {
        var tools = ToolsByCapability
            .Where(entry => policy.Allows(entry.Capability))
            .SelectMany(entry => entry.Tools)
            .ToList();

        var domains = HostsByCapability
            .Where(entry => policy.Allows(entry.Capability))
            .SelectMany(entry => entry.Hosts)
            .ToList();

        IEnumerable<string> disallowed = AgentPolicy.Forbidden.SelectMany(PatternsWithheldBy);
        if (!policy.Allows(Capability.GeneralNetworkCalls))
        {
            disallowed = disallowed.Concat(NetworkCallPatterns);
        }

        return new RuntimeSettings(tools, disallowed.ToList(), domains);
    }

    static string[] PatternsWithheldBy(Capability capability) => capability switch
    {
        Capability.WebAccess => ["WebFetch", "WebSearch"],
        Capability.ReadProcessEnvironment => ["Read(//proc/**)", "Bash(printenv:*)", "Bash(env:*)"],
        _ => [],
    };
}
