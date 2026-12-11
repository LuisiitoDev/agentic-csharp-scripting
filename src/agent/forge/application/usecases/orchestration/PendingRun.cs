// An agent run the orchestrator dispatched and has not yet followed: its role and the time it was dispatched.
sealed record PendingRun(string Role, string Since);
