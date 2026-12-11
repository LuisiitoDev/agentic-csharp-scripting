#!/usr/bin/env -S dotnet --
#:include domain/**/*.cs
#:include application/**/*.cs
#:include infrastructure/**/*.cs
#:property PublishAot=false
#:package Octokit@14.0.0
#:property Nullable=enable
// Port of .github/forge/claude/choose_model.py. Host: .NET 10 file-based app. Run: dotnet run --file src/agent/forge/choose_model.cs -- <results.md>
// AGENT, PR, FORGE_SENSITIVE_PATHS, FORGE_MODEL_<ROLE>, FORGE_EFFORT_<ROLE> come from the environment. A model pin names a tier: small, medium or
// large; an effort pin a level: low, medium, high, xhigh or max. Writes level=, model= and effort= to $GITHUB_OUTPUT when set, and prints them. FORGE_PROVIDER picks the model catalog (claude by default, or codex).

var workspace = new FileWorkspace();
var env = workspace.EnvironmentVariables();
var provider = Providers.NameFrom(env);
var catalog = Providers.CatalogFor(provider);
if (catalog is null)
{
    workspace.WriteOut(Providers.UnknownMessage(provider));
    return 1;
}
return ChooseModelUseCase.Execute(args, env, workspace, catalog);
