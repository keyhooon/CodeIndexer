# CodeVectorize.Semantic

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
services.Configure<CodeVectorizeOptions>(configuration.GetSection(CodeVectorizeOptions.SectionName));
services.AddSemanticCodeVectorizer();                 // host registers the embedding service separately
// or
services.AddSemanticCodeVectorizer(embeddingService); // ready service instance
// or
services.AddSemanticCodeVectorizer(provider => CreateEmbeddingService(provider)); // lazy factory
```

The embedding service is deliberately injected by the host, so credentials, endpoints and model choice stay out of the indexer.

## Notes

- Only `Microsoft.SemanticKernel.Abstractions` is referenced. The embedding interfaces are marked experimental in Semantic Kernel 1.16.0, so `SKEXP0001` is suppressed deliberately, and `Microsoft.SemanticKernel.Core` stays out of the dependency graph because that package carries a published advisory in the same version.
- The vectorizer produces vectors only. Persisting them is the responsibility of `CodeVectorize.Persistence.Sqlite`, which stores them in the vectorization module's own database.
