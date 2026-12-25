// Facade implementation over the indexing module.

using CodeIndexer.Blocks.Abstractions;
using CodeIndexer.Domain.Abstractions;
using CodeIndexer.Persistence.Abstractions;
using CodeIndexer.Semantic.Domain;
using CodeIndexer.Syntax.Domain;
using CodeIndexing.Abstractions;
using CodeRepository.Abstractions;
using CodeRepository.Domain;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CodeIndexing.Blocks;

/// <summary>
/// Facade over <see cref="ICodeIndexer"/>, the optional <see cref="ISemanticCodeIndexer"/> and the core index
/// stores. Indexes are persisted only when the corresponding store is registered, and the index key falls back to
/// <see cref="CodeIndexKeys.ForIndex"/> so the other modules always have a key to join on. When the repository is
/// pinned to a revision and an index for that exact state is already stored, the Roslyn pass is skipped and the
/// stored index is reused.
/// </summary>
public sealed class IndexingBlock(
    ICodeIndexer indexer,
    IServiceProvider services,
    ILogger<IndexingBlock> logger) : IIndexingBlock
{
    /// <inheritdoc />
    public string Name => "indexing";

    /// <inheritdoc />
    public Task<IndexedCode> IndexAsync(RepositoryLocation location,
        CancellationToken cancellationToken = default) =>
        IndexCoreAsync(location, snapshot: null, cancellationToken);

    /// <inheritdoc />
    public async Task<SemanticIndex?> IndexSemanticAsync(RepositoryLocation location, CodeIndex syntax, string indexId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(location);
        ArgumentNullException.ThrowIfNull(syntax);
        ArgumentException.ThrowIfNullOrWhiteSpace(indexId);

        var semanticIndexer = services.GetService<ISemanticCodeIndexer>();
        if (semanticIndexer is not null)
        {
            var semantic = await semanticIndexer.IndexAsync(location, syntax, cancellationToken).ConfigureAwait(false);
            await SaveSemanticAsync(semantic, cancellationToken).ConfigureAwait(false);
            logger.LogInformation("Semantic index contains {EntityCount} entities and {GroupCount} groups",
                semantic.EnumerateEntities().Count(), semantic.Groups?.Count ?? 0);
            return semantic;
        }

        var store = services.GetService<ISemanticIndexStore>();
        if (store is null)
            return null;
        var stored = await store.LoadAsync(indexId, cancellationToken).ConfigureAwait(false);
        return stored?.Index;
    }

    /// <inheritdoc />
    public async Task<string?> SaveSemanticAsync(SemanticIndex semantic,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(semantic);
        var store = services.GetService<ISemanticIndexStore>();
        return store is null
            ? null
            : await store.SaveIndexAsync(semantic, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public Task<IndexedCode> ExecuteAsync(RepositoryLocation input,
        CancellationToken cancellationToken = default) => IndexAsync(input, cancellationToken);

    /// <inheritdoc />
    public async Task<BlockContext> ExecuteAsync(BlockContext context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        var indexed = await IndexCoreAsync(context.Location, context.Snapshot, cancellationToken).ConfigureAwait(false);
        context.Syntax = indexed.Index;
        context.IndexId = indexed.IndexId;
        return context;
    }

    private async Task<IndexedCode> IndexCoreAsync(RepositoryLocation location, RepositorySnapshot? snapshot,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(location);
        var reusable = await TryLoadReusableAsync(location, snapshot, cancellationToken).ConfigureAwait(false);
        if (reusable is not null)
        {
            logger.LogInformation("Reused stored index {IndexId} for {RepositoryName}", reusable.IndexId,
                reusable.Index.Repository.Name);
            return reusable;
        }
        var index = await indexer.IndexAsync(location, cancellationToken).ConfigureAwait(false);
        var indexId = await SaveAsync(index, cancellationToken).ConfigureAwait(false)
            ?? CodeIndexKeys.ForIndex(index.Repository);
        logger.LogInformation("Indexed repository {RepositoryName} with index {IndexId}",
            index.Repository.Name, indexId);
        return new IndexedCode(index, indexId);
    }

    private async Task<IndexedCode?> TryLoadReusableAsync(RepositoryLocation location, RepositorySnapshot? snapshot,
        CancellationToken cancellationToken)
    {
        var store = services.GetService<ICodeIndexStore>();
        if (store is null)
            return null;
        var descriptor = await ResolvePinnedDescriptorAsync(location, snapshot, cancellationToken).ConfigureAwait(false);
        if (descriptor is null)
            return null;
        var key = CodeIndexKeys.ForIndex(descriptor);
        var stored = await store.LoadAsync(key, cancellationToken).ConfigureAwait(false);
        if (stored is null)
            return null;
        var repository = stored.Index.Repository;
        if (!string.Equals(repository.Provider, descriptor.Provider, StringComparison.Ordinal) ||
            !string.Equals(repository.Location, descriptor.Location, StringComparison.Ordinal) ||
            !string.Equals(repository.Revision, descriptor.Revision, StringComparison.Ordinal))
            return null;
        return new IndexedCode(stored.Index, stored.Id);
    }

    private async Task<RepositoryDescriptor?> ResolvePinnedDescriptorAsync(RepositoryLocation location,
        RepositorySnapshot? snapshot, CancellationToken cancellationToken)
    {
        if (snapshot is null)
        {
            // Without a revision there is nothing immutable to key on, so skip the extra repository open.
            if (string.IsNullOrWhiteSpace(location.Revision))
                return null;
            var provider = services.GetService<IRepositoryProvider>();
            if (provider is null)
                return null;
            var repository = await provider.OpenAsync(location, cancellationToken).ConfigureAwait(false);
            snapshot = repository.Snapshot;
        }
        // Only a pinned revision identifies immutable content. A working tree snapshot can share the resolved commit
        // id while its files differ, so it is never reused.
        if (snapshot.Revision.IsWorkingTree || snapshot.Revision.Value.Length == 0)
            return null;
        return new RepositoryDescriptor(snapshot.Identity.Name, snapshot.Identity.Location,
            RepositoryProviders.ToName(snapshot.Identity.Provider), snapshot.Revision.Value);
    }

    private async Task<string?> SaveAsync(CodeIndex index, CancellationToken cancellationToken)
    {
        var store = services.GetService<ICodeIndexStore>();
        return store is null
            ? null
            : await store.SaveIndexAsync(index, cancellationToken).ConfigureAwait(false);
    }
}
