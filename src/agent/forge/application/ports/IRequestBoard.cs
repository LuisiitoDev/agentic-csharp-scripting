// The request issue as the orchestrator uses it: its labels, its notes and the events that show who added a label.
// Labels and notes are the only state the orchestrator keeps.
interface IRequestBoard
{
    Task<IReadOnlyList<string>> LabelsAsync(IssueRef subject, CancellationToken ct);

    Task AddLabelAsync(IssueRef subject, string label, CancellationToken ct);

    // Removing a label that is not there is not an error.
    Task RemoveLabelAsync(IssueRef subject, string label, CancellationToken ct);

    // Creates the labels the repository does not have yet.
    Task EnsureLabelsAsync(string repository, IEnumerable<string> names, CancellationToken ct);

    Task PostNoteAsync(IssueRef subject, string text, CancellationToken ct);

    // The login that last added `label` to the issue, according to the issue's events; null when none is recorded.
    Task<string?> LastLabelerAsync(IssueRef subject, string label, CancellationToken ct);

    // The login of the person who opened the issue, or "" when it cannot be read.
    Task<string> RequesterAsync(IssueRef subject, CancellationToken ct);
}
