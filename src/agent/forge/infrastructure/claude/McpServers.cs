// Infrastructure: the MCP servers the agents may use. The only place that lists them. Adding a server means one entry
// here, plus a capability in domain/policy/Capability.cs granted to the roles that should have it in AgentPolicy.cs.
//
// A server is started for a run only when its policy grants the role at least one of its tools and every engine variable
// its environment maps is set. So a server whose variables the workflow leaves empty is off, with no other change.

static class McpServers
{
    public static readonly McpServer[] All =
    [
        // A knowledge graph (entities, relations, observations) kept in one JSONL file.
        new("memory",
            new("@modelcontextprotocol/server-memory@2.2.1", "mcp-server-memory",
                new Dictionary<string, string> { ["MEMORY_FILE_PATH"] = MemoryStore.FileVariable }),
            [
                (Capability.ReadMemory, ["read_graph", "search_nodes", "open_nodes"]),
                (Capability.WriteMemory,
                [
                    "create_entities", "create_relations", "add_observations",
                    "delete_entities", "delete_observations", "delete_relations",
                ]),
            ],
            []),
    ];
}
