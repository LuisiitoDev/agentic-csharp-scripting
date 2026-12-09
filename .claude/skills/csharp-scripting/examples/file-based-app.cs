#!/usr/bin/env -S dotnet --
// Host compatibility: .NET 10+ SDK (compiled file-based app, NOT a .csx script).
// Run:
//   dotnet run --file examples/file-based-app.cs -- examples
//   chmod +x examples/file-based-app.cs && ./examples/file-based-app.cs examples
//
// `PublishAot=false` keeps `dotnet run` quiet. With the default (true), the run restores the ILCompiler package and
// prints NU1903 warnings to STDOUT, which would corrupt this program's JSON. Delete that line to publish with Native AOT:
// the JsonSerializerContext below is source-generated, so the serializer does not depend on reflection.

#:property Nullable=enable
#:property ImplicitUsings=enable
#:property PublishAot=false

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
