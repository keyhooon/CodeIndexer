// Deterministic syntax-graph block over the Roslyn index.

using CodeGraph.Domain;
using CodeGraph.Persistence.Abstractions;
using CodeIndexer.Blocks.Abstractions;
using CodeIndexer.Syntax.Domain;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using GraphModel = CodeGraph.Domain.CodeGraph;

namespace CodeIndexing.Roslyn.Blocks;

/// <summary>
/// Deterministic block that projects a Roslyn <see cref="CodeIndex"/> into the syntax-only graph and stores it when
/// an <see cref="IGraphStore"/> is registered. This is the first graph pass; the agentic semantic blocks enrich it
/// afterwards. When a syntax-only graph for the same index is already stored, the projection is reused instead of
/// being written again.
/// </summary>
public sealed class SyntaxGraphBlock(IServiceProvider services, ILogger<SyntaxGraphBlock> logger) : ISyntaxGraphBlock
{
    /// <inheritdoc />
    public string Name => "syntax-graph";

    /// <inheritdoc />
    public async Task<ProjectedGraph> ProjectAsync(CodeIndex index, string indexId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(index);
        ArgumentException.ThrowIfNullOrWhiteSpace(indexId);
        var store = services.GetService<IGraphStore>();
        if (store is not null)
        {
            var stored = await store.LoadGraphAsync(indexId, cancellationToken).ConfigureAwait(false);
            if (IsReusable(stored?.Graph, index))
            {
                logger.LogInformation(
                    "Reused stored syntax graph {GraphId} with {NodeCount} nodes and {EdgeCount} edges",
                    indexId, stored!.Graph.Nodes.Count, stored.Graph.Edges.Count);
                return new ProjectedGraph(stored.Graph, indexId);
            }
        }
        var graph = CodeGraphProjector.ToGraph(index);
        if (store is not null)
            await store.SaveGraphAsync(indexId, graph, cancellationToken).ConfigureAwait(false);
        logger.LogInformation("Projected syntax graph {GraphId} with {NodeCount} nodes and {EdgeCount} edges",
            indexId, graph.Nodes.Count, graph.Edges.Count);
        return new ProjectedGraph(graph, indexId);
    }

    private static bool IsReusable(GraphModel? stored, CodeIndex index) =>
        stored is not null
        && stored.SemanticCreatedAtUtc is null
        && stored.Repository == index.Repository
        // Compare at millisecond precision because stores round-trip timestamps differently (MongoDB keeps
        // milliseconds while Neo4j and SQLite keep ticks), so sub-millisecond ticks may not survive a reload.
        && stored.CreatedAtUtc.ToUnixTimeMilliseconds() == index.CreatedAtUtc.ToUnixTimeMilliseconds();

    /// <inheritdoc />
    public Task<ProjectedGraph> ExecuteAsync(SyntaxGraphRequest input,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        return ProjectAsync(input.Index, input.IndexId, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<BlockContext> ExecuteAsync(BlockContext context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.Syntax is null || context.IndexId is null)
            return context;
        var projected = await ProjectAsync(context.Syntax, context.IndexId, cancellationToken).ConfigureAwait(false);
        context.Graph = projected.Graph;
        return context;
    }
}
