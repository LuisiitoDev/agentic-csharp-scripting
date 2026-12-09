static class ConfigureAgentUseCase
{
    // Python: agent = argv[1] if given, else AGENT. The settings are written as key=value lines, and to GITHUB_OUTPUT when set.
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
            settings = runtime.Settings(policy);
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
            $"writer={(policy.ChangesFiles ? "true" : "false")}\n");
        var output = EnvVars.Optional(env, "GITHUB_OUTPUT");
        if (output.Length > 0) workspace.AppendText(output, lines);
        workspace.WriteOut(lines);
        return 0;
    }
}
