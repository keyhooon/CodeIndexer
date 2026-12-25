# CodeIndexer.Blocks.Abstractions

Block layer contract. It defines the unit-of-work block model and the per-module facade interfaces that sit above the existing module projects.

## Responsibility

- `IWorkBlock` is the common marker (`Name`), and `IWorkBlock<TInput, TOutput>` adds a single `ExecuteAsync` operation, so every block is one composable unit of work.
- `BlockContext` carries the shared state between blocks in a run (`Location`, `Snapshot`, `SnapshotId`, `Syntax`, `IndexId`, `Semantic`, `Vectors`, `Graph`), mirroring the worker's pipeline context.
- `IRepositoryBlock`, `IIndexingBlock`, `IGraphBlock` and `IVectorizeBlock` are the module facades. Each wraps the module's existing contracts and returns a result record (`RepositoryCapture`, `IndexedCode`, `ProjectedGraph`, `VectorizedSemantic`) that pairs the produced value with the key the other modules join it on.
- `ISyntaxGraphBlock` is the deterministic syntax-graph facade: it maps a Roslyn `CodeIndex` to the syntax-only graph.
- `ISemanticNodeBlock` and `ISemanticEdgeBlock` are the agentic facades: the node block rewrites and embeds the semantic nodes, and the edge block completes the semantic relationships and groups, re-projects the combined graph and re-embeds the semantic index. Both read the combined graph and prior vectors through the shared agent tools.
- `IBlockStep` is implemented by every facade so it can be chained in a `BlockPipeline`. `BlockPipeline` runs steps in order over one `BlockContext` and reports each step's lifecycle to an optional observer.
- `IBlocksBuilder` and `AddBlocks` start the fluent registration that each module block extends (`AddRepository`, `AddIndexing`, `AddSyntaxGraph`, `AddGraph`, `AddSemanticNodes`, `AddSemanticEdges`, `AddVectorize`).

## Layering

The dependency points one way: block projects reference the existing modules, and no existing module or host references a block project. A block is therefore an optional higher layer, not a change to the modules it wraps.

The underlying module services are registered separately by each module's own entry point (for example `AddRepository`/`AddGit` on `IServiceCollection`). The block registration only adds the facade on top.
