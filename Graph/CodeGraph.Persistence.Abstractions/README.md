# CodeGraph.Persistence.Abstractions

Persistence contract of the graph module. It defines how a host stores and reloads projected graphs, without prescribing a database engine and without touching the stores of the other modules.

## Responsibility

- `IGraphStore` covers the whole lifecycle of a graph: initialize the store, save a graph under an identifier, load it back and list stored summaries.
- `SaveGraphAsync` is atomic and idempotent: implementations replace a previously stored graph with the same key inside one transaction, so a partially written graph is never readable.
- `StoredGraph` is the loaded shape: the reconstructed `CodeGraph` plus the time it was written.
- `StoredGraphSummary` is the listing shape. It reports node, edge and resolved edge counts without materializing the graph.
- `GraphStoreOptions` binds the `Persistence:Graph` section and controls the `Enabled` flag, provider identifier, connection string and the Neo4j credentials and database name.
- `GraphStoreProviders` names the providers: `sqlite` (`CodeGraph.Persistence.Sqlite`) and `neo4j` (`CodeGraph.Persistence.Neo4j`).

## Contract expectations for implementations

1. `InitializeAsync` is idempotent and safe to call concurrently, and implementations should also initialize lazily on first use.
2. Saving must not lose the distinction between resolved and unresolved edges, because unresolved edges are part of the graph model.
3. Loading must reproduce nodes and edges in the order they were projected.
4. Loading must reproduce the repository descriptor and creation time of the source index, so a graph stays self describing.

## Notes

- The contract depends on the graph domain only, so the module never has to reference the core, the repository module or the vector module.
- Graphs are stored in the graph module's own database, never next to code indexes, repository snapshots or vectors.
- The identifier a graph is stored under is chosen by the caller, which is what lets the host store a graph under the key of the index it was projected from without the graph module knowing how that key is produced.
