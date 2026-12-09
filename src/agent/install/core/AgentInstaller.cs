// Core: how one agent CLI is installed. The installer runner depends only on this type; the agents themselves are listed
// in installers/InstallerRegistry.cs.

// Everything the installer runner needs to know about one agent CLI.
sealed record AgentInstaller(string Name, string Package, string Binary)
{
    // The command that installs Package, given the full path of npm: a global npm install.
    public List<string> Argv(string npm) => [npm, "install", "-g", Package];
}
