// Configuration contract of the repository module store.

namespace CodeRepository.Persistence.Abstractions;

/// <summary>
/// Options bound from the <c>Persistence:Repository</c> configuration section. Repository snapshots are written
/// to their own database file, separately from code indexes, graphs and vectors.
/// </summary>
public sealed class RepositoryStoreOptions
{
    /// <summary>Configuration section name that binds this type.</summary>
    public const string SectionName = "Persistence:Repository";

    /// <summary>Enables persistence of repository snapshots. When disabled, hosts skip the store entirely.</summary>
    public bool Enabled { get; set; }

    /// <summary>Provider identifier to use, matching a value in <see cref="RepositoryStoreProviders"/>.</summary>
    public string Provider { get; set; } = RepositoryStoreProviders.Sqlite;

    /// <summary>
    /// Provider specific connection string. For SQLite this is a <c>Data Source</c>, resolved relative to the
    /// process working directory when the path is relative.
    /// </summary>
    public string ConnectionString { get; set; } = "Data Source=repositories.db";
}
