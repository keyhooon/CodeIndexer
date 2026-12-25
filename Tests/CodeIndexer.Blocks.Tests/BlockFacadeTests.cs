using CodeGraph.Blocks;
using CodeGraph.Persistence.Abstractions;
using CodeIndexer.Blocks.Abstractions;
using CodeIndexer.Blocks.Tests.Support;
using CodeIndexer.Persistence.Abstractions;
using CodeIndexing.Abstractions;
using CodeIndexing.Blocks;
using CodeRepository.Abstractions;
using CodeRepository.Blocks;
using CodeRepository.Persistence.Abstractions;
using CodeVectorize.Abstractions;
using CodeVectorize.Blocks;
using CodeVectorize.Persistence.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace CodeIndexer.Blocks.Tests;

public sealed class BlockFacadeTests
{
    [Fact]
    public void RegistrationResolvesEveryModuleBlock()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IRepositoryProvider>(new FakeRepositoryProvider(Fixtures.Snapshot));
        services.AddSingleton<ICodeIndexer>(new FakeCodeIndexer(Fixtures.CodeIndex));
        services.AddSingleton<ISemanticVectorizer>(new FakeSemanticVectorizer(Fixtures.VectorizeResult));
        services.AddBlocks(new ConfigurationBuilder().Build())
            .AddRepository()
            .AddIndexing()
            .AddGraph()
            .AddVectorize();

        using var provider = services.BuildServiceProvider();

        Assert.IsType<RepositoryBlock>(provider.GetRequiredService<IRepositoryBlock>());
        Assert.IsType<IndexingBlock>(provider.GetRequiredService<IIndexingBlock>());
        Assert.IsType<GraphBlock>(provider.GetRequiredService<IGraphBlock>());
        Assert.IsType<VectorizeBlock>(provider.GetRequiredService<IVectorizeBlock>());
    }

    [Fact]
    public async Task RepositoryBlockSavesSnapshotWhenStoreIsRegistered()
    {
        var store = new RecordingRepositoryStore();
        var block = new RepositoryBlock(
            new FakeRepositoryProvider(Fixtures.Snapshot),
            new ServiceCollection().AddSingleton<IRepositoryStore>(store).BuildServiceProvider(),
            NullLogger<RepositoryBlock>.Instance);

        var capture = await block.CaptureAsync(new RepositoryLocation("/repo/sample"));

        Assert.Equal("snap-1", capture.SnapshotId);
        Assert.Single(store.Saved);
    }

    [Fact]
    public async Task RepositoryBlockSkipsPersistenceWithoutStore()
    {
        var block = new RepositoryBlock(
            new FakeRepositoryProvider(Fixtures.Snapshot),
            new ServiceCollection().BuildServiceProvider(),
            NullLogger<RepositoryBlock>.Instance);

        var capture = await block.CaptureAsync(new RepositoryLocation("/repo/sample"));

        Assert.Null(capture.SnapshotId);
    }

    [Fact]
    public async Task IndexingBlockFallsBackToDeterministicKeyWithoutStore()
    {
        var block = new IndexingBlock(
            new FakeCodeIndexer(Fixtures.CodeIndex),
            new ServiceCollection().BuildServiceProvider(),
            NullLogger<IndexingBlock>.Instance);

        var indexed = await block.IndexAsync(new RepositoryLocation("/repo/sample"));

        Assert.Equal(CodeIndexKeys.ForIndex(Fixtures.Descriptor), indexed.IndexId);
    }

    [Fact]
    public async Task IndexingBlockUsesStoreKeyWhenStoreIsRegistered()
    {
        var store = new RecordingCodeIndexStore();
        var block = new IndexingBlock(
            new FakeCodeIndexer(Fixtures.CodeIndex),
            new ServiceCollection().AddSingleton<ICodeIndexStore>(store).BuildServiceProvider(),
            NullLogger<IndexingBlock>.Instance);

        var indexed = await block.IndexAsync(new RepositoryLocation("/repo/sample"));

        Assert.Equal("index-1", indexed.IndexId);
        Assert.Single(store.Saved);
    }

    [Fact]
    public async Task IndexingBlockReusesStoredIndexForPinnedRevision()
    {
        var indexId = CodeIndexKeys.ForIndex(Fixtures.Descriptor);
        var store = new RecordingCodeIndexStore
        {
            Stored = new StoredCodeIndex(indexId, Fixtures.CodeIndex, DateTimeOffset.UnixEpoch)
        };
        var indexer = new FakeCodeIndexer(Fixtures.CodeIndex);
        var services = new ServiceCollection()
            .AddSingleton<ICodeIndexStore>(store)
            .AddSingleton<IRepositoryProvider>(new FakeRepositoryProvider(Fixtures.PinnedSnapshot))
            .BuildServiceProvider();
        var block = new IndexingBlock(indexer, services, NullLogger<IndexingBlock>.Instance);

        var indexed = await block.IndexAsync(new RepositoryLocation("/repo/sample", "rev-1"));

        Assert.Equal(0, indexer.Calls);
        Assert.Equal(indexId, indexed.IndexId);
        Assert.Same(Fixtures.CodeIndex, indexed.Index);
        Assert.Empty(store.Saved);
    }

    [Fact]
    public async Task IndexingBlockReusesStoredIndexFromPinnedSnapshotInContext()
    {
        var indexId = CodeIndexKeys.ForIndex(Fixtures.Descriptor);
        var store = new RecordingCodeIndexStore
        {
            Stored = new StoredCodeIndex(indexId, Fixtures.CodeIndex, DateTimeOffset.UnixEpoch)
        };
        var indexer = new FakeCodeIndexer(Fixtures.CodeIndex);
        var services = new ServiceCollection().AddSingleton<ICodeIndexStore>(store).BuildServiceProvider();
        var block = new IndexingBlock(indexer, services, NullLogger<IndexingBlock>.Instance);
        var context = new BlockContext(new RepositoryLocation("/repo/sample", "rev-1"))
        {
            Snapshot = Fixtures.PinnedSnapshot
        };

        await block.ExecuteAsync(context);

        Assert.Equal(0, indexer.Calls);
        Assert.Equal(indexId, context.IndexId);
        Assert.Same(Fixtures.CodeIndex, context.Syntax);
    }

    [Fact]
    public async Task IndexingBlockDoesNotReuseWorkingTreeSnapshot()
    {
        var workingTreeKey = CodeIndexKeys.ForIndex(Fixtures.Descriptor with { Revision = null });
        var store = new RecordingCodeIndexStore
        {
            Stored = new StoredCodeIndex(workingTreeKey, Fixtures.CodeIndex, DateTimeOffset.UnixEpoch)
        };
        var indexer = new FakeCodeIndexer(Fixtures.CodeIndex);
        var services = new ServiceCollection().AddSingleton<ICodeIndexStore>(store).BuildServiceProvider();
        var block = new IndexingBlock(indexer, services, NullLogger<IndexingBlock>.Instance);
        var context = new BlockContext(new RepositoryLocation("/repo/sample"))
        {
            Snapshot = Fixtures.Snapshot
        };

        await block.ExecuteAsync(context);

        Assert.Equal(1, indexer.Calls);
        Assert.Single(store.Saved);
    }

    [Fact]
    public async Task IndexingBlockPersistsSemanticIndexWhenIndexerAndStoreAreRegistered()
    {
        var store = new RecordingSemanticIndexStore();
        var services = new ServiceCollection()
            .AddSingleton<ISemanticCodeIndexer>(new FakeSemanticCodeIndexer(Fixtures.SemanticIndex))
            .AddSingleton<ISemanticIndexStore>(store)
            .BuildServiceProvider();
        var block = new IndexingBlock(
            new FakeCodeIndexer(Fixtures.CodeIndex),
            services,
            NullLogger<IndexingBlock>.Instance);

        var semantic = await block.IndexSemanticAsync(new RepositoryLocation("/repo/sample"), Fixtures.CodeIndex,
            "index-1");

        Assert.NotNull(semantic);
        Assert.Single(store.Saved);
    }

    [Fact]
    public async Task GraphBlockProjectsAndSavesGraph()
    {
        var store = new RecordingGraphStore();
        var block = new GraphBlock(
            new ServiceCollection().AddSingleton<IGraphStore>(store).BuildServiceProvider(),
            NullLogger<GraphBlock>.Instance);

        var projected = await block.ProjectAsync(Fixtures.CodeIndex, "index-1");

        Assert.Equal("index-1", projected.GraphId);
        Assert.Equal("index-1", store.SavedGraphId);
        Assert.NotNull(store.SavedGraph);
        Assert.Empty(projected.Graph.Nodes);
    }

    [Fact]
    public async Task GraphBlockExecuteDispatchesSyntaxProjection()
    {
        var block = new GraphBlock(
            new ServiceCollection().BuildServiceProvider(),
            NullLogger<GraphBlock>.Instance);

        var projected = await block.ExecuteAsync(new GraphProjectionRequest(Fixtures.CodeIndex, "index-1"));

        Assert.Equal("index-1", projected.GraphId);
    }

    [Fact]
    public async Task VectorizeBlockStoresVectorsUnderSemanticKey()
    {
        var store = new RecordingVectorStore();
        var block = new VectorizeBlock(
            new FakeSemanticVectorizer(Fixtures.VectorizeResult),
            new ServiceCollection().AddSingleton<IVectorStore>(store).BuildServiceProvider(),
            NullLogger<VectorizeBlock>.Instance);

        var vectorized = await block.VectorizeAsync(Fixtures.SemanticIndex, "index-1");

        Assert.Equal("semantic:index-1", vectorized.VectorSetId);
        Assert.Equal("semantic:index-1", store.SavedKey);
        Assert.NotNull(store.SavedResult);
    }
}
