// Background service that runs one indexing pass and then stops the host.

using CodeGraph.Domain;
using CodeGraph.Persistence.Abstractions;
using CodeIndexer.Domain;
using CodeIndexer.Persistence.Abstractions;
using CodeIndexing.Abstractions;
using CodeRepository.Abstractions;
using CodeRepository.Persistence.Abstractions;
using CodeVectorize.Abstractions;
using CodeVectorize.Domain;
using CodeVectorize.Persistence.Abstractions;
using Microsoft.Extensions.Options;
using GraphModel = CodeGraph.Domain.CodeGraph;

namespace CodeIndexer.Worker;

/// <summary>
/// Executes a single indexing pipeline: capture the repository snapshot, index the configured repository, project
/// the graph and optionally vectorize the indexed entities. Every module's persistence is optional and independent:
/// when a module's section enables its store, that module's data is written to its own database. The worker stops
/// the host when the pass finishes so a scheduled or command line invocation behaves like a job rather than a
/// long running service.
/// </summary>
/// <param name="codeIndexer">Indexer resolved from the registered repository provider and analyzer.</param>
/// <param name="services">Container used to resolve the optional stores and vectorizer without hard dependencies.</param>
/// <param name="repositoryOptions">Repository location and revision to index.</param>
/// <param name="vectorizeOptions">Vectorization settings, including the enable flag.</param>
/// <param name="codeIndexStoreOptions">Core module store settings, including the enable flag and provider.</param>
/// <param name="repositoryStoreOptions">Repository module store settings, including the enable flag and provider.</param>
/// <param name="graphStoreOptions">Graph module store settings, including the enable flag and provider.</param>
/// <param name="vectorStoreOptions">Vectorization module store settings, including the enable flag and provider.</param>
/// <param name="lifetime">Application lifetime used to request shutdown after the pass.</param>
/// <param name="logger">Logger for progress, diagnostics and failures.</param>
public sealed class IndexWorker(
    ICodeIndexer codeIndexer,
    IServiceProvider services,
    IOptions<RepositoryOptions> repositoryOptions,
    IOptions<CodeVectorizeOptions> vectorizeOptions,
    IOptions<CodeIndexStoreOptions> codeIndexStoreOptions,
    IOptions<RepositoryStoreOptions> repositoryStoreOptions,
    IOptions<GraphStoreOptions> graphStoreOptions,
    IOptions<VectorStoreOptions> vectorStoreOptions,
    IHostApplicationLifetime lifetime,
    ILogger<IndexWorker> logger) : BackgroundService
{
    /// <summary>
    /// Runs the indexing pass exactly once and requests host shutdown when it completes.
    /// </summary>
    /// <param name="stoppingToken">Token signalled when the host starts shutting down.</param>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            var repository = repositoryOptions.Value;

            // The location is passed as data instead of being read from options inside the providers, so the
            // same provider instance can index any repository a host asks for.
            var location = new RepositoryLocation(repository.Location, repository.Revision);

            await SaveRepositorySnapshotAsync(location, stoppingToken).ConfigureAwait(false);

            var index = await codeIndexer.IndexAsync(location, stoppingToken).ConfigureAwait(false);

            var revision = index.Repository.Revision is { Length: > 0 } value ? $"@{value}" : string.Empty;
            logger.LogInformation(
                "Indexed {RepositoryName} ({Provider}{Revision}) with {FileCount} files, {EntityCount} entities and {RelationshipCount} relationships",
                index.Repository.Name, index.Repository.Provider, revision, index.Files.Count,
                index.EnumerateEntities().Count(), index.Relationships.Count);

            // Graph projection is a pure in memory transformation of the index and has no store dependency.
            var graph = CodeGraphProjector.ToGraph(index);
            logger.LogInformation("Projected graph with {NodeCount} nodes, {EdgeCount} edges and {UnresolvedEdgeCount} unresolved edges",
                graph.Nodes.Count, graph.Edges.Count, graph.Edges.Count(edge => !edge.IsResolved));

            // Diagnostics are surfaced as warnings: syntax problems do not fail the run, but they must be visible.
            foreach (var diagnostic in index.EnumerateDiagnostics())
                logger.LogWarning("Syntax diagnostic {DiagnosticId} at {FilePath}:{Line}: {Message}", diagnostic.Id,
                    diagnostic.FilePath, diagnostic.Line, diagnostic.Message);

            var indexId = await SaveCodeIndexAsync(index, stoppingToken).ConfigureAwait(false);
            await SaveGraphAsync(graph, index, indexId, stoppingToken).ConfigureAwait(false);

            if (!vectorizeOptions.Value.Enabled)
            {
                logger.LogInformation("Code vectorization is disabled");
                return;
            }

            var vectorizer = services.GetService<ICodeVectorizer>();
            if (vectorizer is null)
            {
                // Vectorization is optional, so a missing registration is reported rather than thrown.
                logger.LogWarning("Code vectorization is enabled but no {ServiceType} is registered",
                    nameof(ICodeVectorizer));
                return;
            }

            var result = await vectorizer.VectorizeAsync(index, stoppingToken).ConfigureAwait(false);
            logger.LogInformation("Generated {VectorCount} vectors with {Dimensions} dimensions using {Model}",
                result.Vectors.Count, result.Dimensions, result.Model);

            await SaveVectorsAsync(result, index, indexId, stoppingToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Cancellation is an expected shutdown path, not a failure.
            logger.LogInformation("Repository indexing was cancelled");
        }
        catch (Exception exception)
        {
            // A host that stops itself must report failures explicitly: otherwise a background exception is
            // swallowed by the shutdown path and the process still exits with code zero.
            logger.LogError(exception, "Repository indexing failed");
            Environment.ExitCode = 1;
        }
        finally
        {
            // The worker is a one shot job: it always releases the host, whether the pass succeeded or failed.
            lifetime.StopApplication();
        }
    }

    /// <summary>
    /// Writes the repository snapshot to the repository module's store when that store is enabled and registered.
    /// The snapshot is captured by opening the configured repository once, so the stored inventory matches what
    /// the indexer reads.
    /// </summary>
    private async Task SaveRepositorySnapshotAsync(RepositoryLocation location, CancellationToken cancellationToken)
    {
        if (!repositoryStoreOptions.Value.Enabled)
            return;

        var store = services.GetService<IRepositoryStore>();
        if (store is null)
        {
            logger.LogWarning("Repository persistence is enabled but no {ServiceType} is registered",
                nameof(IRepositoryStore));
            return;
        }

        var provider = services.GetService<IRepositoryProvider>();
        if (provider is null)
        {
            logger.LogWarning("Repository persistence is enabled but no {ServiceType} is registered",
                nameof(IRepositoryProvider));
            return;
        }

        var repository = await provider.OpenAsync(location, cancellationToken).ConfigureAwait(false);
        var snapshotId = await store.SaveSnapshotAsync(repository.Snapshot, cancellationToken).ConfigureAwait(false);
        logger.LogInformation(
            "Stored repository snapshot {SnapshotId} for {RepositoryName} using the {Provider} store",
            snapshotId, repository.Snapshot.Identity.Name, repositoryStoreOptions.Value.Provider);
    }

    /// <summary>
    /// Writes the code index to the core module's store when that store is enabled and registered, and returns the
    /// index key used to join the other modules' data back to it.
    /// </summary>
    private async Task<string?> SaveCodeIndexAsync(CodeIndex index, CancellationToken cancellationToken)
    {
        if (!codeIndexStoreOptions.Value.Enabled)
            return null;

        var store = services.GetService<ICodeIndexStore>();
        if (store is null)
        {
            logger.LogWarning("Code index persistence is enabled but no {ServiceType} is registered",
                nameof(ICodeIndexStore));
            return null;
        }

        var indexId = await store.SaveIndexAsync(index, cancellationToken).ConfigureAwait(false);
        logger.LogInformation("Stored index {IndexId} for {RepositoryName} using the {Provider} store", indexId,
            index.Repository.Name, codeIndexStoreOptions.Value.Provider);
        return indexId;
    }

    /// <summary>
    /// Writes the projected graph to the graph module's store when that store is enabled and registered. The graph
    /// is keyed by the index key so a consumer can join it back to the core index.
    /// </summary>
    private async Task SaveGraphAsync(GraphModel graph, CodeIndex index, string? indexId,
        CancellationToken cancellationToken)
    {
        if (!graphStoreOptions.Value.Enabled)
            return;

        var store = services.GetService<IGraphStore>();
        if (store is null)
        {
            logger.LogWarning("Graph persistence is enabled but no {ServiceType} is registered", nameof(IGraphStore));
            return;
        }

        var graphId = indexId ?? CodeIndexKeys.ForIndex(index.Repository);
        await store.SaveGraphAsync(graphId, graph, cancellationToken).ConfigureAwait(false);
        logger.LogInformation("Stored graph {GraphId} with {NodeCount} nodes using the {Provider} store", graphId,
            graph.Nodes.Count, graphStoreOptions.Value.Provider);
    }

    /// <summary>
    /// Writes the produced vectors to the vectorization module's store when that store is enabled and registered.
    /// </summary>
    private async Task SaveVectorsAsync(VectorizeResult result, CodeIndex index, string? indexId,
        CancellationToken cancellationToken)
    {
        if (!vectorStoreOptions.Value.Enabled)
            return;

        var store = services.GetService<IVectorStore>();
        if (store is null)
        {
            logger.LogWarning("Vector persistence is enabled but no {ServiceType} is registered",
                nameof(IVectorStore));
            return;
        }

        var vectorSetId = indexId ?? CodeIndexKeys.ForIndex(index.Repository);
        await store.SaveVectorsAsync(vectorSetId, result, cancellationToken).ConfigureAwait(false);
        logger.LogInformation("Stored {VectorCount} vectors for index {IndexId} using model {Model}",
            result.Vectors.Count, vectorSetId, result.Model);
    }
}
