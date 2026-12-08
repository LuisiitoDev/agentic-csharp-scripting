// Use case: turns what the agent changed in the working copy into a patch, without trusting the copy's own metadata. Port
// of .github/forge/claude/collect_changes.py.
//
// The agent may have rewritten its repository configuration or hooks, and tools would run them. So the pristine copy
// taken before the run is compared with the final tree with the metadata directory removed from both sides.
//
// The patch applies with `apply -p2` (its paths are a/<path> and b/<path>). names-out lists the changed paths.

using System.Collections.Generic;
using System.Linq;

sealed class CollectChanges
{
    // The metadata directory that is never compared, and never copied.
    const string MetadataDirectory = ".git";

    readonly IRepository repository;
    readonly IWorkspace workspace;

    public CollectChanges(IRepository repository, IWorkspace workspace)
    {
        this.repository = repository;
        this.workspace = workspace;
    }

    public void Execute(string baseDirectory, string workDirectory, string patchOut, string namesOut)
    {
        byte[] patch;
        IReadOnlyList<string> names;
        var scratch = workspace.CreateTemporaryDirectory();
        try
        {
            workspace.CopyTree(baseDirectory, $"{scratch}/a", MetadataDirectory);
            workspace.CopyTree(workDirectory, $"{scratch}/b", MetadataDirectory);
            patch = repository.ComparePatch(scratch);
            names = repository.ChangedPaths(scratch);
        }
        finally
        {
            workspace.DeleteDirectory(scratch);
        }

        workspace.WriteBytes(patchOut, patch);
        workspace.WriteText(namesOut, string.Concat(names.Select(n => n + "\n")));
    }
}
