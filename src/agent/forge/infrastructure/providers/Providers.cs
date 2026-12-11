// Infrastructure: the providers the forge can run on, chosen by FORGE_PROVIDER (claude when unset). The only place that
// names a provider. A name that is not listed here is unknown: the lookups return null for it.

using System.Collections.Frozen;

static class Providers
{
    const string DefaultName = "claude";

    static readonly FrozenDictionary<string, Func<IAgentRuntime>> Runtimes = new Dictionary<string, Func<IAgentRuntime>>
    {
        ["claude"] = () => new ClaudeAgentRuntime(),
        ["codex"] = () => new CodexAgentRuntime(),
    }.ToFrozenDictionary();

    static readonly FrozenDictionary<string, Func<IModelCatalog>> Catalogs = new Dictionary<string, Func<IModelCatalog>>
    {
        ["claude"] = () => new ClaudeModelCatalog(),
        ["codex"] = () => new CodexModelCatalog(),
    }.ToFrozenDictionary();

    // The provider FORGE_PROVIDER names, or the default when it is unset or empty.
    public static string NameFrom(IDictionary<string, string> env)
    {
        var name = EnvVars.Optional(env, "FORGE_PROVIDER");
        return name.Length == 0 ? DefaultName : name;
    }

    public static IAgentRuntime? RuntimeFor(string name) => Runtimes.TryGetValue(name, out var make) ? make() : null;

    public static IModelCatalog? CatalogFor(string name) => Catalogs.TryGetValue(name, out var make) ? make() : null;

    public static string UnknownMessage(string name) =>
        $"::error::unknown FORGE_PROVIDER {PyCompat.Repr(name)}; expected {string.Join(" or ", Runtimes.Keys.Order())}\n";
}
