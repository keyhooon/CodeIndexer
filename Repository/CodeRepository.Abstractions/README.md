# CodeRepository.Abstractions

Repository access contract. Providers implement it, the indexer consumes it, and no code above this layer needs to know where repository content comes from.

## Responsibility

The contract is deliberately small and streaming friendly:

- `IRepositoryProvider.OpenAsync` turns a `RepositoryLocation` into an `IRepository`.
- `IRepository` exposes a `RepositorySnapshot` built once and serves content with `ReadFileAsync` on demand, so large repositories are never read into memory during listing.
- `RepositoryLocation` carries the location and an optional revision, letting a provider decide whether it is looking at a working tree or a pinned snapshot.
- `RepositorySnapshot` comes from `CodeRepository.Domain` and carries the identity, revision and file inventory, so the contract layer never duplicates the domain model.
- `RepositoryOptions` binds the `Repository` configuration section; providers read only the settings that apply to them.
- `RepositoryProviders` holds the canonical provider names used by configuration and dependency injection.

## Implementing a provider

1. Reference this project and `CodeRepository.Domain`, which owns the snapshot types and the language vocabulary.
2. Implement `IRepository` as an internal type so consumers only depend on the contract.
3. Register the provider through an `AddXRepositoryProvider()` extension that also calls `AddOptions<RepositoryOptions>()`.
4. Map your own provider vocabulary onto `RepositoryProviderKind` and `RepositoryRevisionKind`, normalize paths to forward slashes, keep listing ordered with ordinal comparison, and honour the cancellation token during listing and reads.

## Notes

- Providers own their failure model. A repository that does not exist throws instead of silently yielding an empty index, and a revision that cannot be resolved fails rather than falling back to a different snapshot.
- `RepositoryOptions.Revision` is optional. The file system provider reports a working tree revision without an object id, while the git provider reports the resolved commit together with the kind of reference it came from.
