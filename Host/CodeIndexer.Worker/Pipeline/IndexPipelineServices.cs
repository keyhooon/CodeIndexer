using CodeGraph.Persistence.Abstractions;
using CodeIndexer.Persistence.Abstractions;
using CodeIndexer.Syntax.Domain;
using CodeRepository.Abstractions;
using CodeRepository.Persistence.Abstractions;
using CodeVectorize.Abstractions;
using CodeVectorize.Domain;
using CodeVectorize.Persistence.Abstractions;
using Microsoft.Extensions.Options;
using GraphModel = CodeGraph.Domain.CodeGraph;

namespace CodeIndexer.Worker.Pipeline;

internal sealed class IndexPipelineServices(
    IServiceProvider services,
    IOptions<CodeIndexStoreOptions> codeIndexStoreOptions,
    IOptions<RepositoryStoreOptions> repositoryStoreOptions,
    IOptions<GraphStoreOptions> graphStoreOptions,
    IOptions<VectorStoreOptions> vectorStoreOptions,
    IOptions<CodeVectorizeOptions> vectorizeOptions,
    IOptions<IndexPipelineOptions> pipelineOptions,
    ILogger<IndexWorker> logger)
{
    public IServiceProvider Services => services;
    public bool CodeIndexStoreEnabled => codeIndexStoreOptions.Value.Enabled;
    public bool VectorizeEnabled => vectorizeOptions.Value.Enabled;
    public IndexPipelineOptions PipelineOptions => pipelineOptions.Value;
    public ILogger<IndexWorker> Logger => logger;

    /// <summary>
    /// Writes the repository snapshot to the repository module's store when that store is enabled and registered.
    /// The snapshot is captured by opening the configured repository once, so the stored inventory matches what
    /// the indexer reads.
    /// </summary>
    public async Task SaveRepositorySnapshotAsync(RepositoryLocation location, CancellationToken cancellationToken)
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
    public async Task<string?> SaveCodeIndexAsync(CodeIndex index, CancellationToken cancellationToken)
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
    public async Task SaveGraphAsync(GraphModel graph, CodeIndex index, string? indexId,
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
    public async Task SaveVectorsAsync(VectorizeResult result, CodeIndex index, string? indexId,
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

        var vectorSetId = "semantic:" + (indexId ?? CodeIndexKeys.ForIndex(index.Repository));
        await store.SaveVectorsAsync(vectorSetId, result, cancellationToken).ConfigureAwait(false);
        logger.LogInformation("Stored {VectorCount} vectors for index {IndexId} using model {Model}",
            result.Vectors.Count, vectorSetId, result.Model);
    }
}

