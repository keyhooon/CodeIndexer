// Facade implementation over the agentic semantic-node indexer.

using CodeIndexer.Agent.Abstractions;
using CodeIndexer.Blocks.Abstractions;
using CodeIndexer.Persistence.Abstractions;
using CodeIndexer.Semantic.Domain;
using CodeIndexer.Syntax.Domain;
using CodeRepository.Abstractions;
using CodeVectorize.Abstractions;
using CodeVectorize.Domain;
using CodeVectorize.Persistence.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CodeVectorize.Blocks;

/// <summary>
/// Facade over <see cref="ISemanticNodeIndexer"/>, the optional <see cref="ISemanticVectorizer"/>, the optional
/// <see cref="ISemanticIndexStore"/> and the optional <see cref="IVectorStore"/>. The block rewrites the semantic
/// nodes for a syntax index and embeds them, persisting each result only when its store is registered.
/// </summary>
public sealed class SemanticNodeBlock(
    ISemanticNodeIndexer indexer,
    IServiceProvider services,
    ILogger<SemanticNodeBlock> logger) : ISemanticNodeBlock
{
    /// <inheritdoc />
    public string Name => "semantic-nodes";

    /// <inheritdoc />
    public async Task<SemanticNodeResult> IndexAsync(RepositoryLocation location, CodeIndex index, string indexId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(location);
        ArgumentNullException.ThrowIfNull(index);
        ArgumentException.ThrowIfNullOrWhiteSpace(indexId);
        var semantic = await indexer.IndexAsync(location, index, cancellationToken).ConfigureAwait(false);
        var store = services.GetService<ISemanticIndexStore>();
        if (store is not null)
            await store.SaveIndexAsync(semantic, cancellationToken).ConfigureAwait(false);
        VectorizeResult? vectors = null;
        var vectorizer = services.GetService<ISemanticVectorizer>();
        if (vectorizer is not null)
        {
            vectors = await vectorizer.VectorizeAsync(semantic, cancellationToken).ConfigureAwait(false);
            var vectorStore = services.GetService<IVectorStore>();
            if (vectorStore is not null)
                await vectorStore.SaveVectorsAsync("semantic:" + indexId, vectors, cancellationToken)
                    .ConfigureAwait(false);
        }
        logger.LogInformation("Produced {EntityCount} semantic nodes for index {IndexId}",
            semantic.EnumerateEntities().Count(), indexId);
        return new SemanticNodeResult(semantic, vectors);
    }

    /// <inheritdoc />
    public Task<SemanticNodeResult> ExecuteAsync(SemanticNodeRequest input,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        return IndexAsync(input.Location, input.Index, input.IndexId, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<BlockContext> ExecuteAsync(BlockContext context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.Syntax is null || context.IndexId is null)
            return context;
        var result = await IndexAsync(context.Location, context.Syntax, context.IndexId, cancellationToken)
            .ConfigureAwait(false);
        context.Semantic = result.Semantic;
        context.Vectors = result.Vectors;
        return context;
    }
}
