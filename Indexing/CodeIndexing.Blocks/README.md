# CodeIndexing.Blocks

Indexing module block. A facade over `ICodeIndexer`, the optional `ISemanticCodeIndexer` and the core index stores.

## Responsibility

- `IndexingBlock` implements `IIndexingBlock`: `IndexAsync` runs the indexer, persists the index when `ICodeIndexStore` is registered, and returns the index together with its key.
- When the repository is pinned to a revision and an index for that exact state is already stored, the block reuses the stored index and skips the Roslyn pass; working tree snapshots are never reused because their files can change without changing the key.
- The key falls back to `CodeIndexKeys.ForIndex` when no store is registered, so the graph and vector modules always have a key to join on.
- `IndexSemanticAsync` runs the semantic indexer when registered, persists it when `ISemanticIndexStore` is registered, and otherwise loads the stored semantic index.
- `SemanticIndexingStep` (added through `BlockPipeline.AddSemanticIndexing(indexingBlock)`) runs that semantic pass against a `BlockContext`, so a following graph step projects the combined syntax and semantic graph.
- `AddIndexing` registers the block on the block layer builder.

## Notes

- The indexer must be registered separately (for example `AddIndexing(configuration).AddRoslyn(configuration)` and `AddSemanticIndexing(configuration).AddAgent(configuration)`).
- The block never changes the indexing module; the dependency points one way, from this project to the module.
