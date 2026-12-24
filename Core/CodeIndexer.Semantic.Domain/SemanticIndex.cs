using CodeIndexer.Domain.Abstractions;

namespace CodeIndexer.Semantic.Domain;

/// <summary>The semantic result associated with a repository and an optional source code index.</summary>
/// <param name="Repository">Repository and revision described by the index.</param>
/// <param name="SourceIndexId">Opaque key of the originating code index, when available.</param>
/// <param name="Files">Results grouped by source file.</param>
/// <param name="Relationships">Relationships across the index, including file-level relationships.</param>
/// <param name="CreatedAtUtc">Time this semantic index was created.</param>
/// <param name="SourceIndexFingerprint">Fingerprint of the exact syntax index content, if recorded by the producer.</param>
/// <param name="Groups">Optional semantic groups independent of any single source file.</param>
/// <param name="GroupMembers">Optional explicit group membership assertions.</param>
/// <param name="SourceContentFingerprint">Fingerprint of the source text used by a producer, when available.</param>
public sealed record SemanticIndex(
    RepositoryDescriptor Repository,
    string? SourceIndexId,
    IReadOnlyList<SemanticFile> Files,
    IReadOnlyList<SemanticRelationship> Relationships,
    DateTimeOffset CreatedAtUtc,
    string? SourceIndexFingerprint = null,
    IReadOnlyList<SemanticGroup>? Groups = null,
    IReadOnlyList<SemanticGroupMember>? GroupMembers = null,
    string? SourceContentFingerprint = null) : ICodeIndex
{
    /// <summary>Enumerates semantic entities in file order.</summary>
    public IEnumerable<SemanticEntity> EnumerateEntities() => Files.SelectMany(file => file.Entities);

    /// <summary>Enumerates diagnostics in file order.</summary>
    public IEnumerable<CodeDiagnostic> EnumerateDiagnostics() => Files.SelectMany(file => file.Diagnostics);
}
