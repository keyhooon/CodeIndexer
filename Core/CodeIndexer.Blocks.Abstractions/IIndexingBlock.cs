// Facade over the indexing module.

using CodeIndexer.Semantic.Domain;
using CodeIndexer.Syntax.Domain;
using CodeRepository.Abstractions;

namespace CodeIndexer.Blocks.Abstractions;

/// <summary>
/// Facade over the indexing module: produces the syntax index and, when available, the semantic index, persisting
/// each to the core store when it is registered.
/// </summary>
public interface IIndexingBlock : IWorkBlock<RepositoryLocation, IndexedCode>, IBlockStep
{
    /// <summary>Indexes the repository and returns the index together with its key.</summary>
    /// <param name="location">Repository to index, plus an optional revision to pin.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The produced index and the key the other modules join it on.</returns>
    Task<IndexedCode> IndexAsync(RepositoryLocation location, CancellationToken cancellationToken = default);

    /// <summary>
    /// Produces the semantic index for an already indexed repository, or loads the stored one when no semantic
    /// indexer is registered.
    /// </summary>
    /// <param name="location">Repository the index was produced from.</param>
    /// <param name="syntax">Syntax index the semantic index is derived from.</param>
    /// <param name="indexId">Key of the syntax index.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The semantic index, or <see langword="null"/> when neither an indexer nor a store is available.</returns>
    Task<SemanticIndex?> IndexSemanticAsync(RepositoryLocation location, CodeIndex syntax, string indexId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Saves a semantic index when a semantic index store is registered.
    /// </summary>
    /// <param name="semantic">Semantic index to persist.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The store key of the semantic index, or <see langword="null"/> when no store is registered.</returns>
    Task<string?> SaveSemanticAsync(SemanticIndex semantic, CancellationToken cancellationToken = default);
}
