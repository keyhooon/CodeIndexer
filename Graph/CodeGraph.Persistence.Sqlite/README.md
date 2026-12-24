# CodeGraph.Persistence.Sqlite

SQLite implementation of the graph module persistence contract. It stores projected graphs in their own file database with `Microsoft.Data.Sqlite`, using explicit SQL and one transaction per save.

## Responsibility

- Implements `IGraphStore` from `CodeGraph.Persistence.Abstractions` against the graph domain.
- Owns the schema in [`SqliteSchema.cs`](SqliteSchema.cs): one table per graph, node and edge.
- Registers itself with the fluent `AddSqlite` extension on `IGraphStoreBuilder` (low-level [`ServiceCollectionExtensions.AddSqliteGraphStore()`](ServiceCollectionExtensions.cs)).

## Storage model

- A graph is keyed by the identifier the caller supplies, which is normally the key of the index it was projected from. Re-projecting the same index state updates one graph instead of growing duplicates.
- `graphs` holds the repository descriptor, the index creation time, the counts and the write time; `graph_nodes` and `graph_edges` hang off it with `ON DELETE CASCADE` and ordinal columns that preserve projection order.
- Nodes keep their kind, label, file path and line; edges keep their source, optional target, target name, kind and the resolved flag, so unresolved edges survive a round trip instead of being dropped.
- Timestamps are ISO 8601 UTC text, which sorts lexicographically and does not depend on the machine culture.
- Code indexes, repository snapshots and vectors are never written here: each module owns its own database file.

## Behavior

- `InitializeAsync` creates the schema with `IF NOT EXISTS` guards. It is idempotent, safe to call concurrently and also runs lazily before the first save, load or list.
- `SaveGraphAsync` replaces any previously stored graph with the same key inside one transaction. Child rows are deleted explicitly in addition to the cascade, so replacement never depends on engine foreign key enforcement.
- `LoadGraphAsync` rebuilds nodes and edges in the stored order and returns `null` for an unknown key.
- `ListGraphsAsync` returns summaries newest first without materializing the graphs.

## Configuration

Options are bound from the `Persistence:Graph` section:

- `Enabled`: hosts decide whether to register the store at all.
- `Provider`: must be `sqlite`, matching `GraphStoreProviders.Sqlite`.
- `ConnectionString`: a `Data Source` pointing at the database file. A relative path is resolved against the process working directory, and the parent directory is created when missing.

```json
{
  "Persistence": {
    "Graph": {
      "Enabled": true,
      "Provider": "sqlite",
      "ConnectionString": "Data Source=graphs.db"
    }
  }
}
```

## Notes

- The project depends only on the graph persistence contract, `Microsoft.Data.Sqlite` and the options, DI and logging abstractions.
- Storage failures surface as exceptions instead of being swallowed, because a silently dropped graph is worse than a failed run.
