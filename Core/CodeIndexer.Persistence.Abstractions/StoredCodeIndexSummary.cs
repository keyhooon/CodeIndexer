// Lightweight description of a stored code index.

using CodeIndexer.Domain.Abstractions;

namespace CodeIndexer.Persistence.Abstractions;

/// <summary>
/// Summary of a stored index, returned by listing without materializing the full model. It is what a host needs
/// to report what has been indexed and to pick an index to inspect further.
/// </summary>
/// <param name="Id">Deterministic index key produced by <see cref="CodeIndexKeys.ForIndex"/>.</param>
/// <param name="Repository">Repository the index was produced from.</param>
/// <param name="IndexedAtUtc">Time the index itself was created, in UTC.</param>
/// <param name="StoredAtUtc">Time the index was written to the store, in UTC, or last refreshed.</param>
/// <param name="FileCount">Number of files in the index.</param>
/// <param name="EntityCount">Number of entities in the index.</param>
/// <param name="RelationshipCount">Number of relationships in the index.</param>
/// <param name="DiagnosticCount">Number of diagnostics in the index.</param>
/// <remarks>
/// Other modules keep their own data in their own stores and report their own counts.
/// </remarks>
public sealed record StoredCodeIndexSummary(
    string Id,
    RepositoryDescriptor Repository,
    DateTimeOffset IndexedAtUtc,
    DateTimeOffset StoredAtUtc,
    int FileCount,
    int EntityCount,
    int RelationshipCount,
    int DiagnosticCount);
