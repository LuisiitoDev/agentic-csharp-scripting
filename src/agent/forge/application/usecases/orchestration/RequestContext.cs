// The request an orchestration works on: its issue, the engine's bot whose results are the only trusted ones, the link to
// this orchestrator run for the notes it posts, and the approval policy.
sealed record RequestContext(IssueRef Subject, string Bot, string RunUrl, ApprovalPolicy Policy);
