# CodeVectorize.Persistence.Qdrant

Qdrant implementation of the vectorization module persistence contract. It stores vector sets as Qdrant points with payload metadata and keeps one small metadata collection for the active version of each index.

## Responsibility

- Implements `IVectorStore` from `CodeVectorize.Persistence.Abstractions` against the vectorization domain.
- Owns the Qdrant collection layout, point IDs, payload fields and logical replacement behavior.
- Registers itself with the fluent `AddQdrant` extension on `IVectorStoreBuilder` (low-level [`ServiceCollectionExtensions.AddQdrantVectorStore()`](ServiceCollectionExtensions.cs)).

## Storage model

- Qdrant requires a fixed vector size per collection, so vector points are stored in collections named `<prefix>_d<dimensions>`.
- A collection named `<prefix>_metadata` stores one metadata point per index. Its payload contains the active version, model, vector count, dimensions, repository metadata and timestamps.
- Each vector point stores the vector values plus payload fields for `indexId`, `version`, `ordinal`, entity identity, file path, model and repository metadata.
- Point IDs are deterministic UUIDs derived from the index key, version and ordinal. The metadata point ID is derived from the index key.

## Save semantics

`SaveVectorsAsync` writes a new version of all vector points first and moves the metadata point to that version only after every batch has been accepted. Readers filter by the active version, so an interrupted save leaves the previous complete set visible. Inactive points are removed after the metadata switch as a best-effort cleanup.

## Configuration

Options are bound from the `Persistence:Vectorize` section:

- `Enabled`: hosts decide whether to register the store at all.
- `Provider`: must be `qdrant`, matching `VectorStoreProviders.Qdrant`.
- `ConnectionString`: Qdrant gRPC endpoint, normally `http://localhost:6334` locally or an HTTPS endpoint for a hosted deployment.
- `ApiKey`: optional Qdrant API key.
- `CollectionPrefix`: prefix for this module's collections. The default is `code_vectors`.
- `Distance`: `Cosine`, `Dot`, `Euclid` or `Manhattan`. The default is `Cosine`.

```json
{
  "Persistence": {
    "Vectorize": {
      "Enabled": true,
      "Provider": "qdrant",
      "ConnectionString": "http://localhost:6334",
      "ApiKey": "",
      "CollectionPrefix": "code_vectors",
      "Distance": "Cosine"
    }
  }
}
```

The store does not write vectors into the core, repository or graph databases. Each module keeps its own persistence boundary.
