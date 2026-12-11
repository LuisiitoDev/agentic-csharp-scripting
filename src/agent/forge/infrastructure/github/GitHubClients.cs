// Builds the REST clients the orchestrator uses. One client per token: the target's App token and the engine's token are
// never mixed (ADR-0031).

using Octokit;

static class GitHubClients
{
    public static GitHubClient Create(string token, Uri apiBase)
    {
        var client = new GitHubClient(new ProductHeaderValue("agentic-forge"), apiBase);
        if (token.Length > 0) client.Credentials = new Credentials(token);
        return client;
    }
}
