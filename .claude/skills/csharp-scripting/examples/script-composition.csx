#!/usr/bin/env dotnet-script
// Host compatibility: dotnet-script (.NET 8/9/10+), csi.exe, or CSharpScript with SourceFileResolver.
// Demonstrates `#load` composition, execution order, and per-file `using` scoping.
// Run: dotnet script examples/script-composition.csx -- "Api, dotnet , API, scripting"

#load "script-helpers.csx"

using System;
using System.Collections.Generic;

string input = Args.Count > 0 ? Args[0] : "Roslyn, csharp, Scripting, roslyn, dotnet";
ScriptLog.Info($"Parsing tags from: {input}");

IReadOnlyList<string> tags = NormalizeTags(input.Split(','));
Console.WriteLine(string.Join(", ", tags));

return 0;
