// Facade over the agentic semantic-edge indexer.

using CodeIndexer.Semantic.Domain;
using CodeIndexer.Syntax.Domain;
using CodeVectorize.Domain;

namespace CodeIndexer.Blocks.Abstractions;

/// <summary>Input for the agentic semantic-edge block.</summary>
/// <param name="Index">Syntax index the semantic nodes were derived from.</param>
/// <param name="Semantic">Semantic index whose nodes should be linked by inferred edges and groups.</param>
/// <param name="IndexId">Key of the index the combined graph and vectors are stored under.</param>
public sealed record SemanticEdgeRequest(CodeIndex Index, SemanticIndex Semantic, string IndexId);

/// <summary>Result of the agentic semantic-edge block: the enriched semantic index, combined graph and embeddings.</summary>
/// <param name="Semantic">Semantic index with relationships, groups and group memberships completed.</param>
/// <param name="Graph">Combined syntax and semantic graph, or <see langword="null"/> when no graph store is registered.</param>
/// <param name="Vectors">Embeddings of the enriched semantic index, or <see langword="null"/> when no vectorizer is registered.</param>
public sealed record SemanticEdgeResult(SemanticIndex Semantic, ProjectedGraph? Graph, VectorizeResult? Vectors);

/// <summary>
/// Facade over the agentic semantic-edge indexer: completes semantic relationships and groups over existing
/// semantic nodes, re-projects the combined graph and re-embeds the semantic index so the graph and vector sets
/// stay at the same version. The agent reads the combined graph and prior vectors through its read-only tools.
/// </summary>
public interface ISemanticEdgeBlock : IWorkBlock<SemanticEdgeRequest, SemanticEdgeResult>, IBlockStep
{
    /// <summary>Completes the semantic edges and groups, then re-projects and re-embeds the result.</summary>
    /// <param name="index">Syntax index the semantic nodes were derived from.</param>
    /// <param name="semantic">Semantic index whose nodes should be linked.</param>
    /// <param name="indexId">Key of the index the combined graph and vectors are stored under.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The enriched semantic index, combined graph and embeddings.</returns>
    Task<SemanticEdgeResult> IndexAsync(CodeIndex index, SemanticIndex semantic, string indexId,
        CancellationToken cancellationToken = default);
}
