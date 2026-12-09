// What the router reads for one decision: the pinned tier (FORGE_MODEL_<ROLE>, "" when unset), the results so far, the
// pull request number ("" when there is none), and the paths that count as sensitive (FORGE_SENSITIVE_PATHS).
sealed record RoutingInput(string Pinned, string Results, string Pr, string SensitivePaths);
