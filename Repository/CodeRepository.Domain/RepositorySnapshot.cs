// Domain model for the result of opening a repository.

namespace CodeRepository.Domain;

/// <summary>
/// Immutable description of the repository state a provider opened: identity, revision and file inventory.
/// The snapshot contains no content, which keeps it cheap to build and easy to store or compare.
/// </summary>
/// <param name="Identity">Identity of the repository that was opened.</param>
/// <param name="Revision">Revision the snapshot represents.</param>
/// <param name="Files">Files that belong to the repository, ordered by path using ordinal comparison.</param>
/// <param name="CapturedAtUtc">Time the snapshot was produced, in UTC.</param>
public sealed record RepositorySnapshot(
    RepositoryIdentity Identity,
    RepositoryRevision Revision,
    IReadOnlyList<RepositoryFileEntry> Files,
    DateTimeOffset CapturedAtUtc);
