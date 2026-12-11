// The outside world the orchestrator uses: the request board, what access a login has, the change host for results and
// plan files, and the agent workflows.
sealed record OrchestratorPorts(IRequestBoard Board, IAccessRegistry Access, IChangeHost Changes, IAgentRuns Runs);
