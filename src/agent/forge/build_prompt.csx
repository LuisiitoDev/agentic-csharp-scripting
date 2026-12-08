#!/usr/bin/env dotnet-script
// Port of .github/forge/claude/build_prompt.py. Host: dotnet-script. Run: dotnet script src/agent/forge/build_prompt.csx <planner|developer|qa>
// Env: TARGET, ISSUE, THREAD, PR, REF, ENGINE_DIR (default: engine). Prints the prompt to stdout.

#load "layers.csx"

var workspace = new FileWorkspace();
return BuildPromptUseCase.Execute(Args, workspace.EnvironmentVariables(), workspace);
