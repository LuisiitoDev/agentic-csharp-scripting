#!/usr/bin/env dotnet-script
// Port of .github/forge/claude/configure_agent.py. Host: dotnet-script. Run: dotnet script src/agent/forge/configure_agent.csx <planner|developer|qa>
// Writes tools, domains, turns and writer to $GITHUB_OUTPUT when set, and always prints them.

#load "layers.csx"

var workspace = new FileWorkspace();
return ConfigureAgentUseCase.Execute(Args, workspace.EnvironmentVariables(), workspace, new ClaudeAgentRuntime());
