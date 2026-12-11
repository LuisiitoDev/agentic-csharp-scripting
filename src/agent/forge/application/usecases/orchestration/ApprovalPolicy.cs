// The approval policy, from engine configuration and never from the target (ADR-0012). SensitivePaths is a list of path
// prefixes, comma or newline separated; "" turns the sensitive-path rule off.
sealed record ApprovalPolicy(bool AllowSelfApproval, string SensitivePaths);
