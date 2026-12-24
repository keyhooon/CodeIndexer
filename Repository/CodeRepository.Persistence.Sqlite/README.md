# CodeRepository.Persistence.Sqlite

SQLite implementation of the repository module persistence contract. It stores repository snapshots in their own file database with `Microsoft.Data.Sqlite`, using explicit SQL and one transaction per save.

## Responsibility

- Implements `IRepositoryStore` from `CodeRepository.Persistence.Abstractions` against the repository domain.
- Owns the schema in [`SqliteSchema.cs`](SqliteSchema.cs): one table per repository, snapshot and file.
- Registers itself with the fluent `AddSqlite` extension on `IRepositoryStoreBuilder` (low-level [`ServiceCollectionExtensions.AddSqliteRepositoryStore()`](ServiceCollectionExtensions.cs)).

## Storage model

- Keys come from `RepositorySnapshotKeys`: a repository is keyed by provider and location, a snapshot additionally by revision kind and value. Re-opening the same state updates one snapshot instead of growing duplicates.
- `repositories` keeps `first_captured_at` from the first write and refreshes `last_captured_at` on each save, so a host can report when a location was first seen.
- `repository_snapshots` holds the revision, timestamps and counts; `repository_files` hangs off it with `ON DELETE CASCADE` and an ordinal column that preserves file order.
- A file row keeps its path, language and the optional size, so a reload returns exactly the inventory the provider listed.
- Timestamps are ISO 8601 UTC text, which sorts lexicographically and does not depend on the machine culture.
- Code indexes, graphs and vectors are never written here: each module owns its own database file.

## Behavior

- `InitializeAsync` creates the schema with `IF NOT EXISTS` guards. It is idempotent, safe to call concurrently and also runs lazily before the first save, load or list.
- `SaveSnapshotAsync` replaces any previously stored snapshot with the same key inside one transaction. Child rows are deleted explicitly in addition to the cascade, so replacement never depends on engine foreign key enforcement.
- `LoadSnapshotAsync` rebuilds the domain snapshot, including the provider kind, revision kind, default branch and file inventory, and returns `null` for an unknown key.
- `ListSnapshotsAsync` joins repositories and snapshots and returns summaries newest first, optionally filtered by repository name.

## Configuration

Options are bound from the `Persistence:Repository` section:

- `Enabled`: hosts decide whether to register the store at all.
- `Provider`: must be `sqlite`, matching `RepositoryStoreProviders.Sqlite`.
- `ConnectionString`: a `Data Source` pointing at the database file. A relative path is resolved against the process working directory, and the parent directory is created when missing.

```json
{
  "Persistence": {
    "Repository": {
      "Enabled": true,
      "Provider": "sqlite",
      "ConnectionString": "Data Source=repositories.db"
    }
  }
}
```

## Notes

- The project depends only on the repository persistence contract, `Microsoft.Data.Sqlite` and the options, DI and logging abstractions.
- Storage failures surface as exceptions instead of being swallowed, because a silently dropped snapshot is worse than a failed run.
