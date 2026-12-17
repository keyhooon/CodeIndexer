// Schema of the repository module SQLite store.

namespace CodeRepository.Persistence.Sqlite;

/// <summary>
/// Data definition statements of the repository store. The schema is created with <c>IF NOT EXISTS</c> guards,
/// so initialization is idempotent and existing databases are never rewritten.
/// </summary>
internal static class SqliteSchema
{
    /// <summary>
    /// Tables and indexes required by the repository store.
    /// </summary>
    /// <remarks>
    /// Tables mirror the repository domain: one row per repository, snapshot and file. Ordinal columns preserve
    /// the original file order, and deleting a snapshot cascades to its files because <c>repository_files</c>
    /// references <c>repository_snapshots</c>.
    /// This database holds repository data only: code indexes, graphs and vectors live in the databases of their
    /// own modules.
    /// </remarks>
    internal const string CreateSchema = """
        CREATE TABLE IF NOT EXISTS repositories (
            id TEXT PRIMARY KEY,
            name TEXT NOT NULL,
            location TEXT NOT NULL,
            provider TEXT NOT NULL,
            default_branch TEXT NULL,
            first_captured_at TEXT NOT NULL,
            last_captured_at TEXT NOT NULL
        );

        CREATE TABLE IF NOT EXISTS repository_snapshots (
            id TEXT PRIMARY KEY,
            repository_id TEXT NOT NULL REFERENCES repositories (id) ON DELETE CASCADE,
            revision_value TEXT NOT NULL,
            revision_kind TEXT NOT NULL,
            captured_at TEXT NOT NULL,
            stored_at TEXT NOT NULL,
            file_count INTEGER NOT NULL,
            total_size_bytes INTEGER NOT NULL
        );

        CREATE INDEX IF NOT EXISTS ix_repository_snapshots_repository
            ON repository_snapshots (repository_id, captured_at DESC);

        CREATE TABLE IF NOT EXISTS repository_files (
            snapshot_id TEXT NOT NULL REFERENCES repository_snapshots (id) ON DELETE CASCADE,
            relative_path TEXT NOT NULL,
            language TEXT NOT NULL,
            size_in_bytes INTEGER NULL,
            ordinal INTEGER NOT NULL,
            PRIMARY KEY (snapshot_id, relative_path)
        );
        """;
}
