// Input for a provider describing which repository, and optionally which revision, to open.

namespace CodeRepository.Abstractions;

/// <summary>
/// Identifies the repository a caller wants to index. Providers decide whether the location is a
/// local path or a remote reference, and whether <see cref="Revision"/> pins a snapshot.
/// </summary>
/// <param name="Location">Absolute or relative path for local providers, or a cloneable reference for remotes.</param>
/// <param name="Revision">Provider specific revision to pin, for example a commit SHA, tag or branch.</param>
public sealed record RepositoryLocation(string Location, string? Revision = null);
