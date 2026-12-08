using System.Collections.Generic;

// The local repository the engine works in, and the comparison of two trees.
interface IRepository
{
    void ConfigureIdentity(string name, string email);

    // Fetches `branch` from the remote.
    void FetchBranch(string branch);

    // Points `branch` at `startPoint` and checks it out.
    void CheckoutBranchFrom(string branch, string startPoint);

    // Removes a path from the index and the working tree, if it is tracked.
    void RemovePath(string path);

    // Applies a patch in the format ComparePatch returns, to the index and the working tree.
    void ApplyPatch(string absolutePatchPath);

    void Commit(string message);

    // Pushes HEAD to `branch` on the remote.
    void PushHeadTo(string branch);

    string Head();

    // The commit that `branch` on the remote points at.
    string RemoteHead(string branch);

    bool IsAncestor(string ancestor, string descendant);

    // The author and committer addresses of the commits in from..to, one entry per address.
    IReadOnlyList<string> CommitterAddressesBetween(string from, string to);

    // The patch that turns tree `a` into tree `b`, where `scratchDirectory` holds both trees under those names. Its
    // paths are a/<path> and b/<path>. Trees are compared with no user or system configuration.
    byte[] ComparePatch(string scratchDirectory);

    // The sorted, distinct paths that differ between the trees `a` and `b` in `scratchDirectory`.
    IReadOnlyList<string> ChangedPaths(string scratchDirectory);
}
