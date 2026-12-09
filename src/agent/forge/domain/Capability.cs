using System;
using System.Collections.Frozen;
using System.Linq;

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
