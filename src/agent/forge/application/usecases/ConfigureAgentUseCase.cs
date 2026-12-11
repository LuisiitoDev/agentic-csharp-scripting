static class ConfigureAgentUseCase
{
    // Python: agent = argv[1] if given, else AGENT. The settings are written as key=value lines, and to GITHUB_OUTPUT when set.
    // mcp_config is the runtime's MCP config (empty for none), mcp_packages the packages to install first, and memory
    // what the role may do with the memory file: off, read or write.
    public static int Execute(IList<string> args, IDictionary<string, string> env, IWorkspace workspace, IAgentRuntime runtime)
    {
        var agent = args.Count > 0 ? args[0] : EnvVars.Optional(env, "AGENT");
        AgentPolicy policy;
        try
        {
            policy = AgentPolicy.For(agent);
        }
        catch (ArgumentException e)
        {
            workspace.WriteOut($"::error::{e.Message}\n");
            return 1;
        }

        RuntimeSettings settings;
        try
        {
            settings = runtime.Settings(policy, env);
        }
        catch (Unsupported e)
        {
            workspace.WriteOut($"::error::{e.Message}\n");
            return 1;
        }

        var lines = string.Concat(
            $"tools={string.Join(",", settings.Tools)}\n",
            $"disallowed={string.Join(",", settings.Disallowed)}\n",
            $"domains={string.Join(",", settings.Domains)}\n",
            $"turns={policy.Turns}\n",
            $"writer={(policy.ChangesFiles ? "true" : "false")}\n",
            $"mcp_config={settings.Mcp.Config}\n",
            $"mcp_packages={string.Join(",", settings.Mcp.Packages)}\n",
            $"memory={MemoryStore.Access(policy, env)}\n");
        var output = EnvVars.Optional(env, "GITHUB_OUTPUT");
        if (output.Length > 0) workspace.AppendText(output, lines);
        workspace.WriteOut(lines);
        return 0;
    }
}
