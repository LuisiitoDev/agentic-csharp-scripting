// How hard the model thinks on each turn: the effort a role is pinned to by FORGE_EFFORT_<ROLE>. Lower effort spends
// fewer tokens on thinking and tool calls, at some cost in quality on hard tasks; empty keeps the model's own default.
// Opt in per role and compare the usage a run records before and after.
static class EffortPin
{
    public static readonly string[] Levels = ["low", "medium", "high", "xhigh", "max"];

    // The effort for an agent: "" when the pin is unset, else the level it names. The match is exact, so "Low" is not a
    // level. Throws ArgumentException for a bad pin; the message never repeats the value.
    public static string Choose(string agent, string pinned)
    {
        var pin = PyCompat.Strip(pinned);
        if (pin.Length == 0) return "";
        if (!Levels.Contains(pin))
            throw new ArgumentException($"FORGE_EFFORT_{agent.ToUpperInvariant()} must be one of {string.Join(", ", Levels)}");
        return pin;
    }
}
