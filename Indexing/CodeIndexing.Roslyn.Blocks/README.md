# CodeIndexing.Roslyn.Blocks

Roslyn indexing block. The deterministic block that maps the Roslyn `CodeIndex` to the syntax-only graph.

## Responsibility

- `SyntaxGraphBlock` implements `ISyntaxGraphBlock`: `ProjectAsync` projects a `CodeIndex` into a syntax-only `CodeGraph` through `CodeGraphProjector.ToGraph(index)` and stores it when an `IGraphStore` is registered.
- When a syntax-only graph for the same index (same repository descriptor and index creation time) is already stored, the block reuses it instead of writing it again; a stored graph that already carries semantic data is re-projected so the syntax pass keeps its syntax-only contract.
- Projection stays pure domain logic; the block only adds the optional persistence step and logging.
- `AddSyntaxGraph` registers the block on the block layer builder.

## Notes

- This is the first graph pass. The agentic semantic blocks (`ISemanticNodeBlock`, `ISemanticEdgeBlock`) enrich the graph afterwards.
- A graph store must be registered separately (for example `AddGraph(configuration).AddSqlite(configuration)`).
- The block never changes the Roslyn module; the dependency points one way, from this project to the modules.
