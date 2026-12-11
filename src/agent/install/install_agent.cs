#!/usr/bin/env -S dotnet --
#:include core/**/*.cs
#:include installers/**/*.cs
#:property PublishAot=false
#:property Nullable=disable
// Host: .NET 10 file-based app (SDK 10.0.300+). Run: dotnet run --file src/agent/install/install_agent.cs
//
// Installs the agent CLI named by AGENT with that agent's installer strategy. Called by the composite action
// .github/actions/awf before the run step. Environment:
//   AGENT          which agent to install: `claude` (default) or `codex`
//   MCP_PACKAGES   optional, comma-separated npm packages of the MCP servers the run starts, each pinned to an exact
//                  version (`name@1.2.3`). They are installed here because the firewall keeps the agent off the registry.
//
// Layout (dependencies point inward; this file is the composition root):
//   core/        AgentInstaller: what one agent's install is. No agent-specific code.
//   installers/  InstallerRegistry: the only place the agents are listed.
//   install_agent.cs: the runner. It resolves an installer by AGENT and runs its command.

using System.Diagnostics;
using System.Text.RegularExpressions;

// An npm package pinned to an exact version: `name@1.2.3` or `@scope/name@1.2.3`.
var pinnedPackage = new Regex(@"\A(@[a-z0-9][a-z0-9._-]*/)?[a-z0-9][a-z0-9._-]*@[0-9]+\.[0-9]+\.[0-9]+\z");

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

int Run(string agentName, string mcpPackagesText)
{
    var installer = InstallerRegistry.Resolve(agentName);
    // The input value is never echoed: a newline in it could inject workflow commands.
    if (installer is null) return Fail($"agent must be one of: {string.Join(", ", InstallerRegistry.Names)}");

    var npm = Which("npm");
    if (npm is null) return Fail("npm must be installed");

    var mcpPackages = mcpPackagesText.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    // The value is never echoed: a newline in it could inject workflow commands.
    if (mcpPackages.Any(package => !pinnedPackage.IsMatch(package))) return Fail("bad mcp-packages");

    var exitCode = RunCommand(installer.Argv(npm));
    if (exitCode != 0)
    {
        return Fail($"npm install of {installer.Package} failed with exit code {exitCode}");
    }

    if (Which(installer.Binary) is null)
    {
        return Fail($"{installer.Binary} is not on PATH after installing {installer.Package}");
    }

    Console.WriteLine($"installed {installer.Package}");

    if (mcpPackages.Length > 0)
    {
        exitCode = RunCommand([npm, "install", "-g", .. mcpPackages]);
        if (exitCode != 0) return Fail($"npm install of the MCP servers failed with exit code {exitCode}");
        Console.WriteLine($"installed {string.Join(", ", mcpPackages)}");
    }
    return 0;
}

int RunCommand(List<string> argv)
{
    var startInfo = new ProcessStartInfo(argv[0]) { UseShellExecute = false };
    foreach (var argument in argv.Skip(1))
    {
        startInfo.ArgumentList.Add(argument);
    }

    using var proc = Process.Start(startInfo)!;
    proc.WaitForExit();
    return proc.ExitCode;
}

return Run(Environment.GetEnvironmentVariable("AGENT") ?? "", Environment.GetEnvironmentVariable("MCP_PACKAGES") ?? "");
