// Configuration contract of the vectorization module store.

namespace CodeVectorize.Persistence.Abstractions;

/// <summary>
/// Options bound from the <c>Persistence:Vectorize</c> configuration section. Vectors are written to their own
/// database file, separately from code indexes, repository snapshots and graphs.
/// </summary>
public sealed class VectorStoreOptions
{
    /// <summary>Configuration section name that binds this type.</summary>
    public const string SectionName = "Persistence:Vectorize";

    /// <summary>Enables persistence of vector sets. When disabled, hosts skip the store entirely.</summary>
    public bool Enabled { get; set; }

    /// <summary>Provider identifier to use, matching a value in <see cref="VectorStoreProviders"/>.</summary>
    public string Provider { get; set; } = VectorStoreProviders.Sqlite;

    /// <summary>
    /// Provider specific connection string. For SQLite this is a <c>Data Source</c>, resolved relative to the
    /// process working directory when the path is relative.
    /// </summary>
    public string ConnectionString { get; set; } = "Data Source=vectors.db";
}
