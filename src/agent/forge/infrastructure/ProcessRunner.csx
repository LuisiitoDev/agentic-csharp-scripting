using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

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
        if (workingDirectory != null) info.WorkingDirectory = workingDirectory;
        if (env != null)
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
