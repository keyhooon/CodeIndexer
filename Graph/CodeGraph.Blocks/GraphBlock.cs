// Facade implementation over the graph module.

using CodeGraph.Domain;
using CodeGraph.Persistence.Abstractions;
using CodeIndexer.Blocks.Abstractions;
using CodeIndexer.Semantic.Domain;
using CodeIndexer.Syntax.Domain;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using GraphModel = CodeGraph.Domain.CodeGraph;

namespace CodeGraph.Blocks;

/// <summary>
/// Facade over <see cref="CodeGraphProjector"/> and the optional graph store. Projection is pure domain logic, and
/// the graph is persisted only when an <see cref="IGraphStore"/> is registered.
/// </summary>
public sealed class GraphBlock(IServiceProvider services, ILogger<GraphBlock> logger) : IGraphBlock
{
    /// <inheritdoc />
    public string Name => "graph";

    /// <inheritdoc />
    public Task<ProjectedGraph> ProjectAsync(CodeIndex index, string indexId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(index);
        ArgumentException.ThrowIfNullOrWhiteSpace(indexId);
        return ProjectCoreAsync(CodeGraphProjector.ToGraph(index), indexId, cancellationToken);
    }

    /// <inheritdoc />
    public Task<ProjectedGraph> ProjectAsync(CodeIndex index, SemanticIndex semantic, string indexId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(index);
        ArgumentNullException.ThrowIfNull(semantic);
        ArgumentException.ThrowIfNullOrWhiteSpace(indexId);
        return ProjectCoreAsync(CodeGraphProjector.ToGraph(index, semantic, indexId), indexId, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<string> SaveAsync(string graphId, GraphModel graph,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(graphId);
        ArgumentNullException.ThrowIfNull(graph);
        var store = services.GetService<IGraphStore>();
        if (store is not null)
            await store.SaveGraphAsync(graphId, graph, cancellationToken).ConfigureAwait(false);
        return graphId;
    }

    /// <inheritdoc />
    public Task<ProjectedGraph> ExecuteAsync(GraphProjectionRequest input,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        return input.Semantic is null
            ? ProjectAsync(input.Index, input.IndexId, cancellationToken)
            : ProjectAsync(input.Index, input.Semantic, input.IndexId, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<BlockContext> ExecuteAsync(BlockContext context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.Syntax is null || context.IndexId is null)
            return context;
        var projected = context.Semantic is null
            ? await ProjectAsync(context.Syntax, context.IndexId, cancellationToken).ConfigureAwait(false)
            : await ProjectAsync(context.Syntax, context.Semantic, context.IndexId, cancellationToken).ConfigureAwait(false);
        context.Graph = projected.Graph;
        return context;
    }

    private async Task<ProjectedGraph> ProjectCoreAsync(GraphModel graph, string indexId,
        CancellationToken cancellationToken)
    {
        await SaveAsync(indexId, graph, cancellationToken).ConfigureAwait(false);
        logger.LogInformation("Projected graph {GraphId} with {NodeCount} nodes and {EdgeCount} edges",
            indexId, graph.Nodes.Count, graph.Edges.Count);
        return new ProjectedGraph(graph, indexId);
    }
}
