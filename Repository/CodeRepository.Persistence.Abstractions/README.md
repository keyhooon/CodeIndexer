# CodeRepository.Persistence.Abstractions

Persistence contract of the repository module. It defines how a host stores and reloads repository snapshots, without prescribing a database engine and without touching the stores of the other modules.

## Responsibility

- `IRepositoryStore` covers the whole lifecycle of a snapshot: initialize the store, save a snapshot, load it back and list stored summaries.
- `StoredRepositorySnapshot` is the loaded shape: the reconstructed `RepositorySnapshot` plus the time it was written.
- `StoredRepositorySnapshotSummary` is the listing shape. It reports identity, revision, capture time and file counts without materializing every file entry.
- `RepositorySnapshotKeys` produces deterministic keys from the identity and the captured revision, so re-opening the same repository state updates one snapshot instead of growing duplicates.
- `RepositoryStoreOptions` binds the `Persistence:Repository` section and controls the `Enabled` flag, provider identifier and connection string.

## Contract expectations for implementations

1. `InitializeAsync` is idempotent and safe to call concurrently, and implementations should also initialize lazily on first use.
2. Saving a snapshot must not lose the file inventory: path, language and the optional size are part of the contract.
3. Loading must reproduce the snapshot as it was saved, including the revision kind, capture time and ordinal file order.

## Notes

- The contract depends on the repository domain only, so the module never has to reference the core, the graph module or the vector module.
- Snapshots are stored in the repository module's own database, never next to code indexes, graphs or vectors.
