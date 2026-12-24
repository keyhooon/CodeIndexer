// Background service that composes the module block facades into one pipeline and runs it once.

using System.Diagnostics;
using CodeIndexer.Blocks.Abstractions;
using CodeIndexer.Pipeline;
using CodeIndexing.Blocks;
using CodeRepository.Abstractions;
using CodeVectorize.Abstractions;
using Microsoft.Extensions.Options;

namespace CodeIndexer.Worker;

/// <summary>
/// Arranges the module blocks in order and runs them once over a shared <see cref="BlockContext"/>: capture the
/// repository snapshot, index the repository, project the syntax graph, run semantic indexing, project the combined
/// graph and, when vectorization is enabled, embed and store the semantic vectors. The worker stops the host when
/// the pass finishes so a scheduled or command line invocation behaves like a job.
/// </summary>
/// <param name="repositoryBlock">Repository block facade.</param>
/// <param name="indexingBlock">Indexing block facade.</param>
/// <param name="graphBlock">Graph block facade.</param>
/// <param name="services">Container used to resolve the optional vectorize block and progress tracker.</param>
/// <param name="repositoryOptions">Repository location and revision to index.</param>
/// <param name="vectorizeOptions">Vectorization settings, including the enable flag.</param>
/// <param name="lifetime">Application lifetime used to request shutdown after the pass.</param>
/// <param name="logger">Logger for progress, diagnostics and failures.</param>
public sealed class BlockIndexWorker(
    IRepositoryBlock repositoryBlock,
    IIndexingBlock indexingBlock,
    IGraphBlock graphBlock,
    IServiceProvider services,
    IOptions<RepositoryOptions> repositoryOptions,
    IOptions<CodeVectorizeOptions> vectorizeOptions,
    IHostApplicationLifetime lifetime,
    ILogger<BlockIndexWorker> logger) : BackgroundService
{
    /// <summary>
    /// Runs the block pipeline exactly once and requests host shutdown when it completes.
    /// </summary>
    /// <param name="stoppingToken">Token signalled when the host starts shutting down.</param>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var activity = PipelineTelemetry.Source.StartActivity("repository-indexing-blocks", ActivityKind.Internal);
        var progress = services.GetService<DashboardProgress>();
        try
        {
            progress?.Write("started");
            logger.LogInformation("Block indexing started");
            var repository = repositoryOptions.Value;
            var location = new RepositoryLocation(repository.Location, repository.Revision);

            var pipeline = new BlockPipeline((name, elapsed, error) =>
            {
                progress?.Write(elapsed is null ? "stage_started" : error is null ? "stage_finished" : "stage_failed", name);
                if (elapsed is null)
                    logger.LogInformation("Block step {Step} started", name);
                else if (error is null)
                    logger.LogInformation("Block step {Step} finished in {ElapsedMs} ms", name, elapsed.Value.TotalMilliseconds);
                else
                    logger.LogError(error, "Block step {Step} failed after {ElapsedMs} ms", name, elapsed.Value.TotalMilliseconds);
            })
                .Add(repositoryBlock)
                .Add(indexingBlock)
                .Add(graphBlock)
                .AddSemanticIndexing(indexingBlock)
                .Add(graphBlock);

            if (vectorizeOptions.Value.Enabled && services.GetService<IVectorizeBlock>() is { } vectorizeBlock)
                pipeline.Add(vectorizeBlock);

            var context = await pipeline.RunAsync(new BlockContext(location), stoppingToken).ConfigureAwait(false);
            logger.LogInformation("Block indexing completed with index {IndexId} and {NodeCount} graph nodes",
                context.IndexId, context.Graph?.Nodes.Count ?? 0);
            progress?.Write("completed");
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            activity?.SetStatus(ActivityStatusCode.Error, "Cancelled");
            logger.LogInformation("Block indexing was cancelled");
            progress?.Write("cancelled");
        }
        catch (Exception exception)
        {
            activity?.SetStatus(ActivityStatusCode.Error, exception.GetType().Name);
            logger.LogError(exception, "Block indexing failed");
            progress?.Write("failed");
            Environment.ExitCode = 1;
        }
        finally
        {
            lifetime.StopApplication();
        }
    }
}
