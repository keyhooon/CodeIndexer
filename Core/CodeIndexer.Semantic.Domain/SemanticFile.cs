using CodeIndexer.Domain.Abstractions;

namespace CodeIndexer.Semantic.Domain;

/// <summary>Semantic entities, relationships and diagnostics associated with a source file.</summary>
/// <param name="RelativePath">Repository-relative path using forward slashes.</param>
/// <param name="Entities">Semantic entities attributed to the file.</param>
/// <param name="Relationships">Relationships originating in the file.</param>
/// <param name="Diagnostics">Diagnostics reported while processing the file.</param>
public sealed record SemanticFile(
    string RelativePath,
    IReadOnlyList<SemanticEntity> Entities,
    IReadOnlyList<SemanticRelationship> Relationships,
    IReadOnlyList<CodeDiagnostic> Diagnostics);
