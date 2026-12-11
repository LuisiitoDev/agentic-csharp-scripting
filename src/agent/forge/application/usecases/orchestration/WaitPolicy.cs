// How the orchestrator waits for the agent run it dispatched (ADR-0018). Disabled, it dispatches and stops.
sealed record WaitPolicy(bool Enabled, TimeSpan Interval, int FindTries, TimeSpan MaxWait);
