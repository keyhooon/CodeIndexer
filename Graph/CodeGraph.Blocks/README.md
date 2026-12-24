# CodeGraph.Blocks

Graph module block. A facade over `CodeGraphProjector` and the optional `IGraphStore`.

## Responsibility

- `GraphBlock` implements `IGraphBlock`: `ProjectAsync` projects a syntax index, or a syntax index combined with its semantic index, into a graph and stores it when a graph store is registered.
- `SaveAsync` persists a graph on its own, and `ExecuteAsync(GraphProjectionRequest)` picks the syntax or combined projection based on whether a semantic index is supplied.
- Projection stays pure domain logic; the block only adds the optional persistence step and logging.
- `AddGraph` registers the block on the block layer builder.

## Notes

- A graph store must be registered separately (for example `AddGraph(configuration).AddSqlite(configuration)`).
- The block never changes the graph module; the dependency points one way, from this project to the module.
