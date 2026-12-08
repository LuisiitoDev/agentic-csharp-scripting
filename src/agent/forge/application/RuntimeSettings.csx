using System.Collections.Generic;

// The settings one agent runtime takes for a role: the tools it may use, the tool patterns it must refuse, and the hosts
// it may reach.
sealed record RuntimeSettings(IReadOnlyList<string> Tools, IReadOnlyList<string> Disallowed, IReadOnlyList<string> Domains);
