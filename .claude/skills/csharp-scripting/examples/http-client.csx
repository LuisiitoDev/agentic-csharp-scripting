#!/usr/bin/env dotnet-script
// Host compatibility: dotnet-script (.NET 8/9/10+).
// Note: In bare csi.exe (.NET Framework), add `#r "System.Net.Http"` at the top.
// Prerequisites: Outbound HTTPS access to the target URL.
// Run: dotnet script examples/http-client.csx -- https://httpbin.org/json

using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

string url = Args.Count > 0 ? Args[0] : "https://httpbin.org/get";

if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) ||
    (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
{
    Console.Error.WriteLine($"Invalid HTTP/HTTPS URL: {url}");
    return 2;
}

// Note: In .csx scripts, top-level variables are fields on the synthesized submission class,
// so `using var` declarations are invalid at top level; use explicit `using (...)` blocks.
using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15)))
using (var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) })
{
    Console.CancelKeyPress += (_, e) =>
    {
        e.Cancel = true;
        cts.Cancel();
    };

    http.DefaultRequestHeaders.UserAgent.ParseAdd("csharp-scripting-example/1.0");

    try
    {
        using (HttpResponseMessage response = await http.GetAsync(uri, cts.Token))
        {
            Console.Error.WriteLine($"HTTP {(int)response.StatusCode} {response.ReasonPhrase}");
            response.EnsureSuccessStatusCode();

            string body = await response.Content.ReadAsStringAsync(cts.Token);
            Console.WriteLine(body);
            return 0;
        }
    }
    catch (OperationCanceledException)
    {
        Console.Error.WriteLine("Request timed out or was cancelled.");
        return 1;
    }
    catch (HttpRequestException ex)
    {
        Console.Error.WriteLine($"HTTP error: {ex.Message}");
        return 1;
    }
}
