# CodeRepository.Domain

Domain of the repository module. It describes what a repository is as a domain concept, independently of the technology that reads it.

## Responsibility

- `RepositoryIdentity` names the repository, points at the location that was opened and records which provider technology read it plus the branch it currently points at.
- `RepositoryRevision` describes the state a snapshot was captured from and whether it is a working tree, commit, branch or tag. The value always carries the resolved object id when one exists, so a working tree snapshot can still report the commit it is based on.
- `RepositoryFileEntry` is the domain view of a tracked file: repository relative path using forward slashes, detected language and optional size.
- `RepositorySnapshot` combines identity, revision, file inventory and capture time. It deliberately carries no content, which keeps snapshots cheap to build, compare and persist.
- `CodeLanguages` maps file extensions to language identifiers. It belongs to this module because it describes repository files, and the analysis module uses the same vocabulary when it decides which files it can analyze.

## Boundary with other layers

- Configuration vocabulary stays out of this project. `filesystem` and `git` are configuration strings owned by `CodeRepository.Abstractions`, which maps them to `RepositoryProviderKind`.
- Request shapes stay out of this project as well: a caller expresses intent with `RepositoryLocation`, while this layer describes what was actually opened.
- Content access stays out of this project because reading bytes is provider behaviour, not domain data.
- Nothing from the core module is referenced here. The repository module builds its own model and its own store, and the host is what ties the modules together.

## Notes

- The core domain (`CodeIndexer.Domain`) describes what was extracted from a repository. This domain describes the repository itself; the two are intentionally independent so neither has to know the other's concerns.
- Repository snapshots are persisted by `CodeRepository.Persistence.Sqlite` into their own database file, never into the database that holds code indexes, graphs or vectors.
