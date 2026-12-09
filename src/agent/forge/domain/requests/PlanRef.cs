// The plan pull request of a request: its number and its branch, both "" when there is none.
sealed record PlanRef(string Pr, string Reference);
