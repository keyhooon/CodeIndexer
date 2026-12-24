# CodeIndexing.Abstractions

Indexing contract of the indexing module. This project is what downstream consumers reference when they need repository data: it exposes the entry point without dragging in Roslyn, git or a specific repository layout.

## Responsibility

- `ICodeIndexer.IndexAsync` accepts a `RepositoryLocation` and returns a `CodeIndex` from `CodeIndexer.Domain`.
- `ISemanticCodeIndexer.IndexAsync` takes a repository location and syntax index and produces a separate `SemanticIndex`; `CodeIndexing.Agent` supplies the agent implementation.
- The contract keeps two implementation decisions out of the consumer: which repository provider supplies the files, and which analyzer turns them into entities and relationships.
- Because the result is the central domain model, consumers can project it into a graph with `CodeGraphProjector`, vectorize it through `ICodeVectorizer`, or store it as is.

## Usage

```csharp
services.AddRepository(configuration).AddGit(configuration);
services.AddIndexing(configuration).AddRoslyn(configuration);

var index = await indexer.IndexAsync(new RepositoryLocation("/path/to/repo"), cancellationToken);
```

## Notes

- The interface carries no provider specific types, so hosts are free to swap providers per environment and select analyzers per language.
- `CodeIndex` already contains the repository descriptor, so consumers can attribute results to a provider and revision without extra bookkeeping.
