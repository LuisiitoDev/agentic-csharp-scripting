// The labels of a request. A person adds a trigger label (ADR-0029); the orchestrator adds and removes the state labels,
// and exactly one state label is on a request at a time. Agents never name labels.

static class RequestLabels
{
    public const string Forge = "forge";
    public const string ReadyForDev = "ready-for-dev";
    public const string Clarified = "clarified";
    public const string Retry = "retry";

    public const string NeedsClarification = "needs-clarification";
    public const string Planning = "planning";
    public const string SpecReview = "spec-review";
    public const string NeedsReview = "needs-review";
    public const string Blocked = "blocked";

    // The labels a person may add. Any other label is ignored.
    public static readonly string[] Human = [Forge, ReadyForDev, Clarified, Retry];

    public static readonly string[] State = [NeedsClarification, Planning, SpecReview, NeedsReview, Blocked];
}
