// The services one orchestration shares: the request, the ports, the reader of its results and its stage moves.
sealed record OrchestrationScope(RequestContext Context, OrchestratorPorts Ports, ResultReader Results, RequestStages Stages);
