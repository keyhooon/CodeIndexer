# CodeVectorize.Domain

Domain of the vectorization module. It owns the models the module produces and has no dependencies, so the core domain never mentions vectors.

## Responsibility

- `CodeVector` is one embedding of one code entity: entity identity, display name, file path, values and the model that produced them.
- `VectorizeResult` is the aggregate of one run: repository metadata, model identifier, vectors in selection order and the source index creation time.

## Notes

- The module depends on the core domain when it reads entities to vectorize, but nothing in the core domain references this project.
- Repository metadata and timestamps keep a vector set self-describing without introducing Qdrant-specific types into the domain.
- Persistence of vectors lives in the vectorization module's own store, never in the core database.
