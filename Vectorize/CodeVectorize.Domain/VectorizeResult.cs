// Domain model for the aggregate result of a vectorization run.

namespace CodeVectorize.Domain;

/// <summary>
/// Vectors produced by one vectorization run. The result is intentionally independent of any vector store,
/// so hosts decide whether embeddings are persisted, searched or discarded.
/// </summary>
/// <param name="Model">Model identifier used for the run.</param>
/// <param name="Vectors">One vector per selected entity, in selection order.</param>
public sealed record VectorizeResult(string Model, IReadOnlyList<CodeVector> Vectors)
{
    /// <summary>
    /// Dimensions of the produced vectors, or zero when nothing was vectorized.
    /// </summary>
    public int Dimensions => Vectors.Count == 0 ? 0 : Vectors[0].Dimensions;
}
