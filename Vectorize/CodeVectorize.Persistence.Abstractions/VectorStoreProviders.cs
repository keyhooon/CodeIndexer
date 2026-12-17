// Provider identifiers of the vectorization module store.

namespace CodeVectorize.Persistence.Abstractions;

/// <summary>
/// Store provider identifiers used by the vectorization module. The module owns its identifiers so a store name
/// is never shared with the core, repository or graph stores.
/// </summary>
public static class VectorStoreProviders
{
    /// <summary>SQLite database file holding vector sets.</summary>
    public const string Sqlite = "sqlite";

    /// <summary>Qdrant service holding vector collections and their payload metadata.</summary>
    public const string Qdrant = "qdrant";
}
