using System.Collections.Frozen;

// The policy of one role: its turn limit, whether it changes files, and the capabilities it is granted.
// Memory: the Developer only reads it. It is the role with edit rights, so it must not be able to leave notes that
// steer its own later runs; the Planner and QA may write.
sealed record AgentPolicy(int Turns, bool ChangesFiles, FrozenSet<Capability> Grants)
{
    // Withheld from every role (ADR-0026): the web, and the ways to read the process environment, where the token lives.
    public static readonly Capability[] Forbidden = [Capability.WebAccess, Capability.ReadProcessEnvironment];

    // The policy of each role. A role not listed here is unknown.
    static readonly FrozenDictionary<string, AgentPolicy> Policies = new Dictionary<string, AgentPolicy>
    {
        [Roles.Planner] = Of(40, changesFiles: true,
            Capability.ReadFiles, Capability.EditFiles, Capability.RunCommands, Capability.ReachModelProvider,
            Capability.ReadMemory, Capability.WriteMemory),
        [Roles.Developer] = Of(60, changesFiles: true,
            Capability.ReadFiles, Capability.EditFiles, Capability.RunCommands,
            Capability.ReachModelProvider, Capability.ReachPackageRegistries, Capability.ReadMemory),
        [Roles.Qa] = Of(40, changesFiles: false,
            Capability.ReadFiles, Capability.RunCommands, Capability.ReachModelProvider, Capability.ReachChangeHost,
            Capability.ReachPackageRegistries, Capability.GeneralNetworkCalls,
            Capability.ReadMemory, Capability.WriteMemory),
    }.ToFrozenDictionary();

    public bool Allows(Capability capability) => Grants.Contains(capability);

    // The policy of a role. Throws ArgumentException for an unknown role.
    public static AgentPolicy For(string role) =>
        role is not null && Policies.TryGetValue(role, out var policy)
            ? policy
            : throw new ArgumentException($"unknown agent {(role is null ? "None" : PyCompat.Repr(role))}");

    static AgentPolicy Of(int turns, bool changesFiles, params Capability[] grants) =>
        new(turns, changesFiles, grants.ToFrozenSet());
}
