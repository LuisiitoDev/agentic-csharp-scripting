// A finished agent run: its role, its conclusion (success, failure, ... or "") and when it started, in RunTiming's format.
sealed record RunOutcome(string Role, string Conclusion, string StartedAt);
