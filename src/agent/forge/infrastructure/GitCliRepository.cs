// Infrastructure: the local repository through the git command line. Every git command line and every git output format
// is handled here. Each failure keeps the message of the Python helper: run() for the repository commands and the diff's
// own form for the comparison.

using System;
using System.Collections.Generic;
using System.Linq;

sealed class GitCliRepository : IRepository
{
    readonly IProcessRunner processes;

    public GitCliRepository(IProcessRunner processes)
    {
        this.processes = processes;
    }

    public void ConfigureIdentity(string name, string email)
    {
        Run("config", "user.name", name);
        Run("config", "user.email", email);
    }

    public void FetchBranch(string branch) => Run("fetch", "-q", "origin", branch);

    public void CheckoutBranchFrom(string branch, string startPoint) => Run("checkout", "-q", "-B", branch, startPoint);

    public void RemovePath(string path) => Run("rm", "-r", "-q", "--ignore-unmatch", "--", path);

    public void ApplyPatch(string absolutePatchPath) =>
        Run("apply", "--index", "--whitespace=nowarn", "-p2", absolutePatchPath);

    public void Commit(string message) => Run("commit", "-q", "-m", message);

    public void PushHeadTo(string branch) => Run("push", "-q", "origin", $"HEAD:refs/heads/{branch}");

    public string Head() => PyCompat.Strip(Run("rev-parse", "HEAD"));

    public string RemoteHead(string branch) => PyCompat.Strip(Run("rev-parse", $"origin/{branch}"));

    public bool IsAncestor(string ancestor, string descendant) =>
        processes.Run(RepositoryArgv("merge-base", "--is-ancestor", ancestor, descendant)).ExitCode == 0;

    public IReadOnlyList<string> CommitterAddressesBetween(string from, string to) =>
        PyCompat.SplitWhitespace(Run("log", "--format=%ae%n%ce", $"{from}..{to}"));

    // git diff with --binary: the patch carries the binary contents too.
    public byte[] ComparePatch(string scratchDirectory) =>
        Diff(scratchDirectory, "--binary", "--no-renames", "--no-color").Stdout;

    // The changed paths, from the name listing. Git names each side a/<path> or b/<path>, so each name is cut by its first two
    // characters, and a deleted file's name is /dev/null, which becomes ev/null. That is what the original script produces,
    // and the port keeps it: see the notes in the README.
    public IReadOnlyList<string> ChangedPaths(string scratchDirectory)
    {
        var raw = Diff(scratchDirectory, "--no-renames", "--name-only", "-z").StdoutText;
        return raw.Split('\0')
            .Where(n => n.Length > 2)
            .Select(n => n.Substring(2))
            .Distinct()
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToList();
    }

    // Both trees are compared with no user or system configuration. Exit codes 0 and 1 are both normal: 1 means the trees
    // differ (git implies --exit-code with --no-index).
    ProcessResult Diff(string directory, params string[] options)
    {
        var argv = new List<string> { "git", "diff", "--no-index" };
        argv.AddRange(options);
        argv.Add("a");
        argv.Add("b");
        var env = new Dictionary<string, string>
        {
            ["GIT_CONFIG_GLOBAL"] = "/dev/null",
            ["GIT_CONFIG_SYSTEM"] = "/dev/null",
            ["GIT_CONFIG_NOSYSTEM"] = "1",
        };
        var result = processes.Run(argv, directory, env);
        if (result.ExitCode != 0 && result.ExitCode != 1)
        {
            throw new ForgeError($"git diff failed ({result.ExitCode}): {result.Stderr}");
        }
        return result;
    }

    // run(): "git -C target <args> failed (code): stderr".
    string Run(params string[] args)
    {
        var argv = RepositoryArgv(args);
        var result = processes.Run(argv);
        if (result.ExitCode != 0)
        {
            throw new ForgeError($"{string.Join(" ", argv.Take(3))} failed ({result.ExitCode}): {PyCompat.Strip(result.Stderr)}");
        }
        return result.StdoutText;
    }

    // Every repository command runs in the target checkout.
    static List<string> RepositoryArgv(params string[] args)
    {
        var argv = new List<string> { "git", "-C", "target" };
        argv.AddRange(args);
        return argv;
    }
}
