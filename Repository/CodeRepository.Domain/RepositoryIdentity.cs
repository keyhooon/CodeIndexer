// Domain model identifying a repository.

namespace CodeRepository.Domain;

/// <summary>
/// Identity of a repository as a domain concept: what it is called, where it can be found, which technology
/// reads it and which branch is its default.
/// </summary>
/// <param name="Name">Short repository name, usually the root directory name.</param>
/// <param name="Location">Absolute path of the repository that was opened, or the clone path for a remote.</param>
/// <param name="Provider">Technology that read the repository.</param>
/// <param name="DefaultBranch">
/// Branch the repository currently points at, when the provider can resolve one. Repositories in a detached
/// state or without commits report <see langword="null"/>.
/// </param>
public sealed record RepositoryIdentity(
    string Name,
    string Location,
    RepositoryProviderKind Provider,
    string? DefaultBranch = null);
