// Core: the strategy contract for installing one agent CLI. Each agent is one subclass of AgentInstaller. The installer
// runner depends only on this type.

using System.Collections.Generic;

// Everything the installer runner needs to know about one agent CLI.
abstract class AgentInstaller
{
    public abstract string Name { get; }       // value of AGENT
    public abstract string Package { get; }    // npm package spec, pinned as name@version
    public abstract string Binary { get; }     // command the install must leave on PATH

    // The command that installs Package, given the full path of npm. Global npm install by default; an installer can
    // override it when its agent needs another method.
    public virtual List<string> Argv(string npm) => new List<string> { npm, "install", "-g", Package };
}
