using System.Collections.Generic;

// Translates a role's policy into the settings of one agent runtime. The adapter for a runtime names its tools and hosts.
interface IAgentRuntime
{
    RuntimeSettings Settings(AgentPolicy policy);
}
