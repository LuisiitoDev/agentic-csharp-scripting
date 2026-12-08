using System;
using System.Collections.Frozen;
using System.Linq;

// The policy of one role: its turn limit, whether it changes files, and the capabilities it is granted.
sealed record AgentPolicy(int Turns, bool ChangesFiles, FrozenSet<Capability> Grants)
{
    // Withheld from every role (ADR-0026): the web, and the ways to read the process environment, where the token lives.
    public static readonly Capability[] Forbidden = [Capability.WebAccess, Capability.ReadProcessEnvironment];

    public bool Allows(Capability capability) => Grants.Contains(capability);

    // The policy of a role. Throws ArgumentException for an unknown role.
    public static AgentPolicy For(string role) => role switch
    {
        "planner" => Of(40, changesFiles: true,
            Capability.ReadFiles, Capability.EditFiles, Capability.RunCommands, Capability.ReachModelProvider),
        "developer" => Of(60, changesFiles: true,
            Capability.ReadFiles, Capability.EditFiles, Capability.RunCommands,
            Capability.ReachModelProvider, Capability.ReachPackageRegistries),
        "qa" => Of(40, changesFiles: false,
            Capability.ReadFiles, Capability.RunCommands, Capability.ReachModelProvider, Capability.ReachChangeHost,
            Capability.ReachPackageRegistries, Capability.GeneralNetworkCalls),
        _ => throw new ArgumentException($"unknown agent {PyCompat.Repr(role)}"),
    };

    private static AgentPolicy Of(int turns, bool changesFiles, params Capability[] grants) =>
        new(turns, changesFiles, grants.ToFrozenSet());
}
