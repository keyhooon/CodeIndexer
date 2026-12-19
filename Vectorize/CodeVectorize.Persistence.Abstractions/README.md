# CodeVectorize.Persistence.Abstractions

Persistence contract of the vectorization module. It defines how a host stores and reloads vector sets, without prescribing a database engine and without knowing about the other modules.

## Responsibility

- `IVectorStore` covers the lifecycle of a vector set: initialize the store, save the vectors of one index, load them back and list stored sets.
- `SaveVectorsAsync` is atomic and idempotent: implementations replace a previously stored set with the same index key, so a partially written set is never readable.
- `StoredVectorSet` is the loaded shape: the reconstructed `VectorizeResult` plus the time it was written.
- `StoredVectorSetSummary` is the listing shape: index key, model, vector count, dimensions and timestamp.
- `VectorStoreOptions` binds the `Persistence:Vectorize` section and controls the `Enabled` flag, provider identifier, connection string and provider-specific settings.
- `VectorStoreProviders` owns the `sqlite` and `qdrant` provider identifiers.

## Notes

- The contract depends on the vectorization domain only, so a store never has to know how vectors were produced.
- Every module owns its own store and its own database file. Vectors are never written into the same database as code indexes, repository snapshots or graphs.
- A Qdrant implementation can use collections, points, payloads and versioned replacement internally without exposing those concepts through `IVectorStore`.
