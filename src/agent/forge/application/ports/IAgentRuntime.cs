// Translates a role's policy into the settings of one agent runtime. The adapter for a runtime names its tools and hosts.
// The environment says which optional services are configured for this run (for example the memory file).
interface IAgentRuntime
{
    RuntimeSettings Settings(AgentPolicy policy, IDictionary<string, string> env);
}
