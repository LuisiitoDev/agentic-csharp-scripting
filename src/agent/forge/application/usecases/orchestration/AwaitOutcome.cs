// The result of one wait: how it ended, and the completed run when it completed.
sealed record AwaitOutcome(WaitStatus Status, RunOutcome? Run);
