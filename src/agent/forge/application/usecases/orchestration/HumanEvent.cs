// A label a person added to the request issue. The intake sends it; the orchestrator still checks it on the issue.
sealed record HumanEvent(string Label, string Sender);
