// The issue a request is about: its repository (Target) and its number.
sealed record IssueRef(string Target, string Issue);
