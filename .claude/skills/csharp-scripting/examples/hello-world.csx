#!/usr/bin/env dotnet-script
// Host compatibility: dotnet-script (.NET 8/9/10+) or csi.exe (omit shebang if using csi.exe).
// Run: dotnet script examples/hello-world.csx -- "C# Scripting"
// Expected output:
//   Hello, C# Scripting!
//   Runtime: .NET ... | OS: ...

using System;

string target = Args.Count > 0 ? Args[0] : "World";

Console.WriteLine($"Hello, {target}!");
Console.WriteLine($"Runtime: {System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription} | OS: {Environment.OSVersion}");

return 0;
