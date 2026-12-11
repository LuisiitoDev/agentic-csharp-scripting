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
    ReadMemory,
    WriteMemory,
    WebAccess,
    ReadProcessEnvironment,
}
