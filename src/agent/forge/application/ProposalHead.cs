using System.Collections.Generic;

// The branch a change proposal asks to merge, its title, whether it is open, and whether it comes from this repository
// (a proposal from another repository does not).
sealed record ProposalHead(string Branch, string Title, bool IsOpen, bool IsFromThisRepository);
