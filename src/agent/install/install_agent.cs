#!/usr/bin/env -S dotnet --
#:include core/**/*.cs
#:include installers/**/*.cs
#:property PublishAot=false
#:property Nullable=disable
// Host: .NET 10 file-based app (SDK 10.0.300+). Run: dotnet run --file src/agent/install/install_agent.cs
//
// Installs the agent CLI named by AGENT with that agent's installer strategy. Called by the composite action
// .github/actions/awf before the run step. Environment:
//   AGENT   which agent to install: `claude` (default) or `codex`
//
// Layout (dependencies point inward; this file is the composition root):
//   core/        AgentInstaller (abstract strategy): the contract. No agent-specific code.
//   installers/  one subclass of AgentInstaller per agent, InstallerRegistry: the only place they are listed.
//   install_agent.cs: the runner. It resolves an installer by AGENT and runs its command.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

int Fail(string message)
{
    Console.WriteLine($"::error::{message}");
    return 1;
}

// Stand-in for Python's shutil.which.
string Which(string name)
{
    var dirs = (Environment.GetEnvironmentVariable("PATH") ?? "")
        .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
    foreach (var dir in dirs)
    {
        var candidate = Path.Combine(dir, name);
        if (!File.Exists(candidate)) continue;
        if (OperatingSystem.IsWindows() || (File.GetUnixFileMode(candidate) & UnixFileMode.UserExecute) != 0)
        {
            return candidate;
        }
    }
    return null;
}

int Run(string agentName)
{
    var installer = InstallerRegistry.Resolve(agentName);
    // The input value is never echoed: a newline in it could inject workflow commands.
    if (installer == null) return Fail($"agent must be one of: {string.Join(", ", InstallerRegistry.Names)}");

    var npm = Which("npm");
    if (npm == null) return Fail("npm must be installed");

    var argv = installer.Argv(npm);
    var startInfo = new ProcessStartInfo(argv[0]) { UseShellExecute = false };
    foreach (var argument in argv.Skip(1))
    {
        startInfo.ArgumentList.Add(argument);
    }

    using var proc = Process.Start(startInfo)!;
    proc.WaitForExit();
    if (proc.ExitCode != 0)
    {
        return Fail($"npm install of {installer.Package} failed with exit code {proc.ExitCode}");
    }

    if (Which(installer.Binary) == null)
    {
        return Fail($"{installer.Binary} is not on PATH after installing {installer.Package}");
    }

    Console.WriteLine($"installed {installer.Package}");
    return 0;
}

return Run(Environment.GetEnvironmentVariable("AGENT") ?? "");
