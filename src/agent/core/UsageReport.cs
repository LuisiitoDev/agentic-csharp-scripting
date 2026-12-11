using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;

// Turns a run's usage record (RunOutcome.Usage) into a short Markdown table for the job's step summary, so the tokens
// a run spent show on its page without opening a log. Reads only numbers; a field that is missing shows as "-".
static class UsageReport
{
    public static string Markdown(string agent, JsonObject usage)
    {
        var tokens = usage["usage"] as JsonObject;
        var text = new StringBuilder();
        text.AppendLine($"### {agent} usage");
        text.AppendLine();
        text.AppendLine("| Turns | Input | Output | Cache write | Cache read | Est. cost (USD) |");
        text.AppendLine("|---|---|---|---|---|---|");
        text.AppendLine($"| {Number(usage["num_turns"])} | {Number(tokens?["input_tokens"])} "
            + $"| {Number(tokens?["output_tokens"])} | {Number(tokens?["cache_creation_input_tokens"])} "
            + $"| {Number(tokens?["cache_read_input_tokens"])} | {Cost(usage["total_cost_usd"])} |");
        return text.ToString();
    }

    private static string Number(JsonNode? node) => Format(node, "#,0");

    private static string Cost(JsonNode? node) => Format(node, "0.0000");

    // A JSON number in the given format, or "-" for anything else (a string is not read as a number).
    private static string Format(JsonNode? node, string format) =>
        node is JsonValue value && value.GetValueKind() == System.Text.Json.JsonValueKind.Number
            && double.TryParse(value.ToJsonString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
            ? number.ToString(format, CultureInfo.InvariantCulture)
            : "-";
}
