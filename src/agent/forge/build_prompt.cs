#!/usr/bin/env -S dotnet --
#:include domain/**/*.cs
#:include application/**/*.cs
#:include infrastructure/**/*.cs
#:property PublishAot=false
#:package Octokit@14.0.0
#:property Nullable=enable
// Port of .github/forge/claude/build_prompt.py. Host: .NET 10 file-based app. Run: dotnet run --file src/agent/forge/build_prompt.cs -- <planner|developer|qa>
// Env: TARGET, ISSUE, THREAD, PR, REF, ENGINE_DIR (default: engine). Prints the prompt to stdout.

var workspace = new FileWorkspace();
return BuildPromptUseCase.Execute(args, workspace.EnvironmentVariables(), workspace);
