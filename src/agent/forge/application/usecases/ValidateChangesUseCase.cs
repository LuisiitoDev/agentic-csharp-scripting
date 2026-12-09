using System;
using System.Collections.Generic;
using System.Linq;

static class ValidateChangesUseCase
{
    // Usage: validate_changes <agent> <issue> <patch>, with the changed paths on stdin. Prints one reason per line.
    public static int Execute(IList<string> args, IDictionary<string, string> env, IWorkspace workspace)
    {
        if (args.Count != 3)
        {
            workspace.WriteError("usage: validate_changes.py <agent> <issue> <patch>\n");
            return 2;
        }
        var agent = args[0];
        var issue = args[1];
        var patch = args[2];

        // A missing or unreadable patch counts as no change, as the Python script's OSError handler did.
        var patchBytes = workspace.TryReadBytes(patch) ?? Array.Empty<byte>();

        // sys.stdin does not translate newlines in Python (only file reads opened in text mode do), so a "\r" is kept.
        var paths = workspace.ReadStandardInput().Split('\n');
        var allowed = env.TryGetValue("ALLOWED", out var value) ? value ?? "" : "";
        var reasons = ChangeValidation.Validate(agent, issue, paths, allowed, patchBytes);
        foreach (var reason in reasons)
        {
            workspace.WriteOut(reason + "\n");
        }
        return reasons.Count > 0 ? 1 : 0;
    }
}
