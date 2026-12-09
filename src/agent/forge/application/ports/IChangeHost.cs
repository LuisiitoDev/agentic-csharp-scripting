// The host that keeps issues, change proposals (pull requests, on GitHub) and their comments.
interface IChangeHost
{
    // An issue as the request files store it, with its comments.
    Snapshot Issue(string repository, string number);

    // A change proposal as the request files store it, with its comments.
    Snapshot ChangeProposal(string repository, string number);

    ProposalHead HeadOf(string repository, string number);

    // The comments of an issue or a change proposal, across all pages.
    IReadOnlyList<Comment> Comments(string repository, string number);

    // The branch that changes are merged into by default.
    string DefaultBranch(string repository);

    // The number of the open change proposal whose head is `branch`, or null when there is none.
    string OpenChangeProposalNumber(string repository, string branch);

    // The title of an issue, without line breaks.
    string IssueTitle(string repository, string number);

    void CreateDraftChangeProposal(string repository, string baseBranch, string branch, string title, string body);

    // A comment on the issue or change proposal `number`, with the text of the file `bodyFile`.
    void PostComment(string repository, string number, string bodyFile);
}

// A comment on an issue or a change proposal.
sealed record Comment(string AuthorLogin, string Body, string CreatedAt, JObject Raw);

// An issue or a change proposal as the request files store it: its document, and its comments.
sealed record Snapshot(JObject Document, IReadOnlyList<Comment> Comments);

// The branch a change proposal asks to merge, its title, whether it is open, and whether it comes from this repository
// (a proposal from another repository does not).
sealed record ProposalHead(string Branch, string Title, bool IsOpen, bool IsFromThisRepository);
