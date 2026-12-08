// The only place agent backends are listed. Selection and the secret set are computed here, so the runner never
// names a concrete backend. Adding an agent means one new file plus one line in Backends below.

#load "../core/AgentBackend.csx"
#load "ClaudeBackend.csx"
#load "CodexBackend.csx"

using System.Collections.Generic;
using System.Linq;

static class AgentRegistry
{
    public const string DefaultAgent = "claude";

    private static readonly AgentBackend[] Backends = { new ClaudeBackend(), new CodexBackend() };

    // Unset or empty selects the default. Matching is exact. Returns null for an unknown name.
    public static AgentBackend Resolve(string name)
    {
        var wanted = string.IsNullOrEmpty(name) ? DefaultAgent : name;
        return Backends.FirstOrDefault(b => b.Name == wanted);
    }

    // Every backend's secrets, not only the selected one's: awf must not inherit any of them.
    public static List<string> AllSecretVars() =>
        Backends.SelectMany(b => b.SecretVars).Append("AGENT_GH_TOKEN").ToList();
}
