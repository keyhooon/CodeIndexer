// Schema of the core module SQLite store.

namespace CodeIndexer.Persistence.Sqlite;

/// <summary>
/// Data definition statements of the core store. The schema is created with <c>IF NOT EXISTS</c> guards, so
/// initialization is idempotent and existing databases are never rewritten.
/// </summary>
internal static class SqliteSchema
{
    /// <summary>
    /// Tables and indexes required by the core store.
    /// </summary>
    /// <remarks>
    /// Tables mirror the core domain: one row per repository, index, file, entity, relationship and diagnostic.
    /// Ordinal columns preserve the original ordering of collections, and deleting an index cascades to its rows
    /// because every child table references <c>code_indices</c>.
    /// The per index revision column repeats a value the index key already encodes, which lets a single row be
    /// loaded without joining back to its parent.
    /// Graphs, vectors and repository snapshots are deliberately absent: each module owns its own database.
    /// </remarks>
    internal const string CreateSchema = """
        CREATE TABLE IF NOT EXISTS repositories (
            id TEXT PRIMARY KEY,
            name TEXT NOT NULL,
            location TEXT NOT NULL,
            provider TEXT NOT NULL,
            revision TEXT NULL,
            first_indexed_at TEXT NOT NULL,
            last_indexed_at TEXT NOT NULL
        );

        CREATE TABLE IF NOT EXISTS code_indices (
            id TEXT PRIMARY KEY,
            repository_id TEXT NOT NULL REFERENCES repositories (id) ON DELETE CASCADE,
            revision TEXT NULL,
            created_at TEXT NOT NULL,
            stored_at TEXT NOT NULL,
            file_count INTEGER NOT NULL,
            entity_count INTEGER NOT NULL,
            relationship_count INTEGER NOT NULL,
            diagnostic_count INTEGER NOT NULL
        );

        CREATE INDEX IF NOT EXISTS ix_code_indices_repository
            ON code_indices (repository_id, created_at DESC);

        CREATE TABLE IF NOT EXISTS code_files (
            index_id TEXT NOT NULL REFERENCES code_indices (id) ON DELETE CASCADE,
            relative_path TEXT NOT NULL,
            language TEXT NOT NULL,
            entity_count INTEGER NOT NULL,
            diagnostic_count INTEGER NOT NULL,
            ordinal INTEGER NOT NULL,
            PRIMARY KEY (index_id, relative_path)
        );

        CREATE TABLE IF NOT EXISTS code_entities (
            index_id TEXT NOT NULL REFERENCES code_indices (id) ON DELETE CASCADE,
            entity_id TEXT NOT NULL,
            kind TEXT NOT NULL,
            name TEXT NOT NULL,
            qualified_name TEXT NULL,
            parent_id TEXT NULL,
            signature TEXT NOT NULL,
            file_path TEXT NOT NULL,
            start_line INTEGER NOT NULL,
            start_column INTEGER NOT NULL,
            end_line INTEGER NOT NULL,
            end_column INTEGER NOT NULL,
            modifiers TEXT NOT NULL,
            tag TEXT NOT NULL,
            ordinal INTEGER NOT NULL,
            PRIMARY KEY (index_id, entity_id)
        );

        CREATE INDEX IF NOT EXISTS ix_code_entities_name
            ON code_entities (index_id, name);

        CREATE TABLE IF NOT EXISTS code_relationships (
            index_id TEXT NOT NULL REFERENCES code_indices (id) ON DELETE CASCADE,
            source_id TEXT NOT NULL,
            kind TEXT NOT NULL,
            target_name TEXT NOT NULL,
            target_id TEXT NULL,
            file_path TEXT NOT NULL,
            ordinal INTEGER NOT NULL
        );

        CREATE INDEX IF NOT EXISTS ix_code_relationships_source
            ON code_relationships (index_id, source_id);

        CREATE TABLE IF NOT EXISTS code_diagnostics (
            index_id TEXT NOT NULL REFERENCES code_indices (id) ON DELETE CASCADE,
            diagnostic_id TEXT NOT NULL,
            severity TEXT NOT NULL,
            message TEXT NOT NULL,
            file_path TEXT NOT NULL,
            line INTEGER NOT NULL,
            column INTEGER NOT NULL,
            ordinal INTEGER NOT NULL
        );
        """;
}
