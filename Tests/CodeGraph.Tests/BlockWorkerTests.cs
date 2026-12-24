using CodeGraph.Blocks;
using CodeGraph.Persistence.Abstractions;
using CodeGraph.Tests.Support;
using CodeIndexer.Blocks.Abstractions;
using CodeIndexer.Semantic.Domain;
using CodeIndexer.Syntax.Domain;
using CodeIndexer.Worker;
using CodeIndexing.Abstractions;
using CodeIndexing.Blocks;
using CodeIndexing.Tests.Support;
using CodeRepository.Abstractions;
using CodeRepository.Blocks;
using CodeRepository.FileSystem;
using CodeVectorize.Abstractions;
using CodeVectorize.Blocks;
using CodeVectorize.Domain;
using CodeVectorize.Persistence.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace CodeGraph.Tests;

public sealed class BlockWorkerTests
{
    [Fact]
    public async Task BlockWorkerRunsRepositoryIndexingGraphAndVectorBlocks()
    {
        using var workspace = new IndexingWorkspace();
        var graphStore = new RecordingGraphStore();
        var vectorStore = new RecordingVectorStore();
        var services = new ServiceCollection()
            .AddSingleton<IGraphStore>(graphStore)
            .AddSingleton<IVectorStore>(vectorStore)
            .AddSingleton<ISemanticCodeIndexer>(new RecordingIndexer())
            .AddSingleton<IVectorizeBlock>(provider => new VectorizeBlock(
                new RecordingVectorizer(), provider, NullLogger<VectorizeBlock>.Instance))
            .BuildServiceProvider();

        var repositoryProvider = new FileSystemRepositoryProvider(
            Options.Create(new RepositoryOptions { ExcludedDirectories = [".git"] }));
        var repositoryBlock = new RepositoryBlock(repositoryProvider, services,
            NullLogger<RepositoryBlock>.Instance);
        var indexingBlock = new IndexingBlock(workspace.FileSystemIndexer(), services,
            NullLogger<IndexingBlock>.Instance);
        var graphBlock = new GraphBlock(services, NullLogger<GraphBlock>.Instance);

        using var lifetime = new TestLifetime();
        using var worker = new BlockIndexWorker(repositoryBlock, indexingBlock, graphBlock, services,
            Options.Create(new RepositoryOptions { Location = workspace.RepositoryPath }),
            Options.Create(new CodeVectorizeOptions { Enabled = true }),
            lifetime, NullLogger<BlockIndexWorker>.Instance);

        await worker.StartAsync(CancellationToken.None);
        await worker.ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(15));

        Assert.NotNull(graphStore.Graph);
        Assert.NotNull(vectorStore.Vectors);
        Assert.NotNull(graphStore.Graph!.SemanticCreatedAtUtc);
        Assert.Equal(graphStore.Graph!.SemanticCreatedAtUtc, vectorStore.Vectors!.CreatedAtUtc);
        Assert.Contains(graphStore.Graph.Edges, edge => edge.Kind == "DESCRIBES_CODE" && edge.IsResolved);
    }

    private sealed class RecordingIndexer : ISemanticCodeIndexer
    {
        public Task<SemanticIndex> IndexAsync(RepositoryLocation location, CodeIndex syntaxIndex,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(SemanticGraphFixture.Create(syntaxIndex));
    }

    private sealed class RecordingVectorizer : ISemanticVectorizer
    {
        public Task<VectorizeResult> VectorizeAsync(SemanticIndex index, CancellationToken cancellationToken = default) =>
            Task.FromResult(new VectorizeResult(index.Repository, "test", index.EnumerateEntities()
                .Select(entity => new CodeVector("semantic:" + entity.Id, entity.Name, "", [1f, 0f], "test"))
                .Concat((index.Groups ?? []).Select(group =>
                    new CodeVector("semantic-group:" + group.Id, group.Name, "", [1f, 0f], "test")))
                .ToArray(), index.CreatedAtUtc));

        public Task<IReadOnlyList<float>> EmbedQueryAsync(string query,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<float>>([1f, 0f]);
    }

    private sealed class RecordingGraphStore : IGraphStore
    {
        public CodeGraph.Domain.CodeGraph? Graph { get; private set; }

        public Task InitializeAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task SaveGraphAsync(string graphId, CodeGraph.Domain.CodeGraph graph,
            CancellationToken cancellationToken = default)
        {
            Graph = graph;
            return Task.CompletedTask;
        }

        public Task<StoredGraph?> LoadGraphAsync(string graphId, CancellationToken cancellationToken = default) =>
            Task.FromResult<StoredGraph?>(null);

        public Task<IReadOnlyList<StoredGraphSummary>> ListGraphsAsync(
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<StoredGraphSummary>>([]);
    }

    private sealed class RecordingVectorStore : IVectorStore
    {
        public VectorizeResult? Vectors { get; private set; }

        public Task InitializeAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task SaveVectorsAsync(string indexId, VectorizeResult result,
            CancellationToken cancellationToken = default)
        {
            Vectors = result;
            return Task.CompletedTask;
        }

        public Task<StoredVectorSet?> LoadVectorsAsync(string indexId, CancellationToken cancellationToken = default) =>
            Task.FromResult<StoredVectorSet?>(null);

        public Task<IReadOnlyList<StoredVectorSetSummary>> ListVectorSetsAsync(
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<StoredVectorSetSummary>>([]);
    }

    private sealed class TestLifetime : IHostApplicationLifetime, IDisposable
    {
        private readonly CancellationTokenSource _stopping = new();
        public CancellationToken ApplicationStarted => CancellationToken.None;
        public CancellationToken ApplicationStopping => _stopping.Token;
        public CancellationToken ApplicationStopped => CancellationToken.None;
        public void StopApplication() => _stopping.Cancel();
        public void Dispose() => _stopping.Dispose();
    }
}
