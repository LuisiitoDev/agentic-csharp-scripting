// Infrastructure: the Codex models behind the router's tiers. This is the only place that names a Codex model. The ids
// are not set yet: a tier with no entry here is refused by ModelIdFor until one is added.

using System.Collections.Frozen;

sealed class CodexModelCatalog : IModelCatalog
{
    static readonly FrozenDictionary<Tier, string> Models = new Dictionary<Tier, string>
    {
        // [Tier.Small] = "<model id>",
        // [Tier.Medium] = "<model id>",
        // [Tier.Large] = "<model id>",
    }.ToFrozenDictionary();

    public string ModelIdFor(Tier tier) =>
        Models.TryGetValue(tier, out var model)
            ? model
            : throw new Unsupported($"no Codex model is set for the {ModelRouter.NameOf(tier)} tier");
}
