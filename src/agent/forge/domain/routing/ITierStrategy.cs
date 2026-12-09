using System.Collections.Frozen;
using System.Text.RegularExpressions;

// How a role picks its tier from the facts.
interface ITierStrategy
{
    string TierFor(RoutingFacts facts);
}
