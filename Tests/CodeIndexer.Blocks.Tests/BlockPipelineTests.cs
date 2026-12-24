using CodeGraph.Blocks;
using CodeGraph.Persistence.Abstractions;
using CodeIndexer.Blocks.Abstractions;
using CodeIndexer.Blocks.Tests.Support;
using CodeIndexing.Abstractions;
using CodeIndexing.Blocks;
using CodeRepository.Abstractions;
using CodeRepository.Blocks;
using CodeVectorize.Abstractions;
using CodeVectorize.Blocks;
using CodeVectorize.Persistence.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace CodeIndexer.Blocks.Tests;

public sealed class BlockPipelineTests
{
    [Fact]
    public async Task BlockPipelineRunsStepsInOrder()
    {
        var order = new List<string>();
        var pipeline = new BlockPipeline()
            .Add("first", (context, _) =>
            {
                order.Add("first");
                return Task.FromResult(context);
            })
            .Add("second", (context, _) =>
            {
                order.Add("second");
                return Task.FromResult(context);
            });

        var context = await pipeline.RunAsync(new BlockContext(new RepositoryLocation("/repo/sample")));

        Assert.Equal(["first", "second"], order);
        Assert.Equal("/repo/sample", context.Location.Location);
    }

    [Fact]
    public async Task BlockPipelineReportsStepLifecycleToObserver()
    {
        var observations = new List<(string Name, bool Finished)>();
        var pipeline = new BlockPipeline((name, elapsed, _) => observations.Add((name, elapsed is not null)))
            .Add("step", (context, _) => Task.FromResult(context));

        await pipeline.RunAsync(new BlockContext(new RepositoryLocation("/repo/sample")));

        Assert.Equal([("step", false), ("step", true)], observations);
    }

    [Fact]
    public async Task BlockPipelineRunsFacadesEndToEnd()
    {
        var graphStore = new RecordingGraphStore();
        var vectorStore = new RecordingVectorStore();
        var services = new ServiceCollection()
            .AddSingleton<ISemanticCodeIndexer>(new FakeSemanticCodeIndexer(Fixtures.SemanticIndex))
            .AddSingleton<IGraphStore>(graphStore)
            .AddSingleton<IVectorStore>(vectorStore)
            .BuildServiceProvider();

        var repositoryBlock = new RepositoryBlock(
            new FakeRepositoryProvider(Fixtures.Snapshot), services, NullLogger<RepositoryBlock>.Instance);
        var indexingBlock = new IndexingBlock(
            new FakeCodeIndexer(Fixtures.CodeIndex), services, NullLogger<IndexingBlock>.Instance);
        var graphBlock = new GraphBlock(services, NullLogger<GraphBlock>.Instance);
        var vectorizeBlock = new VectorizeBlock(
            new FakeSemanticVectorizer(Fixtures.VectorizeResult), services, NullLogger<VectorizeBlock>.Instance);

        var pipeline = new BlockPipeline()
            .Add(repositoryBlock)
            .Add(indexingBlock)
            .Add(graphBlock)
            .AddSemanticIndexing(indexingBlock)
            .Add(graphBlock)
            .Add(vectorizeBlock);

        var context = await pipeline.RunAsync(new BlockContext(new RepositoryLocation("/repo/sample")));

        Assert.NotNull(context.Snapshot);
        Assert.NotNull(context.Syntax);
        Assert.NotNull(context.IndexId);
        Assert.NotNull(context.Semantic);
        Assert.NotNull(context.Graph);
        Assert.NotNull(context.Vectors);
        Assert.Equal(context.IndexId, graphStore.SavedGraphId);
        Assert.Equal("semantic:" + context.IndexId, vectorStore.SavedKey);
    }
}
