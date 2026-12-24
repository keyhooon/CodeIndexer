// Domain model for the complete result of one indexing run.

using CodeIndexer.Domain.Abstractions;

namespace CodeIndexer.Syntax.Domain;

/// <summary>
/// Complete result of indexing a repository: the repository identity, the inspected files and the
/// relationships reported by the analyzers. This type is the contract between the indexer and consumers,
/// including graph projection and vectorization.
/// </summary>
/// <param name="Repository">Identity of the indexed repository.</param>
/// <param name="Files">Files inspected during the run.</param>
/// <param name="Relationships">Aggregated relationships over all files.</param>
/// <param name="CreatedAtUtc">Creation timestamp in UTC.</param>
public sealed record CodeIndex(
    RepositoryDescriptor Repository,
    IReadOnlyList<CodeFile> Files,
    IReadOnlyList<CodeRelationship> Relationships,
    DateTimeOffset CreatedAtUtc) : ICodeIndex
{
    /// <summary>
    /// Enumerates every entity of every file in index order.
    /// </summary>
    /// <returns>All entities contained in the index.</returns>
    public IEnumerable<CodeEntity> EnumerateEntities() => Files.SelectMany(file => file.Entities);

    /// <summary>
    /// Enumerates every diagnostic of every file in index order.
    /// </summary>
    /// <returns>All diagnostics contained in the index.</returns>
    public IEnumerable<CodeDiagnostic> EnumerateDiagnostics() => Files.SelectMany(file => file.Diagnostics);
}
