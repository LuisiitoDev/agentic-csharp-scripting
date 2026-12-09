#!/usr/bin/env -S dotnet --
#:include domain/**/*.cs
#:include application/**/*.cs
#:include infrastructure/**/*.cs
#:property PublishAot=false
#:property Nullable=disable
// Port of .github/forge/claude/fetch_request.py. Host: .NET 10 file-based app. Run: dotnet run --file src/agent/forge/fetch_request.cs -- [out-dir]
// Env: TARGET (owner/name), ISSUE, PR (optional), FORGE_BOT_LOGIN; GH_TOKEN is read by gh (read-only token).
// Composition root: wires the adapters into the use case and maps its failures to the original exit codes and messages.

using System;
using System.IO;

var workspace = new FileWorkspace();
var host = new GitHubCliHost(new ProcessRunner());
var outDirectory = args.Length > 0 ? args[0] : "request";
try
{
    return new FetchRequest(host, workspace).Execute(outDirectory, workspace.EnvironmentVariables());
}
catch (Exception e) when (e is ForgeError || e is MissingVariable)
{
    workspace.WriteError($"::error::{e.Message}\n");
    return 1;
}
