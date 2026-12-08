// Shared by the backends: reads the JSON objects that agent CLIs print one per line on stdout.
// A static class, because methods in a class declared in a .csx cannot call top-level script functions.

using System.Text.Json;
using System.Text.Json.Nodes;

static class OutputParsing
{
    public static string AsString(JsonNode node) => node is JsonValue value && value.TryGetValue(out string text) ? text : null;

    public static JsonObject ParseObject(string line)
    {
        try
        {
            return JsonNode.Parse(line) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
