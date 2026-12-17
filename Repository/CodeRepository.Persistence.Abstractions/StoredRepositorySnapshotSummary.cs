// Lightweight description of a stored repository snapshot.

using CodeRepository.Domain;

namespace CodeRepository.Persistence.Abstractions;

/// <summary>
/// Summary of a stored snapshot, returned by listing without materializing every file entry. It is what a host
/// needs to report which repository states have been seen and when.
/// </summary>
/// <param name="Id">Deterministic snapshot key produced by <see cref="RepositorySnapshotKeys.ForSnapshot"/>.</param>
/// <param name="Identity">Identity of the repository the snapshot was captured from.</param>
/// <param name="Revision">Revision the snapshot represents.</param>
/// <param name="CapturedAtUtc">Time the snapshot itself was produced, in UTC.</param>
/// <param name="StoredAtUtc">Time the snapshot was written to the store, in UTC, or last refreshed.</param>
/// <param name="FileCount">Number of files in the snapshot.</param>
/// <param name="TotalSizeInBytes">
/// Sum of the sizes the provider could report. Files whose size is unknown contribute nothing.
/// </param>
public sealed record StoredRepositorySnapshotSummary(
    string Id,
    RepositoryIdentity Identity,
    RepositoryRevision Revision,
    DateTimeOffset CapturedAtUtc,
    DateTimeOffset StoredAtUtc,
    int FileCount,
    long TotalSizeInBytes);
