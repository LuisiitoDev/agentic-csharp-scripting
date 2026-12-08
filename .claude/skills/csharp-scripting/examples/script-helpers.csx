// Shared helper script intended to be loaded via `#load "script-helpers.csx"`.
// Note: `using` statements here are scoped ONLY to this file and do NOT leak to callers.

using System;
using System.Collections.Generic;
using System.Linq;

public static class ScriptLog
{
    public static void Info(string message) =>
        Console.Error.WriteLine($"[{DateTimeOffset.UtcNow:HH:mm:ss} INF] {message}");
}

public static IReadOnlyList<string> NormalizeTags(IEnumerable<string> rawTags) =>
    rawTags
        .Where(t => !string.IsNullOrWhiteSpace(t))
        .Select(t => t.Trim().ToLowerInvariant())
        .Distinct(StringComparer.Ordinal)
        .OrderBy(t => t, StringComparer.Ordinal)
        .ToArray();
