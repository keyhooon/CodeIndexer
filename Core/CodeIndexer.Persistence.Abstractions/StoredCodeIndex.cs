// Full materialized content of a stored code index.

using CodeIndexer.Syntax.Domain;

namespace CodeIndexer.Persistence.Abstractions;

/// <summary>
/// Index read back from the core store. It carries the reconstructed code model and the time it was written,
/// so a consumer can rebuild the same view the producer had without re-indexing the repository.
/// </summary>
/// <param name="Id">Deterministic index key produced by <see cref="CodeIndexKeys.ForIndex"/>.</param>
/// <param name="Index">Reconstructed code index.</param>
/// <param name="StoredAtUtc">Time the index was written to the store, in UTC, or last refreshed.</param>
public sealed record StoredCodeIndex(string Id, CodeIndex Index, DateTimeOffset StoredAtUtc);
