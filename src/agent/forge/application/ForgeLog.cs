// The orchestrator's log: one line per decision, on stderr, as the Python script wrote it.
static class ForgeLog
{
    public static void Info(string message) => Console.Error.WriteLine($"[forge] {message}");
}
