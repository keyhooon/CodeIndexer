// Full materialized content of a stored vector set.

using CodeVectorize.Domain;

namespace CodeVectorize.Persistence.Abstractions;

/// <summary>
/// Vector set read back from the vector store together with the moment it was written. The identifier is the key
/// of the index the vectors were produced from, which is what a caller uses to join vectors back to the code.
/// </summary>
/// <param name="IndexId">Key of the index the vectors were produced from.</param>
/// <param name="Result">Reconstructed vectorization result.</param>
/// <param name="StoredAtUtc">Time the vectors were written to the store, in UTC, or last refreshed.</param>
public sealed record StoredVectorSet(string IndexId, VectorizeResult Result, DateTimeOffset StoredAtUtc);
