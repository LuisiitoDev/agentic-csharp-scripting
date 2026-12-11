// The limits of one orchestration: the seconds after which the wait is handed to a new run (ADR-0028), and how many agent
// runs one request may go through (ADR-0018).
sealed record WaitBudget(long TokenSeconds, int MaxStages);
