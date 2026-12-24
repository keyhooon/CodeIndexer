# CodeVectorize.Persistence.Sqlite

SQLite implementation of the vectorization module persistence contract. It stores vector sets in their own file database with `Microsoft.Data.Sqlite`, using explicit SQL and one transaction per save.

## Responsibility

- Implements `IVectorStore` from `CodeVectorize.Persistence.Abstractions` against the vectorization domain.
- Owns the schema in [`SqliteSchema.cs`](SqliteSchema.cs): one table per vector set and one table per vector.
- Registers itself with the fluent `AddSqlite` extension on `IVectorStoreBuilder` (low-level [`ServiceCollectionExtensions.AddSqliteVectorStore()`](ServiceCollectionExtensions.cs)).

## Storage model

- `vector_sets` is keyed by the index key the vectors were produced from; `vectors` rows reference the set and are deleted with it.
- `vector_sets` also stores repository metadata and the source index creation time so the SQLite and Qdrant implementations return the same self-describing domain model.
- Vector values are stored as a little endian 32 bit float blob, so dimensions and precision survive a round trip.
- Ordinal columns preserve the order in which vectors were produced.
- Code indexes, repository snapshots and graphs are never written here: each module owns its own database file.

## Behavior

- `InitializeAsync` creates the schema with `IF NOT EXISTS` guards and also runs lazily before the first save, load or list.
- Initialization adds the metadata columns to databases created by an earlier version of the store.
- `SaveVectorsAsync` replaces any previously stored set for the index key inside one transaction.
- `LoadVectorsAsync` rebuilds the vectorization result and returns `null` for an unknown key.
- `ListVectorSetsAsync` returns summaries newest first without reading vector blobs.

## Configuration

Options are bound from the `Persistence:Vectorize` section:

- `Enabled`: hosts decide whether to register the store at all.
- `Provider`: must be `sqlite`, matching `VectorStoreProviders.Sqlite`.
- `ConnectionString`: a `Data Source` pointing at the database file. A relative path is resolved against the process working directory, and the parent directory is created when missing.

```json
{
  "Persistence": {
    "Vectorize": {
      "Enabled": true,
      "Provider": "sqlite",
      "ConnectionString": "Data Source=vectors.db"
    }
  }
}
```
