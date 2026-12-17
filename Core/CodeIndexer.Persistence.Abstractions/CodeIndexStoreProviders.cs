// Provider identifiers of the core module store.

namespace CodeIndexer.Persistence.Abstractions;

/// <summary>
/// Store provider identifiers used by the core module. Each module owns its identifiers, so a name here never
/// has to be shared with another module's store. Compare values case insensitively when binding configuration.
/// </summary>
public static class CodeIndexStoreProviders
{
    /// <summary>MongoDB database holding code indexes.</summary>
    public const string Mongo = "mongo";

    /// <summary>SQLite database file holding code indexes, available as an alternate provider.</summary>
    public const string Sqlite = "sqlite";
}
