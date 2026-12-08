#!/usr/bin/env dotnet-script
// Host compatibility: dotnet-script (.NET 8/9/10+).
// Prerequisites: None (self-contained sample payload; uses built-in System.Text.Json).
// Run: dotnet script examples/json-processing.csx

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

public record DeploymentEvent(string Service, string Environment, int DurationMs, bool Succeeded);

string rawJson = """
[
  { "Service": "auth-api", "Environment": "prod", "DurationMs": 1420, "Succeeded": true },
  { "Service": "billing-worker", "Environment": "prod", "DurationMs": 8150, "Succeeded": false },
  { "Service": "search-api", "Environment": "staging", "DurationMs": 620, "Succeeded": true },
  { "Service": "orders-api", "Environment": "prod", "DurationMs": 2310, "Succeeded": true }
]
""";

var jsonOptions = new JsonSerializerOptions
{
    PropertyNameCaseInsensitive = true,
    WriteIndented = true
};

List<DeploymentEvent>? events = JsonSerializer.Deserialize<List<DeploymentEvent>>(rawJson, jsonOptions);
if (events is null)
{
    Console.Error.WriteLine("Failed to deserialize deployment events.");
    return 1;
}

var prodSummary = new
{
    TotalProd = events.Count(e => e.Environment == "prod"),
    FailedProdServices = events
        .Where(e => e.Environment == "prod" && !e.Succeeded)
        .Select(e => e.Service)
        .ToArray(),
    AvgProdDurationMs = Math.Round(
        events.Where(e => e.Environment == "prod").Average(e => e.DurationMs),
        1)
};

Console.WriteLine(JsonSerializer.Serialize(prodSummary, jsonOptions));
return 0;
