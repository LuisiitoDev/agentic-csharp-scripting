// Seals the agents' memory before it is cached, and opens it after it is restored. The key is FORGE_MEMORY_KEY (32 bytes,
// base64), the target is TARGET. The key is never printed. Exit codes: 0 done, 1 refused, 2 usage.
//   seal <plain> <sealed>   writes the sealed copy of <plain>.
//   open <sealed> <plain>   writes the plain memory. A missing <sealed> is a first run: nothing to open. One that does not
//                           open (another key, another target, or changed) is dropped with a warning, and the run starts
//                           with an empty memory: the agents never see memory the key did not seal.
static class SealMemoryUseCase
{
    public static int Execute(IList<string> args, IDictionary<string, string> env, IWorkspace workspace)
    {
        if (args.Count != 3 || (args[0] != "seal" && args[0] != "open"))
        {
            workspace.WriteError("usage: memory_seal.cs seal <plain> <sealed> | open <sealed> <plain>\n");
            return 2;
        }

        var target = EnvVars.Optional(env, "TARGET");
        if (!InputRules.IsRepository(target))
        {
            workspace.WriteOut("::error::TARGET must be owner/name\n");
            return 1;
        }
        var key = Key(EnvVars.Optional(env, "FORGE_MEMORY_KEY"));
        if (key is null)
        {
            workspace.WriteOut("::error::memory is on, so the secret FORGE_MEMORY_KEY must hold 32 random bytes in base64\n");
            return 1;
        }

        var (from, to) = (args[1], args[2]);
        if (args[0] == "seal")
        {
            workspace.WriteBytes(to, MemorySeal.Seal(workspace.ReadBytes(from), key, target));
            workspace.WriteOut("memory sealed\n");
            return 0;
        }

        var sealedBytes = workspace.TryReadBytes(from);
        if (sealedBytes is null)
        {
            workspace.WriteOut("no memory yet\n");
            return 0;
        }
        var plain = MemorySeal.Open(sealedBytes, key, target);
        if (plain is null)
        {
            workspace.WriteOut("::warning::the stored memory does not open with FORGE_MEMORY_KEY for this target; starting empty\n");
            return 0;
        }
        workspace.WriteBytes(to, plain);
        workspace.WriteOut("memory opened\n");
        return 0;
    }

    static byte[]? Key(string text)
    {
        try
        {
            var key = Convert.FromBase64String(text.Trim());
            return key.Length == MemorySeal.KeySize ? key : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
