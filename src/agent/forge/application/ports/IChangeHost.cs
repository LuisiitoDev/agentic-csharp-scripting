// The host that keeps issues, change proposals (pull requests, on GitHub) and their comments.
interface IChangeHost
{
    // An issue as the request files store it, with its comments.
    Task<Snapshot> IssueAsync(string repository, string number, CancellationToken ct);

    // A change proposal as the request files store it, with its comments.
    Task<Snapshot> ChangeProposalAsync(string repository, string number, CancellationToken ct);

    Task<ProposalHead> HeadOfAsync(string repository, string number, CancellationToken ct);

    // The paths a change proposal changes, across all pages.
    Task<IReadOnlyList<string>> ChangedFilesAsync(string repository, string number, CancellationToken ct);

    // The comments of an issue or a change proposal, across all pages.
    Task<IReadOnlyList<Comment>> CommentsAsync(string repository, string number, CancellationToken ct);

    // The branch that changes are merged into by default.
    Task<string> DefaultBranchAsync(string repository, CancellationToken ct);

    // The number of the open change proposal whose head is `branch`, or null when there is none.
    Task<string?> OpenChangeProposalNumberAsync(string repository, string branch, CancellationToken ct);

    // The title of an issue, without line breaks.
    Task<string> IssueTitleAsync(string repository, string number, CancellationToken ct);

    Task CreateDraftChangeProposalAsync(string repository, DraftChangeProposal proposal, CancellationToken ct);

    // A comment on the issue or change proposal `number`, with the text of the file `bodyFile`.
    Task PostCommentAsync(string repository, string number, string bodyFile, CancellationToken ct);
}
