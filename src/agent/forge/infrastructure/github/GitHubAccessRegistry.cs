// What GitHub says about a login: whether it is a person, and its permission and role on the repository.

using Octokit;

sealed class GitHubAccessRegistry(GitHubClient client) : IAccessRegistry
{
    public async Task<string> AccountTypeAsync(string login, CancellationToken ct)
    {
        var user = await GitHubCall.Call("user view", ct, () => client.User.Get(login));
        return user.Type?.ToString() ?? "";
    }

    public async Task<string> PermissionAsync(string repository, string login, CancellationToken ct)
    {
        var (owner, name) = GitHubCall.Split(repository);
        var permission = await GitHubCall.Call("collaborator permission", ct,
            () => client.Repository.Collaborator.ReviewPermission(owner, name, login));
        return permission.Permission?.ToString().ToLowerInvariant() ?? "";
    }

    public async Task<string> RoleNameAsync(string repository, string login, CancellationToken ct)
    {
        var (owner, name) = GitHubCall.Split(repository);
        var permission = await GitHubCall.Call("collaborator permission", ct,
            () => client.Repository.Collaborator.ReviewPermission(owner, name, login));
        return permission.RoleName ?? "";
    }
}
