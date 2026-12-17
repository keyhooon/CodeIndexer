// Lightweight description of a stored vector set.

namespace CodeVectorize.Persistence.Abstractions;

/// <summary>
/// Summary of a stored vector set, returned by listing without materializing the vectors. It is what a host needs
/// to report which indexes have embeddings and with which model.
/// </summary>
/// <param name="IndexId">Key of the index the vectors were produced from.</param>
/// <param name="Model">Model identifier used for the run.</param>
/// <param name="VectorCount">Number of vectors in the set.</param>
/// <param name="Dimensions">Dimensions of the vectors, or zero when the set is empty.</param>
/// <param name="StoredAtUtc">Time the vectors were written to the store, in UTC, or last refreshed.</param>
public sealed record StoredVectorSetSummary(
    string IndexId,
    string Model,
    int VectorCount,
    int Dimensions,
    DateTimeOffset StoredAtUtc);
