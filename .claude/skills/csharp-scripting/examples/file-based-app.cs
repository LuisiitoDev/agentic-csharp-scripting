#!/usr/bin/env dotnet
// Host compatibility: .NET 10+ SDK (compiled file-based app, NOT a .csx script).
// Uses `JsonSerializerContext` source generation so `dotnet publish examples/file-based-app.cs`
// works out of the box with .NET 10's default `PublishAot=true`.
// Run:
//   dotnet run examples/file-based-app.cs -- examples
//   chmod +x examples/file-based-app.cs && ./examples/file-based-app.cs examples

#:property Nullable=enable
#:property ImplicitUsings=enable

using System.Text.Json;
using System.Text.Json.Serialization;

string targetDir = args.Length > 0 ? args[0] : Directory.GetCurrentDirectory();

if (!Directory.Exists(targetDir))
{
    Console.Error.WriteLine($"Directory not found: {targetDir}");
    return 2;
}

var entries = Directory.EnumerateFiles(targetDir, "*", SearchOption.TopDirectoryOnly)
    .Select(path => new FileInfo(path))
    .OrderByDescending(fi => fi.Length)
    .Select(fi => new FileSummary(fi.Name, fi.Extension, fi.Length))
    .ToList();

var report = new DirectoryReport(
    Path.GetFullPath(targetDir),
    entries.Count,
    entries.Sum(e => e.Bytes),
    entries);

Console.WriteLine(JsonSerializer.Serialize(report, AppJsonContext.Default.DirectoryReport));
return 0;

public record FileSummary(string Name, string Extension, long Bytes);

public record DirectoryReport(string Directory, int FileCount, long TotalBytes, List<FileSummary> Files);

[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(DirectoryReport))]
internal partial class AppJsonContext : JsonSerializerContext;
