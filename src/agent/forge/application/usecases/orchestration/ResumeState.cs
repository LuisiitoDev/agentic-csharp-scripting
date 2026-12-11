// A wait that an earlier orchestrator run handed off because its token was about to expire (ADR-0028). It only waits for
// the agent run; it cannot start or approve anything. Stages and Waited carry what that run already spent.
sealed record ResumeState(string Role, string Since, long Stages, long Waited);
