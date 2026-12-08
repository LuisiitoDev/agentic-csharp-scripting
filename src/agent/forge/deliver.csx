#!/usr/bin/env dotnet-script
// Port of .github/forge/claude/deliver.py. Host: dotnet-script. Run from the workspace: dotnet script src/agent/forge/deliver.csx
// Env: AGENT TARGET ISSUE THREAD PR REF   what to deliver and where
//      GH_TOKEN                           write token, also used by the git checkout in target/
//      FORGE_BOT_LOGIN                    the App's bot: only its Planner result is the approved plan (Developer)
//      ART                                dir with result.md, changes.patch, names.txt (default: artifacts)
// Composition root: reads the agent-result contract from schemas/ beside this file, wires the adapters into the use case.

#load "layers.csx"

using System;
using System.IO;
using System.Runtime.CompilerServices;

// The directory of this script file, as the caller's file path reports it.
static string ScriptDirectory([CallerFilePath] string path = "") => Path.GetDirectoryName(path);

var workspace = new FileWorkspace();
var processes = new ProcessRunner();
try
{
    var schemaPath = Path.Combine(ScriptDirectory(), "schemas", "agent-result.v1.schema.json");
    var agentResult = new Contract(Contracts.AgentResultId, workspace.ReadText(schemaPath));
    new Deliver(new GitHubCliHost(processes), new GitCliRepository(processes), workspace, agentResult).Execute(workspace.EnvironmentVariables());
    return 0;
}
catch (Exception e) when (e is Refused || e is ForgeError || e is MissingVariable || e is IOException || e is UnauthorizedAccessException)
{
    // The original printed these to stdout, not stderr.
    workspace.WriteOut($"::error::{e.Message}\n");
    return 1;
}
