using System;
using System.Collections.Generic;
using System.Linq;

static class ConfigureAgentUseCase
{
    // Python: agent = argv[1] if given, else AGENT. The settings are written as key=value lines, and to GITHUB_OUTPUT when set.
    public static int Execute(IList<string> args, IDictionary<string, string> env, IWorkspace workspace, IAgentRuntime runtime)
    {
        var agent = args.Count > 0 ? args[0] : Env(env, "AGENT");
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

        var settings = runtime.Settings(policy);
        var lines = string.Concat(
            $"tools={string.Join(",", settings.Tools)}\n",
            $"disallowed={string.Join(",", settings.Disallowed)}\n",
            $"domains={string.Join(",", settings.Domains)}\n",
            $"turns={policy.Turns}\n",
            $"writer={(policy.ChangesFiles ? "true" : "false")}\n");
        var output = Env(env, "GITHUB_OUTPUT");
        if (output.Length > 0) workspace.AppendText(output, lines);
        workspace.WriteOut(lines);
        return 0;
    }

    static string Env(IDictionary<string, string> env, string name) =>
        env.TryGetValue(name, out var value) ? value ?? "" : "";
}
