// Facade implementation over the agentic semantic-edge indexer.

using CodeGraph.Domain;
using CodeGraph.Persistence.Abstractions;
using CodeIndexer.Agent.Abstractions;
using CodeIndexer.Blocks.Abstractions;
using CodeIndexer.Persistence.Abstractions;
using CodeIndexer.Semantic.Domain;
using CodeIndexer.Syntax.Domain;
using CodeVectorize.Abstractions;
using CodeVectorize.Domain;
using CodeVectorize.Persistence.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CodeGraph.Blocks;

/// <summary>
/// Facade over <see cref="ISemanticGraphIndexer"/>, the optional <see cref="ISemanticIndexStore"/>, the optional
/// <see cref="IGraphStore"/>, the optional <see cref="ISemanticVectorizer"/> and the optional
/// <see cref="IVectorStore"/>. The block completes the semantic relationships and groups over existing semantic
/// nodes, re-projects the combined graph and re-embeds the semantic index so graph and vectors share one version.
/// </summary>
public sealed class SemanticEdgeBlock(
    ISemanticGraphIndexer indexer,
    IServiceProvider services,
    ILogger<SemanticEdgeBlock> logger) : ISemanticEdgeBlock
{
    /// <inheritdoc />
    public string Name => "semantic-edges";

    /// <inheritdoc />
    public async Task<SemanticEdgeResult> IndexAsync(CodeIndex index, SemanticIndex semantic, string indexId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(index);
        ArgumentNullException.ThrowIfNull(semantic);
        ArgumentException.ThrowIfNullOrWhiteSpace(indexId);
        var enriched = await indexer.IndexAsync(index, semantic, cancellationToken).ConfigureAwait(false);
        var semanticStore = services.GetService<ISemanticIndexStore>();
        if (semanticStore is not null)
            await semanticStore.SaveIndexAsync(enriched, cancellationToken).ConfigureAwait(false);
        var graph = CodeGraphProjector.ToGraph(index, enriched, indexId);
        var graphStore = services.GetService<IGraphStore>();
        if (graphStore is not null)
            await graphStore.SaveGraphAsync(indexId, graph, cancellationToken).ConfigureAwait(false);
        VectorizeResult? vectors = null;
        var vectorizer = services.GetService<ISemanticVectorizer>();
        if (vectorizer is not null)
        {
            vectors = await vectorizer.VectorizeAsync(enriched, cancellationToken).ConfigureAwait(false);
            var vectorStore = services.GetService<IVectorStore>();
            if (vectorStore is not null)
                await vectorStore.SaveVectorsAsync("semantic:" + indexId, vectors, cancellationToken)
                    .ConfigureAwait(false);
        }
        logger.LogInformation(
            "Completed semantic edges for index {IndexId} with {RelationshipCount} relationships and {GroupCount} groups",
            indexId, enriched.Relationships.Count, enriched.Groups?.Count ?? 0);
        return new SemanticEdgeResult(enriched, new ProjectedGraph(graph, indexId), vectors);
    }

    /// <inheritdoc />
    public Task<SemanticEdgeResult> ExecuteAsync(SemanticEdgeRequest input,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        return IndexAsync(input.Index, input.Semantic, input.IndexId, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<BlockContext> ExecuteAsync(BlockContext context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.Syntax is null || context.Semantic is null || context.IndexId is null)
            return context;
        var result = await IndexAsync(context.Syntax, context.Semantic, context.IndexId, cancellationToken)
            .ConfigureAwait(false);
        context.Semantic = result.Semantic;
        context.Graph = result.Graph?.Graph ?? context.Graph;
        context.Vectors = result.Vectors ?? context.Vectors;
        return context;
    }
}
