// The request a prompt is built for: its issue, the result thread it lives in, and the plan pull request.
sealed record PromptRequest(IssueRef Subject, string Thread, PlanRef Plan);
