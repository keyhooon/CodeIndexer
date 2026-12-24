// Contract for producing embeddings for indexed code entities.

using CodeIndexer.Syntax.Domain;
using CodeVectorize.Domain;

namespace CodeVectorize.Abstractions;

/// <summary>
/// Turns entities of a <see cref="CodeIndex"/> into vectors. Implementations own the embedding provider,
/// while selection, batching and input shaping are guided by <see cref="CodeVectorizeOptions"/>.
/// </summary>
public interface ICodeVectorizer
{
    /// <summary>
    /// Vectorizes the selected entities of an index.
    /// </summary>
    /// <param name="index">Index whose entities should be vectorized.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The produced vectors together with the model identifier and dimensions.</returns>
    Task<VectorizeResult> VectorizeAsync(CodeIndex index, CancellationToken cancellationToken = default);
}
