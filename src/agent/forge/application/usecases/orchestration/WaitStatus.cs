// How a wait for an agent run ended.
enum WaitStatus
{
    // The run completed; its outcome is attached.
    Completed,

    // No run with the expected title appeared after the dispatch.
    NoRun,

    // The run did not complete within the wait's maximum.
    TimedOut,

    // The token budget ran out first: the wait is handed to a new orchestrator run.
    HandOff,
}
