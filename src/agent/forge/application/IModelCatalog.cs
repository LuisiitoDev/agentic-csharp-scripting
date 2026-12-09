using System.Collections.Generic;

// The models a provider offers, by the router's tiers. The adapter for a provider names its models; nothing else does.
interface IModelCatalog
{
    string ModelIdFor(string tier);
}
