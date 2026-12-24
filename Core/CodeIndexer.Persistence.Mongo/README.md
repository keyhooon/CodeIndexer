# CodeIndexer.Persistence.Mongo

MongoDB implementation of the core module persistence contract. It stores code indexes in a database owned by the core module, using one document per index so every save is a single atomic replacement.

## Responsibility

- Implements `ICodeIndexStore` from `CodeIndexer.Persistence.Abstractions` against the core domain.
- Owns the document shape in [`MongoCodeIndexStore.cs`](MongoCodeIndexStore.cs): one `code_indices` document per index with nested files, entities, relationships and diagnostics.
- Registers itself with the fluent `AddMongo` extension on `ICodeIndexStoreBuilder` (low-level [`ServiceCollectionExtensions.AddMongoCodeIndexStore()`](ServiceCollectionExtensions.cs)).

## Storage model

- The document `_id` is the deterministic key from `CodeIndexKeys`, so re-indexing the same repository state replaces one document instead of growing duplicates.
- Each index document embeds its repository descriptor, timestamps, counts, files, relationships and diagnostics. A save is a `ReplaceOne` upsert, which MongoDB applies atomically to the single document.
- Each entity embeds its `Tag` as a BSON document. The tag is an arbitrary JSON object, so producers can attach any data shape — scalars, nested objects, arrays — and the store round-trips it without knowing the keys.
- The `counts` sub-document lets listing project summaries without reading files or entities.
- Two indexes support the listing queries: `{ repository.name, storedAtUtc }` for name filters and `{ storedAtUtc, _id }` for newest-first ordering.
- Graphs, vectors and repository snapshots are never written here: each module owns its own database.

## Behavior

- `InitializeAsync` creates the lookup indexes with `CreateManyAsync`, which is idempotent and safe to call concurrently; it also runs lazily before the first save, load or list, so a host that skips the call still works.
- `SaveIndexAsync` replaces the whole document for the index key and returns that key.
- `LoadAsync` rebuilds the core domain model exactly as it was saved, including spans, modifiers, tags and file level lists, and returns `null` for an unknown key.
- `ListAsync` projects only the summary fields and returns summaries newest first, optionally filtered by repository name.

## Configuration

Options are bound from the `Persistence:CodeIndex` section:

- `Enabled`: hosts decide whether to register the store at all.
- `Provider`: must be `mongo`, matching `CodeIndexStoreProviders.Mongo`.
- `ConnectionString`: a standard MongoDB connection string, for example `mongodb://localhost:27017`.
- `DatabaseName`: the database owned by the core module, `codeindexer_core` by default.

```json
{
  "Persistence": {
    "CodeIndex": {
      "Enabled": true,
      "Provider": "mongo",
      "ConnectionString": "mongodb://localhost:27017",
      "DatabaseName": "codeindexer_core"
    }
  }
}
```

## Notes

- The project depends only on `CodeIndexer.Persistence.Abstractions`, `MongoDB.Driver` and the options, DI and logging abstractions.
- The client connects lazily, so a host that disables persistence never opens a connection.
- Storage failures surface as exceptions instead of being swallowed, because a silently dropped index is worse than a failed run.
- A single MongoDB document is limited to 16 MB. The index document embeds its files, so very large repositories can exceed that limit; splitting files into their own documents is the extension point if that becomes a real constraint.
