// Reads the environment a use case is given. Required returns the value of a variable the caller must set, and throws
// MissingVariable when it is unset. Optional returns "" for a variable that is unset.
static class EnvVars
{
    public static string Required(IDictionary<string, string> env, string name) =>
        env.TryGetValue(name, out var value) ? value : throw new MissingVariable(name);

    public static string Optional(IDictionary<string, string> env, string name) =>
        env.TryGetValue(name, out var value) ? value ?? "" : "";
}
