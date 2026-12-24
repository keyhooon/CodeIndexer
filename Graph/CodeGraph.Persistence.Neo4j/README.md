# CodeGraph.Persistence.Neo4j

Neo4j implementation of the graph module persistence contract. It stores each projected graph as native Neo4j nodes and relationships, so the graph can be queried and traversed with Cypher.

## Responsibility

- Implements `IGraphStore` from `CodeGraph.Persistence.Abstractions` against the graph domain.
- Registers itself with the fluent `AddNeo4j` extension on `IGraphStoreBuilder` (low-level [`ServiceCollectionExtensions.AddNeo4jGraphStore()`](ServiceCollectionExtensions.cs)).

## Graph model in Neo4j

- `:CodeGraph` is one metadata node per stored graph: `graphId`, repository name, location, provider and revision, index creation time, store time and the node, edge and resolved edge counts.
- `:CodeEntity` is one node per graph node, additionally labelled with its kind (`:Class`, `:Method`, ...), with `graphId`, `entityId`, `kind`, `label`, `filePath`, `line` and `ordinal` properties.
- Relationships are typed with the edge kind (`:CALLS`, `:CONTAINS`, ...) and carry `graphId`, `targetName`, `kind`, `isResolved` and `ordinal`.
- Unresolved edges need two endpoints in Neo4j, so they point at an `:UnresolvedTarget` placeholder node keyed by `graphId` and target name. A load turns those back into edges with no target id, and placeholders are never returned as graph nodes.
- Every node and relationship carries `graphId`, so several indexes share one database without their entity ids colliding, and a save replaces only the graph it belongs to.

## Constraints and indexes

`InitializeAsync` creates, with `IF NOT EXISTS` guards:

- unique constraints on `:CodeGraph(graphId)`, `:CodeEntity(graphId, entityId)` and `:UnresolvedTarget(graphId, name)`;
- indexes on `:CodeEntity(graphId, label)` and `:CodeEntity(graphId, kind)`.

The statements use Neo4j 5 constraint and index syntax.

## Behavior

- `SaveGraphAsync` runs one write transaction: it deletes the previous snapshot of the graph with `DETACH DELETE` and recreates the metadata node, entity nodes, placeholder nodes and relationships. A failure rolls the whole save back.
- `LoadGraphAsync` reads the metadata node, entity nodes and relationships ordered by their `ordinal` property, and returns `null` for an unknown graph id.
- `ListGraphsAsync` reads the `:CodeGraph` metadata nodes newest first without touching entity nodes.

## Configuration

Options are bound from the `Persistence:Graph` section:

- `Enabled`: hosts decide whether to register the store at all.
- `Provider`: must be `neo4j`, matching `GraphStoreProviders.Neo4j`.
- `ConnectionString`: Bolt URI, for example `bolt://localhost:7687`.
- `Username` and `Password`: Neo4j credentials.
- `Database`: Neo4j database name, `neo4j` by default.

```json
{
  "Persistence": {
    "Graph": {
      "Enabled": true,
      "Provider": "neo4j",
      "ConnectionString": "bolt://localhost:7687",
      "Username": "neo4j",
      "Password": "secret",
      "Database": "neo4j"
    }
  }
}
```

## Notes

- The project depends on `CodeGraph.Persistence.Abstractions`, `Neo4j.Driver` and the options, DI and logging abstractions.
- The driver connects lazily, so a host that disables persistence never opens a connection.
- Labels and relationship types cannot be Cypher parameters, so kinds are sanitized to valid identifiers before they are used in query text; the original kind is always kept in the `kind` property.
- The store is registered as a singleton and implements `IAsyncDisposable`, so the container disposes the driver on shutdown.
