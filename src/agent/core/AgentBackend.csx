// Core: the strategy contract. Each agent CLI is one subclass of AgentBackend. The runner depends only on this type.

#load "RunOutcome.csx"

using System.Collections.Generic;
using System.Text.RegularExpressions;

// Everything the runner needs to know about one agent CLI.
abstract class AgentBackend
{
    // Identity. Abstract: every backend must say what it is.
    public abstract string Name { get; }             // value of AGENT
    public abstract string DisplayName { get; }      // used in ::error:: messages
    public abstract string Binary { get; }           // agent CLI, looked up on PATH

    // Policy. Abstract where the backend must decide; virtual where an empty default is the common case.
    public abstract Regex ModelPattern { get; }
    public virtual string[] Prerequisites => new string[0];       // extra binaries that must exist (claude needs node)
    public virtual string[] RequiredVars => new string[0];        // besides the common ones
    public virtual string[] SecretVars => new string[0];          // must never reach awf itself
    public virtual Dictionary<string, string> Defaults => new Dictionary<string, string>();
    public virtual string[] Unsupported => new string[0];         // settings this backend cannot enforce: must be empty
    public virtual string Validate(Dictionary<string, string> env) => null;   // an error message, or null

    // Behaviour. Abstract: every backend must build its own env file, command and result.
    public abstract List<string> EnvLines(Dictionary<string, string> env);
    public abstract List<string> Argv(string binary, Dictionary<string, string> env, string resultFile);
    public abstract RunOutcome Parse(string stdout, string resultText, int exitCode);
}
