# CodeVectorize.Abstractions

Vectorization contract. It describes how a vectorizer turns a code index into vectors and which entities are in scope, without depending on Semantic Kernel, OpenAI or any other embedding provider. The vector models themselves live in `CodeVectorize.Domain`.

## Responsibility

- `ICodeVectorizer.VectorizeAsync` accepts a `CodeIndex` and returns `VectorizeResult` from `CodeVectorize.Domain`, so a vectorizer never needs access to a repository, a provider or an analyzer.
- `CodeVectorizeOptions` binds the `CodeVectorize` configuration section and controls the `Enabled` flag, model identifier, batching, document truncation, entity cap and namespace inclusion.
- `CodeVectorSelection` owns which entities are embedded: namespaces excluded by default, blank names ignored, ordered by entity id for deterministic runs.

## Why selection lives here

Every implementation of `ICodeVectorizer` embeds the same set of entities. Sharing the rule in the contract project keeps vector stores consistent when a host swaps providers, and it keeps provider specific projects free of indexing policy.

## Usage

```csharp
services.Configure<CodeVectorizeOptions>(configuration.GetSection(CodeVectorizeOptions.SectionName));
services.AddSemanticCodeVectorizer();

var result = await vectorizer.VectorizeAsync(index, cancellationToken);
var vectors = result.Vectors; // CodeVector from CodeVectorize.Domain
```
