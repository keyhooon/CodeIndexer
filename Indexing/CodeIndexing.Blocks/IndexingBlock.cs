// Facade implementation over the indexing module.

using CodeIndexer.Blocks.Abstractions;
using CodeIndexer.Persistence.Abstractions;
using CodeIndexer.Semantic.Domain;
using CodeIndexer.Syntax.Domain;
using CodeIndexing.Abstractions;
using CodeRepository.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CodeIndexing.Blocks;

/// <summary>
/// Facade over <see cref="ICodeIndexer"/>, the optional <see cref="ISemanticCodeIndexer"/> and the core index
/// stores. Indexes are persisted only when the corresponding store is registered, and the index key falls back to
/// <see cref="CodeIndexKeys.ForIndex"/> so the other modules always have a key to join on.
/// </summary>
public sealed class IndexingBlock(
    ICodeIndexer indexer,
    IServiceProvider services,
    ILogger<IndexingBlock> logger) : IIndexingBlock
{
    /// <inheritdoc />
    public string Name => "indexing";

    /// <inheritdoc />
    public async Task<IndexedCode> IndexAsync(RepositoryLocation location,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(location);
        var index = await indexer.IndexAsync(location, cancellationToken).ConfigureAwait(false);
        var indexId = await SaveAsync(index, cancellationToken).ConfigureAwait(false)
            ?? CodeIndexKeys.ForIndex(index.Repository);
        logger.LogInformation("Indexed repository {RepositoryName} with index {IndexId}",
            index.Repository.Name, indexId);
        return new IndexedCode(index, indexId);
    }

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

    private async Task<string?> SaveAsync(CodeIndex index, CancellationToken cancellationToken)
    {
        var store = services.GetService<ICodeIndexStore>();
        return store is null
            ? null
            : await store.SaveIndexAsync(index, cancellationToken).ConfigureAwait(false);
    }
}
