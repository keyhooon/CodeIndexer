using CodeGraph.Blocks;
using CodeGraph.Domain;
using CodeGraph.Persistence.Abstractions;
using CodeIndexer.Agent.Abstractions;
using CodeIndexer.Blocks.Abstractions;
using CodeIndexer.Blocks.Tests.Support;
using CodeIndexer.Persistence.Abstractions;
using CodeIndexing.Roslyn.Blocks;
using CodeRepository.Abstractions;
using CodeVectorize.Abstractions;
using CodeVectorize.Blocks;
using CodeVectorize.Persistence.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace CodeIndexer.Blocks.Tests;

public sealed class SemanticBlockTests
{
    [Fact]
    public void RegistrationResolvesSemanticAndSyntaxGraphBlocks()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<ISemanticNodeIndexer>(new FakeSemanticNodeIndexer(Fixtures.SemanticIndex));
        services.AddSingleton<ISemanticGraphIndexer>(new FakeSemanticGraphIndexer(Fixtures.SemanticIndex));
        services.AddBlocks(new ConfigurationBuilder().Build())
            .AddSyntaxGraph()
            .AddSemanticNodes()
            .AddSemanticEdges();

        using var provider = services.BuildServiceProvider();

        Assert.IsType<SyntaxGraphBlock>(provider.GetRequiredService<ISyntaxGraphBlock>());
        Assert.IsType<SemanticNodeBlock>(provider.GetRequiredService<ISemanticNodeBlock>());
        Assert.IsType<SemanticEdgeBlock>(provider.GetRequiredService<ISemanticEdgeBlock>());
    }

    [Fact]
    public async Task SyntaxGraphBlockProjectsAndSavesSyntaxGraph()
    {
        var store = new RecordingGraphStore();
        var block = new SyntaxGraphBlock(
            new ServiceCollection().AddSingleton<IGraphStore>(store).BuildServiceProvider(),
            NullLogger<SyntaxGraphBlock>.Instance);

        var projected = await block.ProjectAsync(Fixtures.CodeIndex, "index-1");

        Assert.Equal("index-1", projected.GraphId);
        Assert.Equal("index-1", store.SavedGraphId);
        Assert.NotNull(store.SavedGraph);
        Assert.Null(projected.Graph.SemanticCreatedAtUtc);
    }

    [Fact]
    public async Task SyntaxGraphBlockReusesStoredSyntaxGraphForSameIndex()
    {
        var storedGraph = CodeGraphProjector.ToGraph(Fixtures.CodeIndex);
        var store = new RecordingGraphStore
        {
            Stored = new StoredGraph("index-1", storedGraph, DateTimeOffset.UnixEpoch)
        };
        var block = new SyntaxGraphBlock(
            new ServiceCollection().AddSingleton<IGraphStore>(store).BuildServiceProvider(),
            NullLogger<SyntaxGraphBlock>.Instance);

        var projected = await block.ProjectAsync(Fixtures.CodeIndex, "index-1");

        Assert.Same(storedGraph, projected.Graph);
        Assert.Null(store.SavedGraph);
    }

    [Fact]
    public async Task SyntaxGraphBlockReprojectsWhenStoredGraphHasSemanticData()
    {
        var combined = CodeGraphProjector.ToGraph(Fixtures.CodeIndex, Fixtures.SemanticIndex, "index-1");
        var store = new RecordingGraphStore
        {
            Stored = new StoredGraph("index-1", combined, DateTimeOffset.UnixEpoch)
        };
        var block = new SyntaxGraphBlock(
            new ServiceCollection().AddSingleton<IGraphStore>(store).BuildServiceProvider(),
            NullLogger<SyntaxGraphBlock>.Instance);

        var projected = await block.ProjectAsync(Fixtures.CodeIndex, "index-1");

        Assert.Null(projected.Graph.SemanticCreatedAtUtc);
        Assert.NotNull(store.SavedGraph);
        Assert.Null(store.SavedGraph!.SemanticCreatedAtUtc);
    }

    [Fact]
    public async Task SyntaxGraphBlockReprojectsWhenStoredGraphIsFromAnotherIndex()
    {
        var stale = CodeGraphProjector.ToGraph(Fixtures.CodeIndex with
        {
            CreatedAtUtc = DateTimeOffset.UnixEpoch.AddMinutes(1)
        });
        var store = new RecordingGraphStore
        {
            Stored = new StoredGraph("index-1", stale, DateTimeOffset.UnixEpoch)
        };
        var block = new SyntaxGraphBlock(
            new ServiceCollection().AddSingleton<IGraphStore>(store).BuildServiceProvider(),
            NullLogger<SyntaxGraphBlock>.Instance);

        var projected = await block.ProjectAsync(Fixtures.CodeIndex, "index-1");

        Assert.Equal(Fixtures.CodeIndex.CreatedAtUtc, projected.Graph.CreatedAtUtc);
        Assert.NotNull(store.SavedGraph);
    }

    [Fact]
    public async Task SemanticNodeBlockSavesSemanticIndexAndVectors()
    {
        var semanticStore = new RecordingSemanticIndexStore();
        var vectorStore = new RecordingVectorStore();
        var services = new ServiceCollection()
            .AddSingleton<ISemanticIndexStore>(semanticStore)
            .AddSingleton<IVectorStore>(vectorStore)
            .AddSingleton<ISemanticVectorizer>(new FakeSemanticVectorizer(Fixtures.VectorizeResult))
            .BuildServiceProvider();
        var block = new SemanticNodeBlock(
            new FakeSemanticNodeIndexer(Fixtures.SemanticIndex), services, NullLogger<SemanticNodeBlock>.Instance);

        var result = await block.IndexAsync(new RepositoryLocation("/repo/sample"), Fixtures.CodeIndex, "index-1");

        Assert.Single(semanticStore.Saved);
        Assert.Equal("semantic:index-1", vectorStore.SavedKey);
        Assert.NotNull(result.Vectors);
    }

    [Fact]
    public async Task SemanticEdgeBlockSavesEnrichedIndexCombinedGraphAndVectors()
    {
        var semanticStore = new RecordingSemanticIndexStore();
        var graphStore = new RecordingGraphStore();
        var vectorStore = new RecordingVectorStore();
        var services = new ServiceCollection()
            .AddSingleton<ISemanticIndexStore>(semanticStore)
            .AddSingleton<IGraphStore>(graphStore)
            .AddSingleton<IVectorStore>(vectorStore)
            .AddSingleton<ISemanticVectorizer>(new FakeSemanticVectorizer(Fixtures.VectorizeResult))
            .BuildServiceProvider();
        var block = new SemanticEdgeBlock(
            new FakeSemanticGraphIndexer(Fixtures.SemanticIndex), services, NullLogger<SemanticEdgeBlock>.Instance);

        var result = await block.IndexAsync(Fixtures.CodeIndex, Fixtures.SemanticIndex, "index-1");

        Assert.Single(semanticStore.Saved);
        Assert.Equal("index-1", graphStore.SavedGraphId);
        Assert.Equal("semantic:index-1", vectorStore.SavedKey);
        Assert.NotNull(result.Graph);
    }
}
