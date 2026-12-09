#!/usr/bin/env -S dotnet --
#:include domain/**/*.cs
#:include application/**/*.cs
#:include infrastructure/**/*.cs
#:property PublishAot=false
#:property Nullable=disable
// Port of .github/forge/claude/configure_agent.py. Host: .NET 10 file-based app. Run: dotnet run --file src/agent/forge/configure_agent.cs -- <planner|developer|qa>
// Writes tools, domains, turns and writer to $GITHUB_OUTPUT when set, and always prints them.

var workspace = new FileWorkspace();
return ConfigureAgentUseCase.Execute(args, workspace.EnvironmentVariables(), workspace, new ClaudeAgentRuntime());
