# CodeGraph.Semantic

`AgentSemanticGraphIndexer` implements `ISemanticGraphIndexer` and completes the semantic edges of the combined graph.
It takes a semantic index whose semantic nodes already exist (produced by the node block) and infers the
relationships, groups and group memberships between them.

For each semantic file the agent receives the file's semantic entities and has read-only tools for the combined
graph (`graph_neighbors`), the semantic context (`list_prior_semantics`) and prior semantic vectors
(`search_semantics`). It returns JSON with `relationships` and `groups` arrays that reference exact semantic entity
IDs. Invalid references, duplicate groups and unknown members are rejected explicitly.

The edge block runs after the node block and before the combined graph is projected, so the projected graph contains
the inferred semantic edges. It can be run repeatedly; each run reads the prior semantic graph and rewrites the
semantic edges.

Register it with the fluent pattern:

```csharp
services.AddSemanticEdges(configuration).AddAgent(configuration);
```

The block facade that persists the enriched index, re-projects the combined graph and re-embeds the semantic index
lives in `CodeGraph.Blocks` (`SemanticEdgeBlock`).
