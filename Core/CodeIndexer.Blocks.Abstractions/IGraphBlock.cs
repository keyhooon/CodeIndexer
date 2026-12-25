// Facade over the graph module.

using CodeIndexer.Semantic.Domain;
using CodeIndexer.Syntax.Domain;
using GraphModel = CodeGraph.Domain.CodeGraph;

namespace CodeIndexer.Blocks.Abstractions;

/// <summary>Input for projecting a graph from a syntax index, optionally combined with its semantic index.</summary>
/// <param name="Index">Syntax index to project.</param>
/// <param name="IndexId">Key of the index the graph is stored under.</param>
/// <param name="Semantic">Semantic index to combine with the syntax index, when available.</param>
public sealed record GraphProjectionRequest(CodeIndex Index, string IndexId, SemanticIndex? Semantic = null);

/// <summary>
/// Facade over the graph module: projects a code index (optionally with its semantic index) into a graph and stores
/// it when a graph store is registered.
/// </summary>
public interface IGraphBlock : IWorkBlock<GraphProjectionRequest, ProjectedGraph>, IBlockStep
{
    /// <summary>Projects the syntax graph and stores it when a graph store is registered.</summary>
    /// <param name="index">Syntax index to project.</param>
    /// <param name="indexId">Key of the index the graph is stored under.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The projected graph and its key.</returns>
    Task<ProjectedGraph> ProjectAsync(CodeIndex index, string indexId, CancellationToken cancellationToken = default);

    /// <summary>Projects the combined syntax and semantic graph and stores it when a graph store is registered.</summary>
    /// <param name="index">Syntax index to project.</param>
    /// <param name="semantic">Semantic index to combine with the syntax index.</param>
    /// <param name="indexId">Key of the index the graph is stored under.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The projected graph and its key.</returns>
    Task<ProjectedGraph> ProjectAsync(CodeIndex index, SemanticIndex semantic, string indexId,
        CancellationToken cancellationToken = default);

    /// <summary>Stores a graph when a graph store is registered.</summary>
    /// <param name="graphId">Identifier to store the graph under.</param>
    /// <param name="graph">Graph to persist.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The identifier the graph was stored under.</returns>
    Task<string> SaveAsync(string graphId, GraphModel graph, CancellationToken cancellationToken = default);
}
