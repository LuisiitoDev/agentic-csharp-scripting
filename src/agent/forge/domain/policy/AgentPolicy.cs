using System.Collections.Frozen;

// What an agent may do. A role is granted some of these; anything it is not granted is refused.
enum Capability
{
    ReadFiles,
    EditFiles,
    RunCommands,
    ReachModelProvider,
    ReachChangeHost,
    ReachPackageRegistries,
    GeneralNetworkCalls,
    WebAccess,
    ReadProcessEnvironment,
}

// The policy of one role: its turn limit, whether it changes files, and the capabilities it is granted.
sealed record AgentPolicy(int Turns, bool ChangesFiles, FrozenSet<Capability> Grants)
{
    // Withheld from every role (ADR-0026): the web, and the ways to read the process environment, where the token lives.
    public static readonly Capability[] Forbidden = [Capability.WebAccess, Capability.ReadProcessEnvironment];

    // The policy of each role. A role not listed here is unknown.
    static readonly FrozenDictionary<string, AgentPolicy> Policies = new Dictionary<string, AgentPolicy>
    {
        [Roles.Planner] = Of(40, changesFiles: true,
            Capability.ReadFiles, Capability.EditFiles, Capability.RunCommands, Capability.ReachModelProvider),
        [Roles.Developer] = Of(60, changesFiles: true,
            Capability.ReadFiles, Capability.EditFiles, Capability.RunCommands,
            Capability.ReachModelProvider, Capability.ReachPackageRegistries),
        [Roles.Qa] = Of(40, changesFiles: false,
            Capability.ReadFiles, Capability.RunCommands, Capability.ReachModelProvider, Capability.ReachChangeHost,
            Capability.ReachPackageRegistries, Capability.GeneralNetworkCalls),
    }.ToFrozenDictionary();

    public bool Allows(Capability capability) => Grants.Contains(capability);

    // The policy of a role. Throws ArgumentException for an unknown role.
    public static AgentPolicy For(string role) =>
        role is not null && Policies.TryGetValue(role, out var policy)
            ? policy
            : throw new ArgumentException($"unknown agent {PyCompat.Repr(role)}");

    static AgentPolicy Of(int turns, bool changesFiles, params Capability[] grants) =>
        new(turns, changesFiles, grants.ToFrozenSet());
}
