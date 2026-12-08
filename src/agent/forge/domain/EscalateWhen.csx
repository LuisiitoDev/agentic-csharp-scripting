using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

// The base tier, moved up to `Escalated` when the condition holds.
sealed record EscalateWhen(string Base, string Escalated, Func<RoutingFacts, bool> Condition) : ITierStrategy
{
    public string TierFor(RoutingFacts facts) => Condition(facts) ? Escalated : Base;
}
