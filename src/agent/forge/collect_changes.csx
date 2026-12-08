#!/usr/bin/env dotnet-script
// Port of .github/forge/claude/collect_changes.py. Host: dotnet-script. Run: dotnet script src/agent/forge/collect_changes.csx <base-dir> <work-dir> <patch-out> <names-out>
// The patch applies with `git apply -p2` (its paths are a/a/<path> and b/b/<path>). names-out lists the changed paths.

#load "layers.csx"

if (Args.Count != 4)
{
    new FileWorkspace().WriteError("usage: collect_changes.py <base-dir> <work-dir> <patch-out> <names-out>\n");
    return 2;
}

var workspace = new FileWorkspace();
var absolute = Args.Select(workspace.AbsolutePath).ToArray();
new CollectChanges(new GitCliRepository(new ProcessRunner()), workspace).Execute(absolute[0], absolute[1], absolute[2], absolute[3]);
return 0;
