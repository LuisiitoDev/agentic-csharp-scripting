// What the host says about a login: whether it is a person, and what it may do in the repository. The orchestrator checks
// these itself and never trusts the claims in a dispatch payload (ADR-0011).
interface IAccessRegistry
{
    // "User" for a person, "Bot" for an app, or "" when the login cannot be read.
    Task<string> AccountTypeAsync(string login, CancellationToken ct);

    // The permission level of a login on the repository (admin, maintain, write, triage or read), or "" when unknown.
    Task<string> PermissionAsync(string repository, string login, CancellationToken ct);

    // The role name of a login on the repository, which includes custom roles, or "" when unknown (ADR-0012).
    Task<string> RoleNameAsync(string repository, string login, CancellationToken ct);
}
