#!/usr/bin/env -S dotnet --
#:include domain/**/*.cs
#:include application/**/*.cs
#:include infrastructure/**/*.cs
#:property PublishAot=false
#:package Octokit@14.0.0
#:property Nullable=enable
// Host: .NET 10 file-based app. Run: dotnet run --file src/agent/forge/memory_seal.cs -- seal <plain> <sealed> | open <sealed> <plain>
// Encrypts the agents' memory for the Actions cache, and decrypts it after restore. Needs TARGET and FORGE_MEMORY_KEY.
// Runs outside the firewall, in its own workflow step: the key never reaches the agent.

var workspace = new FileWorkspace();
return SealMemoryUseCase.Execute(args, workspace.EnvironmentVariables(), workspace);
