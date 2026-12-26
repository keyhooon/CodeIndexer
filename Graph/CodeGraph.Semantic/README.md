# CodeGraph.Semantic

`AgentSemanticGraphIndexer` implements `ISemanticGraphIndexer` and completes the semantic edges of the combined graph.
It takes a semantic index whose semantic nodes already exist (produced by the node block) and infers the
relationships, groups and group memberships between them.

For each semantic file the agent receives the file's semantic entities and has read-only tools for the combined
graph (`graph_neighbors`), the semantic context (`list_prior_semantics`) and prior semantic vectors
(`search_semantics`). It returns JSON with `relationships` and `groups` arrays that reference exact semantic entity
IDs. Invalid references and unknown members are rejected explicitly. Relationships, groups and memberships already
present in the supplied semantic index are kept, and a group the agent re-emits is merged into the existing group
with the same id or name instead of being rejected, so edges accumulate across iterations.

The edge block runs after the node block and before the combined graph is projected, so the projected graph contains
the inferred semantic edges. It can be run repeatedly; each run starts from the relationships and groups carried
forward by the node block, sees them through the combined graph and prior semantic search, and adds or refines
edges on top.

Register it with the fluent pattern:

```csharp
services.AddSemanticEdges(configuration).AddAgent(configuration);
```

The block facade that persists the enriched index, re-projects the combined graph and re-embeds the semantic index
lives in `CodeGraph.Blocks` (`SemanticEdgeBlock`).
