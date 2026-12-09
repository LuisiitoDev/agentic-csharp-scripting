// A draft change proposal to open: the branch it merges into, the branch it comes from, its title and its body.
sealed record DraftChangeProposal(string BaseBranch, string Branch, string Title, string Body);
