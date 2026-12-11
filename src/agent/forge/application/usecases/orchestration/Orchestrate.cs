// Use case: the orchestrator's two entry points. A person's label starts or moves a request. A resume carries on a wait an
// earlier run handed off. Either one acts, then follows the agent runs it started until a person must act or a stage fails.
// Deterministic routing: no model runs in the orchestrator (ADR-0034).

sealed class Orchestrate(HumanEvents human, RunWaits waits)
{
    public async Task RunHumanAsync(HumanEvent ev, CancellationToken ct)
    {
        await human.HandleAsync(ev, ct);
        await waits.DriveAsync(ct);
    }

    public async Task<bool> RunResumeAsync(ResumeState state, CancellationToken ct)
    {
        if (!waits.Resume(state)) return false;
        await waits.DriveAsync(ct);
        return true;
    }
}
