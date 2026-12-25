using CodeGraph.Persistence.Abstractions;
using CodeGraph.Persistence.Sqlite;
using CodeGraph.Tests.Integration;
using CodeGraph.Tests.Support;
using CodeIndexer.Agent.Abstractions;
using CodeIndexer.Persistence.Abstractions;
using CodeIndexer.Semantic.Domain;
using CodeIndexer.Worker;
using CodeIndexing.Abstractions;
using CodeIndexing.Agent;
using CodeIndexing.Tests.Support;
using CodeRepository.Abstractions;
using CodeRepository.Persistence.Abstractions;
using CodeVectorize.Abstractions;
using CodeVectorize.Domain;
using CodeVectorize.Persistence.Abstractions;
using CodeVectorize.Persistence.Qdrant;
using CodeVectorize.Persistence.Sqlite;
using CodeVectorize.Semantic;
using CodeIndexer.Pipeline;
using System.Collections.Concurrent;
using System.Diagnostics;
using CodeIndexer.Syntax.Domain;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OllamaSharp;
using Qdrant.Client;
using Xunit;

namespace CodeGraph.Tests;

public sealed class WorkerPipelineTests
{
    [Fact]
    public async Task FilesystemRepositoryFlowsThroughPipelineIntoSqliteWithTraces()
    {
        using var workspace = new IndexingWorkspace();
        var events = new List<string>();
        var graphOptions = Options.Create(new GraphStoreOptions { Enabled = true, Provider = "sqlite",
            ConnectionString = $"Data Source={Path.Combine(workspace.Root, "integration-graph.db")};Pooling=False" });
        var vectorOptions = Options.Create(new VectorStoreOptions { Enabled = true, Provider = "sqlite",
            ConnectionString = $"Data Source={Path.Combine(workspace.Root, "integration-vectors.db")};Pooling=False" });
        var graphStore = new SqliteGraphStore(graphOptions, NullLogger<SqliteGraphStore>.Instance);
        var vectorStore = new SqliteVectorStore(vectorOptions, NullLogger<SqliteVectorStore>.Instance);
        var services = new ServiceCollection()
            .AddSingleton<IGraphStore>(graphStore).AddSingleton<IVectorStore>(vectorStore)
            .AddSingleton<ISemanticVectorSearch>(new StoredVectorSearch(vectorStore))
            .AddSingleton<ISemanticVectorizer>(new RecordingVectorizer(events))
            .AddSingleton<ISemanticCodeIndexer>(new RecordingIndexer(events))
            .AddSingleton<ISemanticGroupRefiner>(new RecordingRefiner(events))
            .BuildServiceProvider();
        var activities = new ConcurrentBag<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == PipelineTelemetry.SourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activities.Add
        };
        ActivitySource.AddActivityListener(listener);
        using var lifetime = new TestLifetime();
        using var worker = new IndexWorker(workspace.FileSystemIndexer(), services,
            Options.Create(new RepositoryOptions { Location = workspace.RepositoryPath }),
            Options.Create(new CodeVectorizeOptions { Enabled = true }),
            Options.Create(new CodeIndexStoreOptions { Enabled = false }),
            Options.Create(new RepositoryStoreOptions { Enabled = false }), graphOptions, vectorOptions,
            Options.Create(new IndexPipelineOptions { RefinementIterations = 2, SimilarityThreshold = 0.5f }),
            lifetime, NullLogger<IndexWorker>.Instance);
        await worker.StartAsync(CancellationToken.None);
        await worker.ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(15));
        var graphId = Assert.Single(await graphStore.ListGraphsAsync()).Id;
        var graph = (await graphStore.LoadGraphAsync(graphId))!.Graph;
        var vectors = (await vectorStore.LoadVectorsAsync("semantic:" + graphId))!.Result;
        Assert.Contains(graph.Edges, edge => edge.Kind == "DESCRIBES_CODE" && edge.IsResolved);
        Assert.Contains(graph.Edges, edge => edge.Kind == "HAS_MEMBER" && edge.IsResolved);
        Assert.Equal(graph.SemanticCreatedAtUtc, vectors.CreatedAtUtc);
        Assert.Equal(2, events.Count(item => item == "refine"));
        var root = Assert.Single(activities, activity => activity.OperationName == "repository-indexing");
        var steps = activities.Where(activity => activity.TraceId == root.TraceId && activity.ParentSpanId == root.SpanId).ToArray();
        Assert.Equal(11, steps.Length);
        Assert.Contains(steps, activity => activity.OperationName == "semantic-refinement-2");
        Assert.All(steps, activity => Assert.Equal(ActivityStatusCode.Unset, activity.Status));
    }

    [AgentServicesFact]
    public async Task WorkerRefinesAndReembedsWithOllamaAndQdrant()
    {
        using var workspace = new IndexingWorkspace();
        var events = new List<string>();
        var endpoint = Environment.GetEnvironmentVariable("CODEINDEXER_TEST_QDRANT_URI")!;
        var apiKey = Environment.GetEnvironmentVariable("CODEINDEXER_TEST_QDRANT_API_KEY");
        var prefix = "worker_pipeline_test_" + Guid.NewGuid().ToString("N");
        var vectorOptions = Options.Create(new VectorStoreOptions { Enabled = true, Provider = "qdrant",
            ConnectionString = endpoint, ApiKey = apiKey ?? string.Empty, CollectionPrefix = prefix, Distance = "Cosine" });
        using var qdrant = new QdrantVectorStore(vectorOptions, NullLogger<QdrantVectorStore>.Instance);
        using var cleanup = new QdrantClient(new Uri(endpoint), apiKey: apiKey);
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        using var chat = new OllamaApiClient(new Uri("http://127.0.0.1:11434"), "qwen3.5:4b");
        var vectorizeOptions = Options.Create(new CodeVectorizeOptions { Enabled = true, Model = "bge-m3:latest",
            OllamaEndpoint = "http://127.0.0.1:11434" });
        var graphOptions = Options.Create(new GraphStoreOptions { Enabled = true, Provider = "sqlite",
            ConnectionString = $"Data Source={Path.Combine(workspace.Root, "graph.db")};Pooling=False" });
        var graphStore = new SqliteGraphStore(graphOptions, NullLogger<SqliteGraphStore>.Instance);
        var refiner = new CountingRefiner(new SemanticGroupRefiner(chat,
            Options.Create(new SemanticAgentOptions { Model = "qwen3.5:4b" })));
        var services = new ServiceCollection()
            .AddSingleton<IGraphStore>(graphStore).AddSingleton<IVectorStore>(qdrant)
            .AddSingleton<ISemanticVectorSearch>(qdrant)
            .AddSingleton<ISemanticVectorizer>(new OllamaSemanticVectorizer(http, vectorizeOptions))
            .AddSingleton<ISemanticCodeIndexer>(new RecordingIndexer(events))
            .AddSingleton<ISemanticGroupRefiner>(refiner)
            .BuildServiceProvider();
        using var lifetime = new TestLifetime();
        using var worker = new IndexWorker(workspace.FileSystemIndexer(), services,
            Options.Create(new RepositoryOptions { Location = workspace.RepositoryPath }), vectorizeOptions,
            Options.Create(new CodeIndexStoreOptions { Enabled = false }),
            Options.Create(new RepositoryStoreOptions { Enabled = false }), graphOptions, vectorOptions,
            Options.Create(new IndexPipelineOptions { RefinementIterations = 2, SimilarityThreshold = -1 }),
            lifetime, NullLogger<IndexWorker>.Instance);
        try
        {
            await worker.StartAsync(CancellationToken.None);
            await worker.ExecuteTask!.WaitAsync(TimeSpan.FromMinutes(5));
            Assert.Equal(2, refiner.CompletedCalls);
            var graphs = await graphStore.ListGraphsAsync();
            var stored = await graphStore.LoadGraphAsync(Assert.Single(graphs).Id);
            Assert.NotNull(stored?.Graph.SemanticCreatedAtUtc);
            var vectors = await qdrant.LoadVectorsAsync("semantic:" + stored!.Id);
            Assert.NotNull(vectors);
            Assert.Equal(stored.Graph.SemanticCreatedAtUtc, vectors.Result.CreatedAtUtc);
        }
        finally
        {
            foreach (var name in (await cleanup.ListCollectionsAsync()).Where(name => name.StartsWith(prefix + "_", StringComparison.Ordinal)))
                await cleanup.DeleteCollectionAsync(name);
        }
    }

    [Fact]
    public async Task WorkerRunsGraphEmbeddingAndRefinementForEveryIteration()
    {
        using var workspace = new IndexingWorkspace();
        var events = new List<string>();
        var store = new RecordingStores(events);
        var services = new ServiceCollection()
            .AddSingleton<IGraphStore>(store).AddSingleton<IVectorStore>(store)
            .AddSingleton<ISemanticVectorSearch>(store)
            .AddSingleton<ISemanticVectorizer>(new RecordingVectorizer(events))
            .AddSingleton<ISemanticCodeIndexer>(new RecordingIndexer(events))
            .AddSingleton<ISemanticGroupRefiner>(new RecordingRefiner(events))
            .BuildServiceProvider();
        using var lifetime = new TestLifetime();
        using var worker = new IndexWorker(workspace.FileSystemIndexer(), services,
            Options.Create(new RepositoryOptions { Location = workspace.RepositoryPath }),
            Options.Create(new CodeVectorizeOptions { Enabled = true }),
            Options.Create(new CodeIndexStoreOptions { Enabled = false }),
            Options.Create(new RepositoryStoreOptions { Enabled = false }),
            Options.Create(new GraphStoreOptions { Enabled = true }),
            Options.Create(new VectorStoreOptions { Enabled = true }),
            Options.Create(new IndexPipelineOptions { RefinementIterations = 2, SimilarityThreshold = 0.5f }),
            lifetime, NullLogger<IndexWorker>.Instance);
        await worker.StartAsync(CancellationToken.None);
        await worker.ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(15));
        Assert.Equal(["syntax-graph", "semantic", "semantic-graph", "embed", "save-vectors", "refine",
            "semantic-graph", "embed", "save-vectors", "refine", "semantic-graph", "embed", "save-vectors"], events);
        Assert.NotNull(store.Graph);
        Assert.Equal(store.Graph!.SemanticCreatedAtUtc, store.Vectors!.CreatedAtUtc);
    }

    private sealed class RecordingIndexer(List<string> events) : ISemanticCodeIndexer
    {
        public Task<SemanticIndex> IndexAsync(RepositoryLocation location, CodeIndex syntaxIndex, CancellationToken cancellationToken = default)
        {
            events.Add("semantic");
            return Task.FromResult(SemanticGraphFixture.Create(syntaxIndex));
        }
    }

    private sealed class RecordingRefiner(List<string> events) : ISemanticGroupRefiner
    {
        public Task<SemanticIndex> RefineAsync(SemanticIndex index, IReadOnlyList<string> entityIds, CancellationToken cancellationToken = default)
        {
            events.Add("refine");
            return Task.FromResult(index with { CreatedAtUtc = DateTimeOffset.UtcNow });
        }
    }

    private sealed class CountingRefiner(ISemanticGroupRefiner inner) : ISemanticGroupRefiner
    {
        public int CompletedCalls { get; private set; }
        public async Task<SemanticIndex> RefineAsync(SemanticIndex index, IReadOnlyList<string> entityIds,
            CancellationToken cancellationToken = default)
        {
            var result = await inner.RefineAsync(index, entityIds, cancellationToken);
            CompletedCalls++;
            return result;
        }
    }

    private sealed class RecordingVectorizer(List<string> events) : ISemanticVectorizer
    {
        public Task<VectorizeResult> VectorizeAsync(SemanticIndex index, CancellationToken cancellationToken = default)
        {
            events.Add("embed");
            return Task.FromResult(new VectorizeResult(index.Repository, "test", index.EnumerateEntities()
                .Select(entity => new CodeVector("semantic:" + entity.Id, entity.Name, "", [1f, 0f], "test"))
                .Concat((index.Groups ?? []).Select(group => new CodeVector("semantic-group:" + group.Id, group.Name, "", [1f, 0f], "test")))
                .ToArray(), index.CreatedAtUtc));
        }
        public Task<IReadOnlyList<float>> EmbedQueryAsync(string query, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<float>>([1f, 0f]);
    }

    private sealed class RecordingStores(List<string> events) : IGraphStore, IVectorStore, ISemanticVectorSearch
    {
        public CodeGraph.Domain.CodeGraph? Graph { get; private set; }
        public VectorizeResult? Vectors { get; private set; }
        public Task InitializeAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task SaveGraphAsync(string graphId, CodeGraph.Domain.CodeGraph graph, CancellationToken cancellationToken = default)
        {
            Graph = graph;
            events.Add(graph.SemanticCreatedAtUtc is null ? "syntax-graph" : "semantic-graph");
            return Task.CompletedTask;
        }
        public Task<StoredGraph?> LoadGraphAsync(string graphId, CancellationToken cancellationToken = default) => Task.FromResult<StoredGraph?>(null);
        public Task<IReadOnlyList<StoredGraphSummary>> ListGraphsAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<StoredGraphSummary>>([]);
        public Task SaveVectorsAsync(string indexId, VectorizeResult result, CancellationToken cancellationToken = default)
        {
            Vectors = result;
            events.Add("save-vectors");
            return Task.CompletedTask;
        }
        public Task<StoredVectorSet?> LoadVectorsAsync(string indexId, CancellationToken cancellationToken = default) => Task.FromResult<StoredVectorSet?>(null);
        public Task<IReadOnlyList<StoredVectorSetSummary>> ListVectorSetsAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<StoredVectorSetSummary>>([]);
        public Task<IReadOnlyList<SemanticVectorMatch>> SearchAsync(string indexId, string model, IReadOnlyList<float> query,
            int limit, DateTimeOffset? expectedCreatedAtUtc = null, CancellationToken cancellationToken = default)
        {
            Assert.Equal(expectedCreatedAtUtc, Vectors!.CreatedAtUtc);
            return Task.FromResult<IReadOnlyList<SemanticVectorMatch>>(Vectors.Vectors
                .Select(vector => new SemanticVectorMatch(vector.EntityId, vector.EntityName, 1f)).ToArray());
        }
    }

    private sealed class StoredVectorSearch(IVectorStore store) : ISemanticVectorSearch
    {
        public async Task<IReadOnlyList<SemanticVectorMatch>> SearchAsync(string indexId, string model,
            IReadOnlyList<float> query, int limit, DateTimeOffset? expectedCreatedAtUtc = null,
            CancellationToken cancellationToken = default)
        {
            var vectors = (await store.LoadVectorsAsync(indexId, cancellationToken))!.Result;
            Assert.Equal(expectedCreatedAtUtc, vectors.CreatedAtUtc);
            return vectors.Vectors.Take(limit).Select(vector => new SemanticVectorMatch(vector.EntityId, vector.EntityName, 1f)).ToArray();
        }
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
