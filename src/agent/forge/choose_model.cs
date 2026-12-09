#!/usr/bin/env -S dotnet --
#:include domain/**/*.cs
#:include application/**/*.cs
#:include infrastructure/**/*.cs
#:property PublishAot=false
#:property Nullable=disable
// Port of .github/forge/claude/choose_model.py. Host: .NET 10 file-based app. Run: dotnet run --file src/agent/forge/choose_model.cs -- <results.md>
// AGENT, PR, FORGE_SENSITIVE_PATHS, FORGE_MODEL_<ROLE> come from the environment. A pin names a tier: small, medium or large. Writes model= and level= to
// $GITHUB_OUTPUT when set, and prints them.

var workspace = new FileWorkspace();
return ChooseModelUseCase.Execute(args, workspace.EnvironmentVariables(), workspace, new ClaudeModelCatalog());
