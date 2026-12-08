// Infrastructure: the Claude models behind the router's tiers. This is the only place that names a Claude model.

using System;

sealed class ClaudeModelCatalog : IModelCatalog
{
    public string ModelIdFor(string tier) => tier switch
    {
        "small" => "claude-haiku-5-5",
        "medium" => "claude-sonnet-5-5",
        "large" => "claude-opus-5-5",
        _ => throw new ArgumentOutOfRangeException(nameof(tier), tier, "not a model tier"),
    };
}
