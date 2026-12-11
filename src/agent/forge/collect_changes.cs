#!/usr/bin/env -S dotnet --
#:include domain/**/*.cs
#:include application/**/*.cs
#:include infrastructure/**/*.cs
#:property PublishAot=false
#:package Octokit@14.0.0
#:property Nullable=enable
// Port of .github/forge/claude/collect_changes.py. Host: .NET 10 file-based app. Run: dotnet run --file src/agent/forge/collect_changes.cs -- <base-dir> <work-dir> <patch-out> <names-out>
// The patch applies with `git apply -p2` (its paths are a/a/<path> and b/b/<path>). names-out lists the changed paths.

if (args.Length != 4)
{
    new FileWorkspace().WriteError("usage: collect_changes.py <base-dir> <work-dir> <patch-out> <names-out>\n");
    return 2;
}

var workspace = new FileWorkspace();
var absolute = args.Select(workspace.AbsolutePath).ToArray();
new CollectChanges(new GitCliRepository(new ProcessRunner()), workspace).Execute(absolute[0], absolute[1], absolute[2], absolute[3]);
return 0;
