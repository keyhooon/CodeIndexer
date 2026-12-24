// Facade over the repository module.

using CodeRepository.Abstractions;
using CodeRepository.Domain;

namespace CodeIndexer.Blocks.Abstractions;

/// <summary>
/// Facade over the repository module: opens a repository location, exposes its snapshot and optionally stores the
/// snapshot when a repository store is registered.
/// </summary>
public interface IRepositoryBlock : IWorkBlock<RepositoryLocation, RepositoryCapture>, IBlockStep
{
    /// <summary>Opens the repository described by <paramref name="location"/>.</summary>
    /// <param name="location">Location and optional revision to open.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>An open repository session.</returns>
    Task<IRepository> OpenAsync(RepositoryLocation location, CancellationToken cancellationToken = default);

    /// <summary>
    /// Opens the repository and, when a repository store is registered, saves its snapshot.
    /// </summary>
    /// <param name="location">Location and optional revision to open.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The captured snapshot and its store key, when persisted.</returns>
    Task<RepositoryCapture> CaptureAsync(RepositoryLocation location, CancellationToken cancellationToken = default);

    /// <summary>
    /// Saves a snapshot when a repository store is registered.
    /// </summary>
    /// <param name="snapshot">Snapshot to persist.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The store key of the snapshot, or <see langword="null"/> when no store is registered.</returns>
    Task<string?> SaveSnapshotAsync(RepositorySnapshot snapshot, CancellationToken cancellationToken = default);
}
