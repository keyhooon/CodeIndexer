// Facade over the agentic semantic-node indexer.

using CodeIndexer.Semantic.Domain;
using CodeIndexer.Syntax.Domain;
using CodeRepository.Abstractions;
using CodeVectorize.Domain;

namespace CodeIndexer.Blocks.Abstractions;

/// <summary>Input for the agentic semantic-node block.</summary>
/// <param name="Location">Repository the syntax index was produced from.</param>
/// <param name="Index">Syntax index to describe.</param>
/// <param name="IndexId">Key of the index the semantic nodes and vectors are stored under.</param>
public sealed record SemanticNodeRequest(RepositoryLocation Location, CodeIndex Index, string IndexId);

/// <summary>Result of the agentic semantic-node block: the produced semantic nodes and their embeddings.</summary>
/// <param name="Semantic">Semantic index containing the produced nodes (entities with descriptions).</param>
/// <param name="Vectors">Embeddings of the produced nodes, or <see langword="null"/> when no vectorizer is registered.</param>
public sealed record SemanticNodeResult(SemanticIndex Semantic, VectorizeResult? Vectors);

/// <summary>
/// Facade over the agentic semantic-node indexer: rewrites the semantic nodes (the descriptions linked to syntax
/// nodes) for a syntax index and embeds them. The agent reads the combined graph and prior vectors through its
/// read-only tools. The semantic index is persisted when a semantic index store is registered and the embeddings
/// are persisted when a vector store is registered.
/// </summary>
public interface ISemanticNodeBlock : IWorkBlock<SemanticNodeRequest, SemanticNodeResult>, IBlockStep
{
    /// <summary>Produces and embeds the semantic nodes for a syntax index.</summary>
    /// <param name="location">Repository the syntax index was produced from.</param>
    /// <param name="index">Syntax index to describe.</param>
    /// <param name="indexId">Key of the index the semantic nodes and vectors are stored under.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The produced semantic nodes and their embeddings.</returns>
    Task<SemanticNodeResult> IndexAsync(RepositoryLocation location, CodeIndex index, string indexId,
        CancellationToken cancellationToken = default);
}
