// Schema of the vectorization module SQLite store.

namespace CodeVectorize.Persistence.Sqlite;

/// <summary>
/// Data definition statements of the vector store. The schema is created with <c>IF NOT EXISTS</c> guards, so
/// initialization is idempotent and existing databases are never rewritten.
/// </summary>
internal static class SqliteSchema
{
    /// <summary>
    /// Tables and indexes required by the vector store.
    /// </summary>
    /// <remarks>
    /// Tables mirror the vectorization domain: one row per vector set and one row per vector. Ordinal columns
    /// preserve the order in which vectors were produced, and deleting a set cascades to its vectors.
    /// This database holds vectors only: code indexes, repository snapshots and graphs live in the databases of
    /// their own modules.
    /// </remarks>
    internal const string CreateSchema = """
        CREATE TABLE IF NOT EXISTS vector_sets (
            index_id TEXT PRIMARY KEY,
            model TEXT NOT NULL,
            vector_count INTEGER NOT NULL,
            dimensions INTEGER NOT NULL,
            stored_at TEXT NOT NULL,
            repository_name TEXT NOT NULL DEFAULT '',
            repository_location TEXT NOT NULL DEFAULT '',
            repository_provider TEXT NOT NULL DEFAULT '',
            repository_revision TEXT,
            created_at TEXT NOT NULL DEFAULT ''
        );

        CREATE TABLE IF NOT EXISTS vectors (
            index_id TEXT NOT NULL REFERENCES vector_sets (index_id) ON DELETE CASCADE,
            entity_id TEXT NOT NULL,
            entity_name TEXT NOT NULL,
            file_path TEXT NOT NULL,
            model TEXT NOT NULL,
            embedding BLOB NOT NULL,
            ordinal INTEGER NOT NULL,
            PRIMARY KEY (index_id, entity_id)
        );

        CREATE INDEX IF NOT EXISTS ix_vectors_entity
            ON vectors (entity_id);
        """;
}
