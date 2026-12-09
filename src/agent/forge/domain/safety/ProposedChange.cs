// The changes an agent proposes, as validation sees them: its role, the issue, the paths it changed, and the paths its plan
// allows (a newline list).
sealed record ProposedChange(string Agent, string Issue, IEnumerable<string> Paths, string Allowed);
