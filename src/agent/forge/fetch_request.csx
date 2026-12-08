#!/usr/bin/env dotnet-script
// Port of .github/forge/claude/fetch_request.py. Host: dotnet-script. Run: dotnet script src/agent/forge/fetch_request.csx [out-dir]
// Env: TARGET (owner/name), ISSUE, PR (optional), FORGE_BOT_LOGIN; GH_TOKEN is read by gh (read-only token).
// Composition root: wires the adapters into the use case and maps its failures to the original exit codes and messages.

#load "layers.csx"

using System;
using System.IO;

var workspace = new FileWorkspace();
var host = new GitHubCliHost(new ProcessRunner());
var outDirectory = Args.Count > 0 ? Args[0] : "request";
try
{
    return new FetchRequest(host, workspace).Execute(outDirectory, workspace.EnvironmentVariables());
}
catch (Exception e) when (e is ForgeError || e is MissingVariable)
{
    workspace.WriteError($"::error::{e.Message}\n");
    return 1;
}
