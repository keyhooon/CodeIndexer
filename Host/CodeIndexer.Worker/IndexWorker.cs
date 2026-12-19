// Background service that runs one indexing pass and then stops the host.

using System.Diagnostics;
using CodeGraph.Persistence.Abstractions;
using CodeIndexer.Persistence.Abstractions;
using CodeIndexer.Pipeline;
using CodeIndexer.Worker.Pipeline;
using CodeIndexing.Abstractions;
using CodeRepository.Abstractions;
using CodeRepository.Persistence.Abstractions;
using CodeVectorize.Abstractions;
using CodeVectorize.Persistence.Abstractions;
using Microsoft.Extensions.Options;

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
/// <param name="pipelineOptions">Limits and similarity settings for iterative refinement.</param>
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
    IOptions<IndexPipelineOptions> pipelineOptions,
    IHostApplicationLifetime lifetime,
    ILogger<IndexWorker> logger) : BackgroundService
{
    /// <summary>
    /// Runs the indexing pass exactly once and requests host shutdown when it completes.
    /// </summary>
    /// <param name="stoppingToken">Token signalled when the host starts shutting down.</param>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var activity = PipelineTelemetry.Source.StartActivity("repository-indexing", ActivityKind.Internal);
        var progress = services.GetService<DashboardProgress>();
        try
        {
            progress?.Write("started");
            logger.LogInformation("Repository indexing started");
            var repository = repositoryOptions.Value;

            // The location is passed as data instead of being read from options inside the providers, so the
            // same provider instance can index any repository a host asks for.
            var location = new RepositoryLocation(repository.Location, repository.Revision);

            var pipelineSettings = pipelineOptions.Value;
            if (pipelineSettings.RefinementIterations is < 0 or > 20 ||
                !float.IsFinite(pipelineSettings.SimilarityThreshold) || pipelineSettings.SimilarityThreshold is < -1 or > 1 ||
                pipelineSettings.NeighborsPerEntity is < 2 or > 100 ||
                pipelineSettings.MaxGroupsPerIteration is < 1 or > 1000)
                throw new InvalidOperationException("Invalid indexing pipeline settings.");
            var semanticIndexer = services.GetService<ISemanticCodeIndexer>();
            if (semanticIndexer is not null && pipelineSettings.RefinementIterations > 0 &&
                (!vectorizeOptions.Value.Enabled || !vectorStoreOptions.Value.Enabled ||
                 !graphStoreOptions.Value.Enabled || services.GetService<ISemanticVectorSearch>() is null))
                throw new InvalidOperationException("Semantic refinement requires enabled graph and searchable vector stores and vectorization.");

            var pipelineServices = new IndexPipelineServices(services, codeIndexStoreOptions, repositoryStoreOptions,
                graphStoreOptions, vectorStoreOptions, vectorizeOptions, pipelineOptions, logger);
            var pipeline = new PipelineEngine<IndexPipelineContext>((name, elapsed, error) =>
            {
                progress?.Write(elapsed is null ? "stage_started" : error is null ? "stage_finished" : "stage_failed", name);
                if (elapsed is null)
                    logger.LogInformation("Pipeline step {Step} started", name);
                else if (error is null)
                    logger.LogInformation("Pipeline step {Step} finished in {ElapsedMs} ms", name, elapsed.Value.TotalMilliseconds);
                else
                    logger.LogError(error, "Pipeline step {Step} failed after {ElapsedMs} ms", name, elapsed.Value.TotalMilliseconds);
            })
                .Add(new SyntaxIndexStep(codeIndexer, pipelineServices))
                .Add(new SyntaxGraphStep(pipelineServices))
                .Add(new SemanticIndexStep(pipelineServices, semanticIndexer))
                .Add(new SemanticGraphStep(pipelineServices, 0))
                .Add(new SemanticVectorStep(pipelineServices, 0));

            if (semanticIndexer is not null)
            {
                for (var iteration = 1; iteration <= pipelineSettings.RefinementIterations; iteration++)
                    pipeline.Add(new SemanticRefinementStep(pipelineServices, iteration))
                        .Add(new SemanticGraphStep(pipelineServices, iteration))
                        .Add(new SemanticVectorStep(pipelineServices, iteration));
            }
            if (!string.IsNullOrWhiteSpace(vectorizeOptions.Value.SearchQuery))
                pipeline.Add(new SemanticSearchStep(pipelineServices, vectorizeOptions.Value.SearchQuery));
            await pipeline.RunAsync(new IndexPipelineContext(location), stoppingToken).ConfigureAwait(false);
            logger.LogInformation("Repository indexing completed");
            progress?.Write("completed");
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            activity?.SetStatus(ActivityStatusCode.Error, "Cancelled");
            // Cancellation is an expected shutdown path, not a failure.
            logger.LogInformation("Repository indexing was cancelled");
            progress?.Write("cancelled");
        }
        catch (Exception exception)
        {
            activity?.SetStatus(ActivityStatusCode.Error, exception.GetType().Name);
            // A host that stops itself must report failures explicitly: otherwise a background exception is
            // swallowed by the shutdown path and the process still exits with code zero.
            logger.LogError(exception, "Repository indexing failed");
            progress?.Write("failed");
            Environment.ExitCode = 1;
        }
        finally
        {
            // The worker is a one shot job: it always releases the host, whether the pass succeeded or failed.
            lifetime.StopApplication();
        }
    }
}
