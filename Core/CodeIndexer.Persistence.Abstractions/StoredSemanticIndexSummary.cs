using CodeIndexer.Domain.Abstractions;

namespace CodeIndexer.Persistence.Abstractions;

/// <summary>Summary of a stored semantic index.</summary>
/// <param name="Id">The store's key for this semantic index.</param>
/// <param name="Repository">The indexed repository.</param>
/// <param name="SourceIndexId">The originating syntax index key, when available.</param>
/// <param name="IndexedAtUtc">When the semantic index was produced.</param>
/// <param name="StoredAtUtc">When the index was last stored.</param>
/// <param name="FileCount">Number of source files.</param>
/// <param name="EntityCount">Number of semantic entities.</param>
/// <param name="RelationshipCount">Number of semantic relationships.</param>
/// <param name="DiagnosticCount">Number of diagnostics.</param>
public sealed record StoredSemanticIndexSummary(
    string Id,
    RepositoryDescriptor Repository,
    string? SourceIndexId,
    DateTimeOffset IndexedAtUtc,
    DateTimeOffset StoredAtUtc,
    int FileCount,
    int EntityCount,
    int RelationshipCount,
    int DiagnosticCount);
