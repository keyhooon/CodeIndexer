# CodeRepository.FileSystem

File system implementation of the repository contract. It indexes whatever a directory tree contains and is the natural choice for repositories that are not tracked by git, for generated workspaces or for scanning a tool directory that git already excludes.

## Responsibility

- `FileSystemRepositoryProvider` walks `RepositoryLocation.Location`, skipping directory names listed in `RepositoryOptions.ExcludedDirectories` at any depth.
- Directory symbolic links are skipped so that links pointing back to an ancestor cannot create a cycle, and the walk is iterative so deep trees cannot overflow the stack.
- Listing is ordered with ordinal comparison and keeps paths relative to the repository root using forward slashes, which makes results deterministic and portable. Each entry carries the detected language and the file size when it can be read.
- `FileSystemRepository` serves content with `ReadFileAsync`, so files are read only when an analyzer asks for them.
- The session exposes a `RepositorySnapshot` with a `RepositoryIdentity` and a working tree `RepositoryRevision` that carries no object id, because a directory tree has no version control state.

## Registration

```csharp
services.AddRepository(configuration).AddFileSystem(configuration);
```

## Notes

- The directory must exist. A missing location throws `DirectoryNotFoundException` instead of producing an empty index, because an empty index is indistinguishable from a genuinely empty repository.
- Only the excluded directory names are skipped. Unreadable files and directories surface as exceptions; the provider never silently drops content.
