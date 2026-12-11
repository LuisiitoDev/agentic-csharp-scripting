// The agent workflows of this engine: starting one, and following the run it started (ADR-0018).
interface IAgentRuns
{
    // Starts the workflow file on the engine's ref with the given inputs.
    Task DispatchAsync(string workflowFile, IReadOnlyDictionary<string, string> inputs, CancellationToken ct);

    // The id of the newest run of the workflow, created at or after `createdAfter`, whose title is `title`; null when none.
    Task<long?> FindRunAsync(string workflowFile, string title, DateTime createdAfter, CancellationToken ct);

    Task<RunState> RunStateAsync(long runId, CancellationToken ct);
}
