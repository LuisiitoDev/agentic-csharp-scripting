#!/usr/bin/env dotnet-script
// Port of .github/forge/claude/validate_changes.py. Host: dotnet-script. Run: dotnet script src/agent/forge/validate_changes.csx <agent> <issue> <patch>
// The changed paths come on stdin, one per line. ALLOWED (developer only): newline-separated paths of the approved plan.
// Exit 0 and no output when the change is acceptable; otherwise one reason per line on stdout and exit 1.

#load "layers.csx"

var workspace = new FileWorkspace();
return ValidateChangesUseCase.Execute(Args, workspace.EnvironmentVariables(), workspace);
