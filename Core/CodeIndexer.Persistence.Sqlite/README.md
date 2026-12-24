# CodeIndexer.Persistence.Sqlite

SQLite implementation of the core module persistence contract, available as an alternate provider. The core module's default store is `CodeIndexer.Persistence.Mongo`; this project stores code indexes in their own file database with `Microsoft.Data.Sqlite`, using explicit SQL and one transaction per save.

## Responsibility

- Implements `ICodeIndexStore` from `CodeIndexer.Persistence.Abstractions` against the core domain.
- Owns the schema in [`SqliteSchema.cs`](SqliteSchema.cs): one table per repository, index, file, entity, relationship and diagnostic.
- Registers itself with the fluent `AddSqlite` extension on `ICodeIndexStoreBuilder` (low-level [`ServiceCollectionExtensions.AddSqliteCodeIndexStore()`](ServiceCollectionExtensions.cs)).

## Storage model

- Keys come from `CodeIndexKeys`: a repository is keyed by provider and location, an index additionally by revision. Re-indexing the same state updates one snapshot instead of growing duplicates.
- `repositories` keeps `first_indexed_at` from the first write and refreshes `last_indexed_at` on each save, so a host can report when a location was first seen.
- `code_indices` holds the counts and timestamps; `code_files`, `code_entities`, `code_relationships` and `code_diagnostics` hang off it and every child row references the index with `ON DELETE CASCADE`.
- Ordinal columns preserve the original ordering of files, entities, relationships and diagnostics, so a reload returns collections in the order they were saved.
- Relationships and diagnostics carry their file path, which lets a load rebuild both the per-file lists of `CodeFile` and the aggregated `CodeIndex.Relationships` from the same rows.
- Each entity row stores its `Tag` as JSON text, so arbitrary tag shapes round-trip without schema changes.
- Timestamps are ISO 8601 UTC text, which sorts lexicographically and does not depend on the machine culture.
- Graphs, vectors and repository snapshots are never written here: each module owns its own database file.

## Behavior

- `InitializeAsync` creates the schema with `IF NOT EXISTS` guards. It is idempotent, safe to call concurrently and also runs lazily before the first save, load or list, so a host that skips the call still works.
- `SaveIndexAsync` replaces any previously stored snapshot with the same key inside one transaction. Child rows are deleted explicitly in addition to the cascade, so replacement never depends on engine foreign key enforcement.
- `LoadAsync` rebuilds the core domain model exactly as it was saved, including spans, modifiers and file level lists, and returns `null` for an unknown key.
- `ListAsync` joins repositories and indexes and returns summaries newest first, optionally filtered by repository name.

## Configuration

Options are bound from the `Persistence:CodeIndex` section:

- `Enabled`: hosts decide whether to register the store at all.
- `Provider`: must be `sqlite`, matching `CodeIndexStoreProviders.Sqlite`. The default provider of the core module is `mongo`.
- `ConnectionString`: a `Data Source` pointing at the database file. A relative path is resolved against the process working directory, and the parent directory is created when missing.

```json
{
  "Persistence": {
    "CodeIndex": {
      "Enabled": true,
      "Provider": "sqlite",
      "ConnectionString": "Data Source=code-index.db"
    }
  }
}
```

## Notes

- The project depends only on `CodeIndexer.Persistence.Abstractions`, `Microsoft.Data.Sqlite` and the options, DI and logging abstractions.
- Storage failures surface as exceptions instead of being swallowed, because a silently dropped index is worse than a failed run.
- The store keeps one instance per process; its schema flag, connection string and initialization gate are shared by every caller.
