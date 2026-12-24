// Facade implementation over the repository module.

using CodeIndexer.Blocks.Abstractions;
using CodeRepository.Abstractions;
using CodeRepository.Domain;
using CodeRepository.Persistence.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CodeRepository.Blocks;

/// <summary>
/// Facade over <see cref="IRepositoryProvider"/> and the optional repository store. Opening is delegated to the
/// configured provider, and snapshots are persisted only when an <see cref="IRepositoryStore"/> is registered.
/// </summary>
public sealed class RepositoryBlock(
    IRepositoryProvider provider,
    IServiceProvider services,
    ILogger<RepositoryBlock> logger) : IRepositoryBlock
{
    /// <inheritdoc />
    public string Name => "repository";

    /// <inheritdoc />
    public Task<IRepository> OpenAsync(RepositoryLocation location, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(location);
        return provider.OpenAsync(location, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<RepositoryCapture> CaptureAsync(RepositoryLocation location,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(location);
        var repository = await provider.OpenAsync(location, cancellationToken).ConfigureAwait(false);
        var snapshotId = await SaveSnapshotAsync(repository.Snapshot, cancellationToken).ConfigureAwait(false);
        logger.LogInformation("Captured repository {RepositoryName} with snapshot {SnapshotId}",
            repository.Snapshot.Identity.Name, snapshotId);
        return new RepositoryCapture(repository.Snapshot, snapshotId);
    }

    /// <inheritdoc />
    public async Task<string?> SaveSnapshotAsync(RepositorySnapshot snapshot,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var store = services.GetService<IRepositoryStore>();
        if (store is null)
            return null;
        var snapshotId = await store.SaveSnapshotAsync(snapshot, cancellationToken).ConfigureAwait(false);
        logger.LogInformation("Stored repository snapshot {SnapshotId} for {RepositoryName}",
            snapshotId, snapshot.Identity.Name);
        return snapshotId;
    }

    /// <inheritdoc />
    public Task<RepositoryCapture> ExecuteAsync(RepositoryLocation input,
        CancellationToken cancellationToken = default) => CaptureAsync(input, cancellationToken);

    /// <inheritdoc />
    public async Task<BlockContext> ExecuteAsync(BlockContext context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        var capture = await CaptureAsync(context.Location, cancellationToken).ConfigureAwait(false);
        context.Snapshot = capture.Snapshot;
        context.SnapshotId = capture.SnapshotId;
        return context;
    }
}
