// Facade over the vectorization module.

using CodeIndexer.Semantic.Domain;
using CodeIndexer.Syntax.Domain;
using CodeVectorize.Domain;

namespace CodeIndexer.Blocks.Abstractions;

/// <summary>Input for vectorizing a semantic index and storing the result.</summary>
/// <param name="Semantic">Semantic index to embed.</param>
/// <param name="IndexId">Key of the index the vectors are stored under.</param>
public sealed record VectorizeRequest(SemanticIndex Semantic, string IndexId);

/// <summary>
/// Facade over the vectorization module: embeds a semantic index (or a code index) and stores the vectors when a
/// vector store is registered.
/// </summary>
public interface IVectorizeBlock : IWorkBlock<VectorizeRequest, VectorizedSemantic>, IBlockStep
{
    /// <summary>Vectorizes the semantic index and stores the vectors when a vector store is registered.</summary>
    /// <param name="semantic">Semantic index to embed.</param>
    /// <param name="indexId">Key of the index the vectors are stored under.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The vectors and their store key.</returns>
    Task<VectorizedSemantic> VectorizeAsync(SemanticIndex semantic, string indexId,
        CancellationToken cancellationToken = default);

    /// <summary>Vectorizes a code index using the code vectorizer.</summary>
    /// <param name="index">Index whose entities should be vectorized.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The produced vectors together with the model identifier and dimensions.</returns>
    Task<VectorizeResult> VectorizeCodeAsync(CodeIndex index, CancellationToken cancellationToken = default);

    /// <summary>Stores vectors when a vector store is registered.</summary>
    /// <param name="indexId">Key of the index the vectors were produced from.</param>
    /// <param name="result">Vectorization result to persist.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The key the vectors were stored under.</returns>
    Task<string> SaveAsync(string indexId, VectorizeResult result, CancellationToken cancellationToken = default);
}
