// A workflow run as the orchestrator reads it: its status ("completed" when done), its conclusion ("" until it is
// completed) and when it started, in RunTiming's format ("" when unknown).
sealed record RunState(string Status, string Conclusion, string StartedAt);
