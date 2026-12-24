# CodeRepository.Git

Git implementation of the repository contract. It is the provider to choose when the index must reflect the repository as git sees it: tracked content, a specific commit, tag or branch, and optional untracked files.

## Responsibility

- `GitRepositoryProvider` accepts either a local repository path or a cloneable reference such as an `https`, `ssh`, `git` or `file` URL.
- Remote references are cloned into `RepositoryOptions.CloneDirectory`, and an existing clone is fetched instead of cloned again. Clone directory names are derived from the last path segment of the reference.
- Without a revision the working tree is indexed: `git ls-files` lists tracked files and, when `RepositoryOptions.IncludeUntrackedFiles` is enabled, `git ls-files --others --exclude-standard` adds untracked files that are not ignored. Sizes come from the file system when they can be read.
- With a revision the snapshot is indexed: the revision is pinned with `rev-parse --verify`, listing uses `git ls-tree -r -l` so blob sizes are known without reading content, and content is read with `git show <revision>:<path>`. A revision that cannot be resolved fails instead of silently indexing `HEAD`.
- The snapshot reports a `RepositoryRevision`: `rev-parse --symbolic-full-name` classifies a tag, local or remote branch or a raw commit id, while a working tree additionally carries the commit it is based on.
- The identity reports the branch `HEAD` points at through `symbolic-ref --short -q HEAD`, or `null` when the repository is detached or has no commits.
- A repository without commits is still indexable because the provider falls back to the working tree and reports a working tree revision without an object id.
- `GitCommandException` carries the executed command and standard error, so failures are actionable without re-running git by hand.

## Configuration

```json
{
  "Repository": {
    "Provider": "git",
    "Location": "https://github.com/owner/repo.git",
    "Revision": "main",
    "CloneDirectory": "repositories",
    "IncludeUntrackedFiles": false
  }
}
```

## Registration

```csharp
services.AddRepository(configuration).AddGit(configuration);
```

## Notes

- The provider shells out to the `git` executable, so git must be installed and available on `PATH`. This keeps credentials, hooks and repository formats identical to a developer's git installation.
- Arguments are passed through `ProcessStartInfo.ArgumentList`, so paths and revisions containing spaces are quoted by the runtime.
- Directory symbolic links and exclusion settings are not applied here; git decides what belongs to the repository.
