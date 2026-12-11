using System.Text.Json.Nodes;

// The outcome of one agent run, as the runner needs it. Knows nothing about any agent CLI.
class RunOutcome
{
    public bool Found;                      // false: the agent produced no result at all
    public bool IsError;
    public string Text = "";
    public JsonObject Summary = new();
    public JsonObject? Usage;               // what the run spent (turns, tokens, cost), when the agent CLI reports it
}
