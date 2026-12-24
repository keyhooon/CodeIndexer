// Contract consumed by projects that need repository data for indexing.

using CodeIndexer.Syntax.Domain;
using CodeRepository.Abstractions;

namespace CodeIndexing.Abstractions;

/// <summary>
/// Produces a <see cref="CodeIndex"/> for a repository. Implementations compose a repository provider
/// with one or more analyzers, and consumers stay independent of those implementation choices.
/// </summary>
public interface ICodeIndexer
{
    /// <summary>
    /// Indexes the repository described by <paramref name="location"/>.
    /// </summary>
    /// <param name="location">Repository to index, plus an optional revision to pin.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The indexed repository model.</returns>
    Task<CodeIndex> IndexAsync(RepositoryLocation location, CancellationToken cancellationToken = default);
}
