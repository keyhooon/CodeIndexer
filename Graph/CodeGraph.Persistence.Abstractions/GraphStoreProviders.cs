// Provider identifiers of the graph module store.

namespace CodeGraph.Persistence.Abstractions;

/// <summary>
/// Store provider identifiers used by the graph module. The module owns its identifiers so a store name is never
/// shared with the core, repository or vector stores.
/// </summary>
public static class GraphStoreProviders
{
    /// <summary>SQLite database file holding projected graphs.</summary>
    public const string Sqlite = "sqlite";

    /// <summary>Neo4j graph database holding projected graphs.</summary>
    public const string Neo4j = "neo4j";
}
