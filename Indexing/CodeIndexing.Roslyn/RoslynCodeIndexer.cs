// Composition of a repository provider and the Roslyn analyzer into the indexing contract.

using CodeAnalysis;
using CodeIndexer.Domain.Abstractions;
using CodeIndexer.Syntax.Domain;
using CodeIndexing.Abstractions;
using CodeRepository.Abstractions;
using Microsoft.Extensions.Logging;

namespace CodeIndexing.Roslyn;

/// <summary>
/// Default implementation of <see cref="ICodeIndexer"/>. It opens the repository through the registered
/// <see cref="IRepositoryProvider"/>, analyzes every supported file and aggregates the results into a single
/// <see cref="CodeIndex"/>.
/// </summary>
/// <param name="repositoryProvider">Provider that supplies the repository snapshot and content.</param>
/// <param name="codeAnalyzer">Analyzer that turns file content into entities and relationships.</param>
/// <param name="logger">Logger used for progress and result summaries.</param>
public sealed class RoslynCodeIndexer(
    IRepositoryProvider repositoryProvider,
    ICodeAnalyzer codeAnalyzer,
    ILogger<RoslynCodeIndexer> logger) : ICodeIndexer
{
    /// <summary>
    /// Indexes the repository described by <paramref name="location"/>.
    /// </summary>
    /// <param name="location">Repository to index, plus an optional revision to pin.</param>
    /// <param name="cancellationToken">Cancellation token checked between files.</param>
    /// <returns>The indexed repository model.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="location"/> is <see langword="null"/>.</exception>
    public async Task<CodeIndex> IndexAsync(RepositoryLocation location, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(location);

        var repository = await repositoryProvider.OpenAsync(location, cancellationToken).ConfigureAwait(false);
        var snapshot = repository.Snapshot;

        logger.LogInformation("Indexing {FileCount} files from {Provider} repository at {Location}",
            snapshot.Files.Count, snapshot.Identity.Provider, snapshot.Identity.Location);

        var files = new List<CodeFile>(snapshot.Files.Count);
        var relationships = new List<CodeRelationship>();

        // Files are processed sequentially on purpose: analyzers are CPU bound, the repository session is not
        // thread safe in general, and sequential execution keeps diagnostics and ordering deterministic.
        foreach (var file in snapshot.Files)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!codeAnalyzer.CanAnalyze(file.RelativePath))
            {
                // Unsupported files are still reported so the index always describes the complete inventory.
                files.Add(new CodeFile(file.RelativePath, file.Language, [], [], []));
                continue;
            }

            // Content is read lazily so files that no analyzer supports are never materialized.
            var content = await repository.ReadFileAsync(file, cancellationToken).ConfigureAwait(false);
            var analyzed = await codeAnalyzer.AnalyzeAsync(file.RelativePath, content, cancellationToken)
                .ConfigureAwait(false);

            files.Add(analyzed);
            relationships.AddRange(analyzed.Relationships);
        }

        // The descriptor keeps provider vocabulary in one place, so stored indexes stay comparable across providers.
        var descriptor = new RepositoryDescriptor(snapshot.Identity.Name, snapshot.Identity.Location,
            RepositoryProviders.ToName(snapshot.Identity.Provider),
            snapshot.Revision.Value is { Length: > 0 } value ? value : null);
        var index = new CodeIndex(descriptor, files, relationships, DateTimeOffset.UtcNow);

        logger.LogInformation(
            "Indexed {EntityCount} entities, {RelationshipCount} relationships and {DiagnosticCount} diagnostics",
            index.EnumerateEntities().Count(), relationships.Count, index.EnumerateDiagnostics().Count());

        return index;
    }
}
