# CodeIndexer.Agent.Abstractions

Shared contracts and read-only tooling for the agentic semantic blocks.

- `ISemanticNodeIndexer` produces the semantic nodes (entities with descriptions) for a syntax index.
- `ISemanticGraphIndexer` enriches a semantic index with semantic edges (relationships and groups).
- `ISemanticContextSearch` gives an agent read-only access to a compatible prior semantic index and its vectors.
- `SemanticAgentTools` exposes `read_source`, `list_entities`, `graph_neighbors`, `list_prior_semantics` and
  `search_semantics` over one combined syntax and semantic graph.
- `SemanticAgentOptions`, `SemanticAgentTelemetry` and `SemanticAgentJson` hold shared configuration, telemetry and
  JSON parsing helpers.
- `AddSemanticNodes(configuration)` and `AddSemanticEdges(configuration)` return fluent builders whose `AddAgent`
  extension (in `CodeVectorize.Semantic` and `CodeGraph.Semantic`) registers the concrete indexer.

The concrete blocks live in `CodeVectorize.Semantic` (semantic nodes) and `CodeGraph.Semantic` (semantic edges).
