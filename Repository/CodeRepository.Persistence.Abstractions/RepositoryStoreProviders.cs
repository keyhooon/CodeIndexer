// Provider identifiers of the repository module store.

namespace CodeRepository.Persistence.Abstractions;

/// <summary>
/// Store provider identifiers used by the repository module. The module owns its identifiers so a store name is
/// never shared with the core, graph or vector stores.
/// </summary>
public static class RepositoryStoreProviders
{
    /// <summary>SQLite database file holding repository snapshots.</summary>
    public const string Sqlite = "sqlite";
}
