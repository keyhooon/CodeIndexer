// Schema of the graph module SQLite store.

namespace CodeGraph.Persistence.Sqlite;

/// <summary>
/// Data definition statements of the graph store. The schema is created with <c>IF NOT EXISTS</c> guards, so
/// initialization is idempotent and existing databases are never rewritten.
/// </summary>
internal static class SqliteSchema
{
    /// <summary>
    /// Tables and indexes required by the graph store.
    /// </summary>
    /// <remarks>
    /// Tables mirror the graph domain: one row per graph, node and edge. Ordinal columns preserve the order in
    /// which the graph was projected, and deleting a graph cascades to its nodes and edges.
    /// This database holds graphs only: code indexes, repository snapshots and vectors live in the databases of
    /// their own modules.
    /// </remarks>
    internal const string CreateSchema = """
        CREATE TABLE IF NOT EXISTS graphs (
            id TEXT PRIMARY KEY,
            repository_name TEXT NOT NULL,
            repository_location TEXT NOT NULL,
            repository_provider TEXT NOT NULL,
            repository_revision TEXT NULL,
            created_at TEXT NOT NULL,
            stored_at TEXT NOT NULL,
            node_count INTEGER NOT NULL,
            edge_count INTEGER NOT NULL,
            resolved_edge_count INTEGER NOT NULL
        );

        CREATE TABLE IF NOT EXISTS graph_nodes (
            graph_id TEXT NOT NULL REFERENCES graphs (id) ON DELETE CASCADE,
            node_id TEXT NOT NULL,
            kind TEXT NOT NULL,
            label TEXT NOT NULL,
            file_path TEXT NULL,
            line INTEGER NULL,
            ordinal INTEGER NOT NULL,
            PRIMARY KEY (graph_id, node_id)
        );

        CREATE INDEX IF NOT EXISTS ix_graph_nodes_label
            ON graph_nodes (graph_id, label);

        CREATE TABLE IF NOT EXISTS graph_edges (
            graph_id TEXT NOT NULL REFERENCES graphs (id) ON DELETE CASCADE,
            source_id TEXT NOT NULL,
            target_id TEXT NULL,
            target_name TEXT NOT NULL,
            kind TEXT NOT NULL,
            is_resolved INTEGER NOT NULL,
            ordinal INTEGER NOT NULL
        );

        CREATE INDEX IF NOT EXISTS ix_graph_edges_source
            ON graph_edges (graph_id, source_id);

        CREATE TABLE IF NOT EXISTS graph_item_metadata (
            graph_id TEXT NOT NULL REFERENCES graphs (id) ON DELETE CASCADE,
            item_type TEXT NOT NULL,
            ordinal INTEGER NOT NULL,
            domain TEXT NULL,
            metadata_json TEXT NULL,
            PRIMARY KEY (graph_id, item_type, ordinal)
        );

        CREATE TABLE IF NOT EXISTS graph_semantic_metadata (
            graph_id TEXT PRIMARY KEY REFERENCES graphs (id) ON DELETE CASCADE,
            semantic_created_at TEXT NOT NULL
        );
        """;
}
