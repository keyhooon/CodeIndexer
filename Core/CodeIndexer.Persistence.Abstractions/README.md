# CodeIndexer.Persistence.Abstractions

Persistence contract of the core module. It defines how a host stores and reloads code indexes, without knowing about the other modules. The core module's own store is MongoDB (`CodeIndexer.Persistence.Mongo`), whose documents let entity tags carry arbitrary data shapes; SQLite remains available as an alternate provider.

`IIndexStore<TIndex, TStored, TSummary>` shares the lifecycle contract for indexes implementing `ICodeIndex`. `ICodeIndexStore` and `ISemanticIndexStore` retain separate typed contracts and storage representations. Both MongoDB and SQLite provide implementations for each. Semantic indexes use a separate `semantic_indices` collection or table, with the complete semantic model serialized as JSON; nested semantic properties are not directly queryable through the store. Registration uses `AddMongoSemanticIndexStore` or `AddSqliteSemanticIndexStore`. Registering the store does not create semantic indexes; a producer must explicitly save them.

## Responsibility

- `ICodeIndexStore` covers the whole lifecycle of a code index: initialize the store, save an index, load it back and list stored summaries.
- `SaveIndexAsync` is atomic and idempotent: implementations replace a previously stored snapshot with the same key inside one transaction, so a partially written index is never readable.
- `StoredCodeIndexSummary` is the listing shape. It reports the descriptor and counts without materializing entities, relationships or diagnostics.
- `StoredCodeIndex` is the loaded shape: the reconstructed `CodeIndex` plus the time it was written.
- `CodeIndexKeys` produces deterministic keys from the repository descriptor. Re-indexing the same repository state updates one snapshot instead of growing duplicates, and two providers indexing the same location never collide.
- `CodeIndexStoreOptions` binds the `Persistence:CodeIndex` section and controls the `Enabled` flag, provider identifier, connection string and the MongoDB database name.

## Contract expectations for implementations

1. `InitializeAsync` is idempotent and safe to call concurrently, and implementations should also initialize lazily on first use.
2. Saving an index must not lose relationships that were part of the original model; relationships are aggregated on the index and attributed to their file, so a faithful store keeps both levels.
3. Loading must reproduce the index as it was saved: entity spans, modifiers, tags, ordering and file level entities and diagnostics are part of the contract, not optional extras.

## Notes

- The contract depends on the core domain only, so a store never has to know how an index was produced, and never has to know about graphs, vectors or repository snapshots.
- Entity tags are part of the core domain, so every core store must round-trip them without interpreting their keys.
- Every module owns its own store and its own database file. A code index is never written into the same database as repository snapshots, graphs or vectors.
- Failure handling is left to implementations, but they are expected to surface storage errors instead of silently dropping data.
