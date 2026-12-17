# CodeIndexing.Roslyn

Roslyn indexing composition. It wires a repository provider together with the Roslyn analyzer and implements `ICodeIndexer`, which is the type other projects resolve from dependency injection.

## Responsibility

- `RoslynCodeIndexer` opens the repository through `IRepositoryProvider`, reads each supported file lazily, analyzes it with `ICodeAnalyzer` and aggregates everything into one `CodeIndex`.
- Files that no analyzer supports are reported with empty collections, so the index always describes the complete file inventory of the repository.
- Relationships are aggregated on the index while staying attributed to their source file through `SourceId`, which keeps the flat index consistent with the file level model.
- The repository descriptor is filled with the resolved provider, root path and revision, so downstream consumers can attribute results to a specific snapshot.

## Registration

```csharp
services.Configure<RepositoryOptions>(configuration.GetSection(RepositoryOptions.SectionName));
services.AddGitRepositoryProvider();   // or AddFileSystemRepositoryProvider()
services.AddRoslynCodeIndexing();
```

The provider is selected by the host instead of being hard coded here, which keeps the composition visible and allows swapping it per environment.

## Notes

- Files are processed sequentially. Analyzers are CPU bound, repository sessions are not guaranteed to be thread safe, and deterministic ordering makes indexing results comparable between runs.
- The indexer does not fetch anything else: no compilation, no restore and no project evaluation, so it works on repositories that do not build.
