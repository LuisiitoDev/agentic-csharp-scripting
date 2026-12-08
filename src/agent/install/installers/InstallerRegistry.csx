// The only place agent installers are listed. Selection is computed here, so the runner never names a concrete installer.
// Adding an agent means one new file plus one line in Installers below.

#load "../core/AgentInstaller.csx"
#load "ClaudeInstaller.csx"
#load "CodexInstaller.csx"

using System.Collections.Generic;
using System.Linq;

static class InstallerRegistry
{
    public const string DefaultAgent = "claude";

    private static readonly AgentInstaller[] Installers = { new ClaudeInstaller(), new CodexInstaller() };

    // Every name the registry accepts, for error messages.
    public static IEnumerable<string> Names => Installers.Select(i => i.Name);

    // Unset or empty selects the default. Matching is exact. Returns null for an unknown name.
    public static AgentInstaller Resolve(string name)
    {
        var wanted = string.IsNullOrEmpty(name) ? DefaultAgent : name;
        return Installers.FirstOrDefault(i => i.Name == wanted);
    }
}
