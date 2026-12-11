// The approval rules that decide without reading the host: which labels are human triggers, who may approve, and whether a
// plan has a scope (ADR-0011, ADR-0012, ADR-0030).

static class ApprovalRules
{
    public static bool IsHumanLabel(string label) => RequestLabels.Human.Contains(label);

    // Two people per change: whoever opened the request may not approve its plan, unless the engine allows it.
    public static bool IsSelfApproval(string requester, string sender) =>
        requester.Equals(sender, StringComparison.OrdinalIgnoreCase);

    // A sensitive path needs an approver with one of these roles on the target.
    public static bool CanApproveSensitive(string role) => role is "admin" or "maintain";

    // The Coder's whole scope is the plan's declared paths: a plan with none cannot be implemented.
    public static bool HasScope(IEnumerable<string> declared) => declared.Any(path => path.Trim() != "");
}
