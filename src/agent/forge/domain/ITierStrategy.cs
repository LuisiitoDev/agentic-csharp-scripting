using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

// How a role picks its tier from the facts.
interface ITierStrategy
{
    string TierFor(RoutingFacts facts);
}
