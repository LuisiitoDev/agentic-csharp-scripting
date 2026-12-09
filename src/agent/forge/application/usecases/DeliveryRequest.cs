// The request a delivery works on: the issue, the plan pull request, and the engine's bot, whose results are the only
// trusted ones.
sealed record DeliveryRequest(IssueRef Subject, PlanRef Plan, string Bot);
