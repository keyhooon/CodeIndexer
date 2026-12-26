# CodeVectorize.Semantic

## Agentic semantic nodes

`AgentSemanticNodeIndexer` implements `ISemanticNodeIndexer`. It rewrites the semantic nodes — the descriptions
linked back to syntax nodes — for a syntax index. On a re-run it carries previously inferred relationships, groups
and memberships forward onto the fresh nodes (remapping prior entity ids to the entities that describe the same
source code) so the following edge pass can refine them instead of rebuilding them from scratch. The agent opens
the same repository revision as the syntax index, takes a source snapshot, and analyzes each file that has syntax
entities.

For each file the agent has the shared read-only tools from `CodeIndexer.Agent.Abstractions`: `read_source`,
`list_entities`, `graph_neighbors`, `list_prior_semantics` and `search_semantics`. `graph_neighbors` reads one
combined graph of syntax and prior semantic nodes, so on a re-run the agent sees the semantic nodes, relationships
and groups from the previous pass; `list_prior_semantics` also includes the prior entities. The agent returns JSON
with an `entities` array; `sourceEntityId` must be an
exact syntax entity id from the same file, and invalid output is rejected. The indexer records both the syntax and
source-content fingerprints and rejects a source file that changes during analysis.

Register it with the fluent pattern:

```csharp
services.AddSemanticNodes(configuration).AddAgent(configuration);
```

The block facade that also embeds the produced nodes lives in `CodeVectorize.Blocks` (`SemanticNodeBlock`).

## Semantic entities and groups with Ollama

`SemanticDocumentBuilder` turns each semantic entity's name, kind and properties, or a group's name and description, into text. `OllamaSemanticVectorizer` sends the texts to Ollama's `/api/embed` endpoint in batches. It embeds query text with the same configured model. Source relationships are not embedded. Vector entity IDs are the graph node IDs (`semantic:` or `semantic-group:`), while the vector set key is `semantic:` plus the source index ID, separate from the older syntax vector set.

The worker configures the local endpoint as `CodeVectorize:OllamaEndpoint` and model as `CodeVectorize:Model`. The semantic agent creates an index when enabled; otherwise a previously stored semantic index is required. To search after the worker saves its graph and vectors, set `CodeVectorize:SearchQuery`, for example:

```powershell
dotnet run --project Host/CodeIndexer.Worker -- --CodeVectorize:SearchQuery="order payment"
```

The worker logs matching graph nodes, their neighbors, and relationships. Search requires Qdrant and graph persistence. `SemanticGraphSearch.SearchAsync` also accepts a depth from zero to three and optional relationship kinds. Its graph traversal reads the stored graph and follows resolved edges in either direction. Existing semantic indexes must have a matching source fingerprint for their syntax links to resolve.

Semantic Kernel implementation of the vectorization contract. It embeds the entities selected by `CodeVectorize.Abstractions` and returns `CodeVector` values from `CodeVectorize.Domain` that can be joined back to code entities by id.

## Responsibility

- `SemanticCodeVectorizer` builds one deterministic text document per entity from kind, qualified name, file, modifiers, signature and line range, then sends documents to an `ITextEmbeddingGenerationService` in batches.
- Documents are built batch by batch, so memory stays proportional to `CodeVectorizeOptions.BatchSize` rather than to the entity count.
- Embeddings are joined back to entities by position, because providers return one embedding per input in request order.
- Documents are truncated to `CodeVectorizeOptions.MaxInputCharacters` so oversized signatures cannot exceed provider limits.

## Registration

```csharp
services.AddCodeVectorizer(configuration).AddSemantic(configuration); // host registers the embedding service separately
// or
services.AddCodeVectorizer(configuration).AddSemantic(configuration, embeddingService); // ready service instance
// or
services.AddCodeVectorizer(configuration).AddSemantic(configuration, provider => CreateEmbeddingService(provider)); // lazy factory
```

The embedding service is deliberately injected by the host, so credentials, endpoints and model choice stay out of the indexer.

## Notes

- Only `Microsoft.SemanticKernel.Abstractions` is referenced. The embedding interfaces are marked experimental in Semantic Kernel 1.16.0, so `SKEXP0001` is suppressed deliberately, and `Microsoft.SemanticKernel.Core` stays out of the dependency graph because that package carries a published advisory in the same version.
- The vectorizer produces vectors only. Persisting them is the responsibility of `CodeVectorize.Persistence.Sqlite`, which stores them in the vectorization module's own database.
