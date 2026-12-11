#!/usr/bin/env -S dotnet --
#:include domain/**/*.cs
#:include application/**/*.cs
#:include infrastructure/**/*.cs
#:property PublishAot=false
#:package Octokit@14.0.0
#:property Nullable=enable
// Port of .github/forge/claude/configure_agent.py. Host: .NET 10 file-based app. Run: dotnet run --file src/agent/forge/configure_agent.cs -- <planner|developer|qa>
// Writes tools, domains, turns and writer to $GITHUB_OUTPUT when set, and always prints them. FORGE_PROVIDER picks the runtime (claude by default, or codex).

var workspace = new FileWorkspace();
var env = workspace.EnvironmentVariables();
var provider = Providers.NameFrom(env);
var runtime = Providers.RuntimeFor(provider);
if (runtime is null)
{
    workspace.WriteOut(Providers.UnknownMessage(provider));
    return 1;
}
return ConfigureAgentUseCase.Execute(args, env, workspace, runtime);
