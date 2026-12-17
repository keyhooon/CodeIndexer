# CodeVectorize.Semantic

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
