// Configuration contract of the core module store.

namespace CodeIndexer.Persistence.Abstractions;

/// <summary>
/// Options bound from the <c>Persistence:CodeIndex</c> configuration section. The core module owns this store,
/// so a host that enables it writes code indexes into their own database, separately from repository snapshots,
/// graphs and vectors. The core module stores its indexes in MongoDB, whose document model lets entity tags carry
/// arbitrary data shapes without schema changes.
/// </summary>
public sealed class CodeIndexStoreOptions
{
    /// <summary>Configuration section name that binds this type.</summary>
    public const string SectionName = "Persistence:CodeIndex";

    /// <summary>Enables persistence of code indexes. When disabled, hosts skip the store entirely.</summary>
    public bool Enabled { get; set; }

    /// <summary>Provider identifier to use, matching a value in <see cref="CodeIndexStoreProviders"/>.</summary>
    public string Provider { get; set; } = CodeIndexStoreProviders.Mongo;

    /// <summary>
    /// Provider specific connection string. For MongoDB this is a standard <c>mongodb://</c> connection string
    /// pointing at the server or replica set that hosts the core module database.
    /// </summary>
    public string ConnectionString { get; set; } = "mongodb://localhost:27017";

    /// <summary>
    /// Name of the MongoDB database owned by the core module. Other modules use their own databases, so a code
    /// index is never mixed with repository snapshots, graphs or vectors.
    /// </summary>
    public string DatabaseName { get; set; } = "codeindexer_core";
}
