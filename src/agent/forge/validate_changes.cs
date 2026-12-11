#!/usr/bin/env -S dotnet --
#:include domain/**/*.cs
#:include application/**/*.cs
#:include infrastructure/**/*.cs
#:property PublishAot=false
#:package Octokit@14.0.0
#:property Nullable=enable
// Port of .github/forge/claude/validate_changes.py. Host: .NET 10 file-based app. Run: dotnet run --file src/agent/forge/validate_changes.cs -- <agent> <issue> <patch>
// The changed paths come on stdin, one per line. ALLOWED (developer only): newline-separated paths of the approved plan.
// Exit 0 and no output when the change is acceptable; otherwise one reason per line on stdout and exit 1.

var workspace = new FileWorkspace();
return ValidateChangesUseCase.Execute(args, workspace.EnvironmentVariables(), workspace);
