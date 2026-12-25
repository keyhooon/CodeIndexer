// Facade over the deterministic syntax-graph projection.

using CodeIndexer.Syntax.Domain;

namespace CodeIndexer.Blocks.Abstractions;

/// <summary>Input for the deterministic syntax-graph block.</summary>
/// <param name="Index">Syntax index to project.</param>
/// <param name="IndexId">Key of the index the graph is stored under.</param>
public sealed record SyntaxGraphRequest(CodeIndex Index, string IndexId);

/// <summary>
/// Facade over the deterministic syntax-graph projection: maps a Roslyn <see cref="CodeIndex"/> to a syntax-only
/// graph and stores it when a graph store is registered. This is the first graph pass; the agentic semantic blocks
/// enrich it afterwards.
/// </summary>
public interface ISyntaxGraphBlock : IWorkBlock<SyntaxGraphRequest, ProjectedGraph>, IBlockStep
{
    /// <summary>Projects the syntax graph and stores it when a graph store is registered.</summary>
    /// <param name="index">Syntax index to project.</param>
    /// <param name="indexId">Key of the index the graph is stored under.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The projected syntax graph and its key.</returns>
    Task<ProjectedGraph> ProjectAsync(CodeIndex index, string indexId, CancellationToken cancellationToken = default);
}
