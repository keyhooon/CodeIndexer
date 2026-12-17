// Configuration contract of the graph module store.

namespace CodeGraph.Persistence.Abstractions;

/// <summary>
/// Options bound from the <c>Persistence:Graph</c> configuration section. Graphs are written to the graph module's
/// own database, separately from code indexes, repository snapshots and vectors. File based providers use the
/// connection string as a path; Neo4j uses it as a Bolt URI together with the credentials and database name.
/// </summary>
public sealed class GraphStoreOptions
{
    /// <summary>Configuration section name that binds this type.</summary>
    public const string SectionName = "Persistence:Graph";

    /// <summary>Enables persistence of graphs. When disabled, hosts skip the store entirely.</summary>
    public bool Enabled { get; set; }

    /// <summary>Provider identifier to use, matching a value in <see cref="GraphStoreProviders"/>.</summary>
    public string Provider { get; set; } = GraphStoreProviders.Sqlite;

    /// <summary>
    /// Provider specific connection string. For SQLite this is a <c>Data Source</c>, resolved relative to the
    /// process working directory when the path is relative. For Neo4j this is a Bolt URI such as
    /// <c>bolt://localhost:7687</c>.
    /// </summary>
    public string ConnectionString { get; set; } = "Data Source=graphs.db";

    /// <summary>
    /// User name for providers that authenticate, such as Neo4j. File based providers ignore this value.
    /// </summary>
    public string Username { get; set; } = "neo4j";

    /// <summary>
    /// Password for providers that authenticate, such as Neo4j. File based providers ignore this value.
    /// </summary>
    public string Password { get; set; } = string.Empty;

    /// <summary>
    /// Database name for providers that host several databases, such as Neo4j. File based providers ignore this
    /// value.
    /// </summary>
    public string Database { get; set; } = "neo4j";
}
