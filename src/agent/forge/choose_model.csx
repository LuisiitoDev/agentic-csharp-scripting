#!/usr/bin/env dotnet-script
// Port of .github/forge/claude/choose_model.py. Host: dotnet-script. Run: dotnet script src/agent/forge/choose_model.csx <results.md>
// AGENT, PR, FORGE_SENSITIVE_PATHS, FORGE_MODEL_<ROLE> come from the environment. A pin names a tier: small, medium or large. Writes model= and level= to
// $GITHUB_OUTPUT when set, and prints them.

#load "layers.csx"

var workspace = new FileWorkspace();
return ChooseModelUseCase.Execute(Args, workspace.EnvironmentVariables(), workspace, new ClaudeModelCatalog());
