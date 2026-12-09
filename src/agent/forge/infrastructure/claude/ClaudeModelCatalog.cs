// Infrastructure: the Claude models behind the router's tiers. This is the only place that names a Claude model.
sealed class ClaudeModelCatalog : IModelCatalog
{
    public string ModelIdFor(Tier tier) => tier switch
    {
        Tier.Small => "claude-haiku-5-5",
        Tier.Medium => "claude-sonnet-5-5",
        Tier.Large => "claude-opus-5-5",
        _ => throw new ArgumentOutOfRangeException(nameof(tier), tier, "not a model tier"),
    };
}
