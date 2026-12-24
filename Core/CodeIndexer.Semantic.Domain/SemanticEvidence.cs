using CodeIndexer.Domain.Abstractions;

namespace CodeIndexer.Semantic.Domain;

/// <summary>Evidence supplied in support of a semantic assertion.</summary>
/// <param name="Description">Explanation of how the evidence supports the assertion.</param>
/// <param name="SourceEntityId">Opaque identifier of a source code entity, when applicable.</param>
/// <param name="Span">Location in source code, when applicable.</param>
public sealed record SemanticEvidence(string Description, string? SourceEntityId = null, CodeSpan? Span = null);
