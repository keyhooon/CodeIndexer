# CodeRepository.Blocks

Repository module block. A facade over `IRepositoryProvider` and the optional `IRepositoryStore`.

## Responsibility

- `RepositoryBlock` implements `IRepositoryBlock`: `OpenAsync` delegates to the configured provider, `CaptureAsync` opens the repository and stores its snapshot when a store is registered, and `SaveSnapshotAsync` persists a snapshot on its own.
- Persistence is optional: when no `IRepositoryStore` is registered, the snapshot key is `null` and the block still returns the snapshot.
- `AddRepository` registers the block on the block layer builder.

## Notes

- The block never changes the repository module. It only reads the module's abstractions, so the module has no dependency on this project.
- The provider must be registered separately (for example `AddRepository(configuration).AddGit(configuration)`).
