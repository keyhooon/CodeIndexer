// Full materialized content of a stored repository snapshot.

using CodeRepository.Domain;

namespace CodeRepository.Persistence.Abstractions;

/// <summary>
/// Snapshot read back from the repository store. It carries the full domain snapshot, so a consumer can inspect
/// the identity, revision and file inventory without opening the repository again.
/// </summary>
/// <param name="Id">Deterministic snapshot key produced by <see cref="RepositorySnapshotKeys.ForSnapshot"/>.</param>
/// <param name="Snapshot">Reconstructed repository snapshot.</param>
/// <param name="StoredAtUtc">Time the snapshot was written to the store, in UTC, or last refreshed.</param>
public sealed record StoredRepositorySnapshot(string Id, RepositorySnapshot Snapshot, DateTimeOffset StoredAtUtc);
