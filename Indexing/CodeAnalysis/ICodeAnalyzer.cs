// Contract for turning repository file content into the central domain model.

using CodeIndexer.Syntax.Domain;

namespace CodeAnalysis;

/// <summary>
/// Analyzes a single file and reports the entities, relationships and diagnostics it contains.
/// Implementations receive content rather than a path, so the same analyzer works for working trees,
/// pinned revisions and in memory content.
/// </summary>
public interface ICodeAnalyzer
{
    /// <summary>
    /// Indicates whether the analyzer supports the file.
    /// </summary>
    /// <param name="relativePath">Repository relative path of the file.</param>
    /// <returns><see langword="true"/> when <see cref="AnalyzeAsync"/> produces declarations for the file.</returns>
    bool CanAnalyze(string relativePath);

    /// <summary>
    /// Analyzes file content.
    /// </summary>
    /// <param name="relativePath">Repository relative path, used for spans, ids and language detection.</param>
    /// <param name="content">Decoded file content.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The domain result for the file, never <see langword="null"/>.</returns>
    Task<CodeFile> AnalyzeAsync(string relativePath, string content, CancellationToken cancellationToken = default);
}
