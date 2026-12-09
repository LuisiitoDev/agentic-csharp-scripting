using System.Diagnostics;
using System.Text;

interface IProcessRunner
{
    // Runs argv without a shell. `env` adds or overrides variables. Never throws for a non-zero exit code: the caller
    // decides.
    ProcessResult Run(IList<string> argv, string workingDirectory = null, IDictionary<string, string> env = null);
}

sealed class ProcessResult
{
    public int ExitCode;
    public byte[] Stdout;
    public string Stderr;

    public string StdoutText => Encoding.UTF8.GetString(Stdout);
}

sealed class ProcessRunner : IProcessRunner
{
    public ProcessResult Run(IList<string> argv, string workingDirectory = null, IDictionary<string, string> env = null)
    {
        var info = new ProcessStartInfo(argv[0])
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in argv.Skip(1))
        {
            info.ArgumentList.Add(argument);
        }
        if (workingDirectory is not null) info.WorkingDirectory = workingDirectory;
        if (env is not null)
        {
            foreach (var pair in env)
            {
                info.Environment[pair.Key] = pair.Value;
            }
        }

        using var process = Process.Start(info) ?? throw new ForgeError($"could not start {argv[0]}");
        var stderr = process.StandardError.ReadToEndAsync();
        var stdout = new MemoryStream();
        process.StandardOutput.BaseStream.CopyTo(stdout);
        process.WaitForExit();
        return new ProcessResult
        {
            ExitCode = process.ExitCode,
            Stdout = stdout.ToArray(),
            Stderr = stderr.Result,
        };
    }
}
