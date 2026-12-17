# CodeGraph.Domain

Domain of the graph module. It owns the graph model that a code index is projected into and depends only on the core domain, so the graph module and the core can evolve independently.

## Responsibility

- `CodeGraph` is the projected graph: the repository descriptor and creation time of the source index plus the nodes and edges derived from it.
- `CodeGraphNode` is one entity of the index, carrying its id, kind, label, file path and line.
- `CodeGraphEdge` is one relationship of the index. Edges whose target could not be resolved are kept with `IsResolved` set to `false`, so consumers can decide whether to drop, display or resolve them later.
- `CodeGraphProjector.ToGraph` is pure domain logic: it reads the central code model and produces the graph model without touching any storage. Relationship targets are resolved by simple name only when exactly one entity carries that name.

## Notes

- The core domain knows nothing about graphs; this module depends on it, never the reverse.
- Persistence of graphs lives in `CodeGraph.Persistence.Sqlite`, in the graph module's own database.
