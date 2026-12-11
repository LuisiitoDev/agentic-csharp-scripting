#!/usr/bin/env -S dotnet --
#:include domain/**/*.cs
#:include application/**/*.cs
#:include infrastructure/**/*.cs
#:property PublishAot=false
#:package Octokit@14.0.0
#:property Nullable=enable
// Port of .github/forge/claude/deliver.py. Host: .NET 10 file-based app. Run from the workspace: dotnet run --file src/agent/forge/deliver.cs
// Env: AGENT TARGET ISSUE THREAD PR REF   what to deliver and where
//      GH_TOKEN                           write token, also used by the git checkout in target/
//      FORGE_BOT_LOGIN                    the login the write token posts as: only its Planner result is the approved plan (Developer)
//      FORGE_BOT_ID                       that bot's numeric id: with the login it makes the address the engine commits as
//      ART                                dir with result.md, changes.patch, names.txt (default: artifacts)
// Composition root: reads the agent-result contract from schemas/ beside this file, wires the adapters into the use case.
// The path comes from [CallerFilePath]. The glob #:include lines above turn off file-based build caching (Learn page), so
// the path compiled in is this file's current location. A cached build could keep a stale path after a move. Adding
// an explicit #:include would not turn caching off; if the schema must be copied, the copy needs a different mechanism.

using System.Runtime.CompilerServices;

// The directory of this script file, as the caller's file path reports it.
static string ScriptDirectory([CallerFilePath] string path = "") =>
    Path.GetDirectoryName(path) ?? throw new InvalidOperationException("the script has no directory");

var workspace = new FileWorkspace();
var processes = new ProcessRunner();
try
{
    var env = workspace.EnvironmentVariables();
    var schemaPath = Path.Combine(ScriptDirectory(), "schemas", "agent-result.v1.schema.json");
    var agentResult = new Contract(Contracts.AgentResultId, workspace.ReadText(schemaPath));
    await new Deliver(GitHubHost.FromEnvironment(env), new GitCliRepository(processes), workspace, agentResult)
        .ExecuteAsync(env, CancellationToken.None);
    return 0;
}
catch (Exception e) when (e is Refused or ForgeError or MissingVariable or IOException or UnauthorizedAccessException or UriFormatException)
{
    // The original printed these to stdout, not stderr.
    workspace.WriteOut($"::error::{e.Message}\n");
    return 1;
}
