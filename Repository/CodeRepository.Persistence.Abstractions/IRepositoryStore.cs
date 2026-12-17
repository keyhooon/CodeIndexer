// Contract for persisting and reloading repository snapshots.

using CodeRepository.Domain;

namespace CodeRepository.Persistence.Abstractions;

/// <summary>
/// Stores repository snapshots. Implementations own the schema and the transaction boundaries, while callers only
/// decide what to persist and what to read back. This store is the repository module's own database; code indexes,
/// graphs and vectors are stored by the modules that own them.
/// </summary>
public interface IRepositoryStore
{
    /// <summary>
    /// Prepares the store, for example by creating the schema. The call is idempotent, and implementations are
    /// expected to initialize lazily as well so a host that skips this call still works.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task InitializeAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Writes the snapshot, replacing any previously stored snapshot with the same key. Implementations must treat
    /// the operation as atomic so a partially written snapshot is never readable.
    /// </summary>
    /// <param name="snapshot">Snapshot to persist.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The deterministic key the snapshot was stored under.</returns>
    Task<string> SaveSnapshotAsync(RepositorySnapshot snapshot, CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads a stored snapshot.
    /// </summary>
    /// <param name="snapshotId">Key returned by <see cref="SaveSnapshotAsync"/>.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The stored snapshot, or <see langword="null"/> when the key is unknown.</returns>
    Task<StoredRepositorySnapshot?> LoadSnapshotAsync(string snapshotId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists stored snapshots, newest first, optionally restricted to a repository name.
    /// </summary>
    /// <param name="repositoryName">Repository name filter, or <see langword="null"/> for every repository.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Summaries of stored snapshots.</returns>
    Task<IReadOnlyList<StoredRepositorySnapshotSummary>> ListSnapshotsAsync(string? repositoryName = null,
        CancellationToken cancellationToken = default);
}
