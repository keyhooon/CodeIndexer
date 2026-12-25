# CodeGraph.Blocks

Graph module block. A facade over `CodeGraphProjector` and the optional `IGraphStore`.

## Responsibility

- `GraphBlock` implements `IGraphBlock`: `ProjectAsync` projects a syntax index, or a syntax index combined with its semantic index, into a graph and stores it when a graph store is registered.
- `SemanticEdgeBlock` implements `ISemanticEdgeBlock`: it runs the agentic semantic-graph indexer over existing semantic nodes, persists the enriched semantic index, re-projects the combined graph and re-embeds the semantic index so graph and vector sets stay at the same version.
- `SaveAsync` persists a graph on its own, and `ExecuteAsync(GraphProjectionRequest)` picks the syntax or combined projection based on whether a semantic index is supplied.
- Projection stays pure domain logic; the block only adds the optional persistence step and logging.
- `AddGraph` registers the graph facade and `AddSemanticEdges` registers the agentic edge block on the block layer builder.

## Notes

- A graph store must be registered separately (for example `AddGraph(configuration).AddSqlite(configuration)`).
- The semantic edge block needs an `ISemanticGraphIndexer` (for example `AddSemanticEdges(configuration).AddAgent(configuration)`) and, for embedding, an `ISemanticVectorizer`.
- The block never changes the graph module; the dependency points one way, from this project to the module.
