// The agents' memory: one file that outlives a run, because the workflow restores it before the run and saves it after.
// FORGE_MEMORY_FILE names it (an absolute path); when that is unset or empty, the memory is off for every role.
static class MemoryStore
{
    public const string FileVariable = "FORGE_MEMORY_FILE";

    // What a role may do with the memory in this run: "off", "read" or "write". The workflow saves the file only after
    // a "write" run, so a role that only reads cannot change what later runs see, even by editing the file directly.
    public static string Access(AgentPolicy policy, IDictionary<string, string> env)
    {
        if (EnvVars.Optional(env, FileVariable).Length == 0) return "off";
        if (policy.Allows(Capability.WriteMemory)) return "write";
        return policy.Allows(Capability.ReadMemory) ? "read" : "off";
    }
}
