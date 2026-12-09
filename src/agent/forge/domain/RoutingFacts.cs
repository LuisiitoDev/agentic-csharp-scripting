using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

// The engine's facts about one routing decision. Nothing here comes from the request author's text.
sealed record RoutingFacts(long ApplicationTasks, bool Sensitive, bool Replan);
