# CodeVectorize.Blocks

Vectorization module block. A facade over `ISemanticVectorizer`, the optional `ICodeVectorizer` and the optional `IVectorStore`.

## Responsibility

- `VectorizeBlock` implements `IVectorizeBlock`: `VectorizeAsync` embeds a semantic index and stores the vectors when a vector store is registered, under the `semantic:` key derived from the index key.
- `SemanticNodeBlock` implements `ISemanticNodeBlock`: it runs the agentic semantic-node indexer, persists the semantic index when a semantic index store is registered, embeds the produced nodes and stores the vectors when a vector store is registered.
- `VectorizeCodeAsync` embeds a code index through `ICodeVectorizer`, and `SaveAsync` persists a vector result on its own.
- Persistence is optional: when no `IVectorStore` is registered, the block still returns the vectors and their derived key.
- `AddVectorize` registers the vectorization facade and `AddSemanticNodes` registers the agentic node block on the block layer builder.

## Notes

- The vectorizer must be registered separately (for example `AddSemanticVectorizer(configuration).AddOllama(configuration)`).
- The semantic node block needs an `ISemanticNodeIndexer` (for example `AddSemanticNodes(configuration).AddAgent(configuration)`).
- The block never changes the vectorization module; the dependency points one way, from this project to the module.
