// Domain model for the aggregate result of a vectorization run.

using CodeIndexer.Domain.Abstractions;

namespace CodeVectorize.Domain;

/// <summary>
/// Vectors produced by one vectorization run. The result is intentionally independent of any vector store,
/// so hosts decide whether embeddings are persisted, searched or discarded.
/// </summary>
/// <param name="Repository">Repository the vectors were produced from.</param>
/// <param name="Model">Model identifier used for the run.</param>
/// <param name="Vectors">One vector per selected entity, in selection order.</param>
/// <param name="CreatedAtUtc">Time the source index was created, in UTC.</param>
public sealed record VectorizeResult(
    RepositoryDescriptor Repository,
    string Model,
    IReadOnlyList<CodeVector> Vectors,
    DateTimeOffset CreatedAtUtc)
{
    /// <summary>
    /// Dimensions of the produced vectors, or zero when nothing was vectorized.
    /// </summary>
    public int Dimensions => Vectors.Count == 0 ? 0 : Vectors[0].Dimensions;
}
