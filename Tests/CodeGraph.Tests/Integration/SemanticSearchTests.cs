using CodeGraph.Domain;
using CodeGraph.Persistence.Abstractions;
using CodeGraph.Persistence.Sqlite;
using CodeGraph.Tests.Support;
using CodeIndexer.Agent.Abstractions;
using CodeIndexer.Persistence.Abstractions;
using CodeIndexer.Worker;
using CodeIndexer.Semantic.Domain;
using CodeIndexer.Persistence.Sqlite;
using CodeIndexing.Agent;
using CodeRepository.FileSystem;
using CodeIndexing.Tests.Support;
using CodeRepository.Abstractions;
using CodeVectorize.Abstractions;
using CodeVectorize.Persistence.Abstractions;
using CodeVectorize.Persistence.Qdrant;
using CodeVectorize.Semantic;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Qdrant.Client;
using OllamaSharp;
using Xunit;
using System.Text.Json.Nodes;

namespace CodeGraph.Tests.Integration;

public sealed class SemanticSearchTests
{
    [AgentServicesFact]
    public async Task AgentIndexPersistsProjectsEmbedsAndSearches()
    {
        using var workspace = new IndexingWorkspace();
        File.Delete(Path.Combine(workspace.RepositoryPath, "Broken.cs"));
        var location = new RepositoryLocation(workspace.RepositoryPath);
        var syntax = await workspace.FileSystemIndexer().IndexAsync(location);
        using var chat = new OllamaApiClient(new Uri("http://127.0.0.1:11434"), "qwen3.5:4b");
        var indexer = new AgentSemanticCodeIndexer(
            new FileSystemRepositoryProvider(Options.Create(new RepositoryOptions { ExcludedDirectories = [".git"] })),
            chat, Options.Create(new SemanticAgentOptions { Model = "qwen3.5:4b" }),
            NullLogger<AgentSemanticCodeIndexer>.Instance);
        var semantic = await indexer.IndexAsync(location, syntax);
        Assert.NotEmpty(semantic.EnumerateEntities());
        var coreStore = new SqliteSemanticIndexStore(Options.Create(new CodeIndexStoreOptions
        {
            Provider = CodeIndexStoreProviders.Sqlite,
            ConnectionString = $"Data Source={Path.Combine(workspace.Root, "semantic.db")};Pooling=False"
        }));
        var indexId = await coreStore.SaveIndexAsync(semantic);
        var loaded = await coreStore.LoadAsync(indexId);
        Assert.NotNull(loaded);
        var graph = CodeGraphProjector.ToGraph(syntax, loaded.Index, indexId);
        var graphStore = new SqliteGraphStore(Options.Create(new GraphStoreOptions
        {
            Provider = GraphStoreProviders.Sqlite,
            ConnectionString = $"Data Source={Path.Combine(workspace.Root, "semantic-graph.db")};Pooling=False"
        }), NullLogger<SqliteGraphStore>.Instance);
        await graphStore.SaveGraphAsync(indexId, graph);

        var endpoint = Environment.GetEnvironmentVariable("CODEINDEXER_TEST_QDRANT_URI")!;
        var apiKey = Environment.GetEnvironmentVariable("CODEINDEXER_TEST_QDRANT_API_KEY");
        var prefix = "semantic_agent_test_" + Guid.NewGuid().ToString("N");
        using var qdrant = new QdrantVectorStore(Options.Create(new VectorStoreOptions
        {
            Provider = VectorStoreProviders.Qdrant, ConnectionString = endpoint, ApiKey = apiKey ?? string.Empty,
            CollectionPrefix = prefix, Distance = "Cosine"
        }), NullLogger<QdrantVectorStore>.Instance);
        using var cleanup = new QdrantClient(new Uri(endpoint), apiKey: apiKey);
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        var options = Options.Create(new CodeVectorizeOptions { Model = "bge-m3:latest", OllamaEndpoint = "http://127.0.0.1:11434" });
        var vectorizer = new OllamaSemanticVectorizer(http, options);
        try
        {
            var vectors = await vectorizer.VectorizeAsync(loaded.Index);
            await qdrant.SaveVectorsAsync("semantic:" + indexId, vectors);
            var search = new SemanticGraphSearch(vectorizer, qdrant, graphStore, options);
            var matches = await search.SearchAsync(indexId, semantic.EnumerateEntities().First().Name, 20, 1);
            Assert.Contains(matches, match => match.Edges.Any(edge => edge.Kind == "DESCRIBES_CODE" && edge.IsResolved));
        }
        finally
        {
            foreach (var name in (await cleanup.ListCollectionsAsync()).Where(name => name.StartsWith(prefix + "_", StringComparison.Ordinal)))
                await cleanup.DeleteCollectionAsync(name);
        }
    }

    [Fact]
    public async Task DocumentBuilderIncludesSemanticPropertiesAndGroupDescription()
    {
        using var workspace = new IndexingWorkspace();
        var index = await workspace.FileSystemIndexer().IndexAsync(new RepositoryLocation(workspace.RepositoryPath));
        var semantic = SemanticGraphFixture.Create(index);
        var entityDocument = SemanticDocumentBuilder.ForEntity(semantic.EnumerateEntities().First());
        var groupDocument = SemanticDocumentBuilder.ForGroup(semantic.Groups![0]);
        Assert.Contains("validation", entityDocument);
        Assert.Contains("Order payment", groupDocument);
        Assert.Contains("Payment processing", groupDocument);
        var entity = semantic.EnumerateEntities().First();
        var persian = entity with { Properties = [new SemanticProperty("مسئولیت", JsonValue.Create("پرداخت سفارش"), entity.Context)] };
        Assert.Contains("پرداخت سفارش", SemanticDocumentBuilder.ForEntity(persian));
    }

    [SemanticServicesFact]
    public async Task OllamaQdrantAndGraphReturnSemanticMatchesAndNeighbors()
    {
        using var workspace = new IndexingWorkspace();
        var index = await workspace.FileSystemIndexer().IndexAsync(new RepositoryLocation(workspace.RepositoryPath));
        var semantic = SemanticGraphFixture.Create(index);
        var indexId = CodeIndexKeys.ForIndex(index.Repository);
        var prefix = "semantic_test_" + Guid.NewGuid().ToString("N");
        var endpoint = Environment.GetEnvironmentVariable("CODEINDEXER_TEST_QDRANT_URI")!;
        var apiKey = Environment.GetEnvironmentVariable("CODEINDEXER_TEST_QDRANT_API_KEY");
        var options = Options.Create(new CodeVectorizeOptions
        {
            Model = "bge-m3:latest",
            OllamaEndpoint = Environment.GetEnvironmentVariable("CODEINDEXER_TEST_OLLAMA_URI")!,
            BatchSize = 4
        });
        using var client = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        var vectorizer = new OllamaSemanticVectorizer(client, options);
        using var store = new QdrantVectorStore(Options.Create(new VectorStoreOptions
        {
            Provider = VectorStoreProviders.Qdrant, ConnectionString = endpoint, ApiKey = apiKey ?? string.Empty,
            CollectionPrefix = prefix, Distance = "Cosine"
        }), NullLogger<QdrantVectorStore>.Instance);
        using var cleanup = new QdrantClient(new Uri(endpoint), apiKey: apiKey);
        try
        {
            var result = await vectorizer.VectorizeAsync(semantic);
            Assert.Equal(semantic.EnumerateEntities().Count() + semantic.Groups!.Count, result.Vectors.Count);
            Assert.All(result.Vectors, vector => Assert.Equal(1024, vector.Dimensions));
            await store.SaveVectorsAsync("semantic:" + indexId, result);
            var graph = CodeGraphProjector.ToGraph(index, semantic, indexId);
            var graphStore = new SqliteGraphStore(Options.Create(new GraphStoreOptions
            {
                Provider = GraphStoreProviders.Sqlite,
                ConnectionString = $"Data Source={Path.Combine(workspace.Root, "semantic-graph.db")};Pooling=False"
            }), NullLogger<SqliteGraphStore>.Instance);
            await graphStore.SaveGraphAsync(indexId, graph);
            var search = new SemanticGraphSearch(vectorizer, store, graphStore, options);
            var matches = await search.SearchAsync(indexId, "Order payment", 10, 1, ["HAS_MEMBER"]);
            var group = Assert.Single(matches, match => match.Node.Id == "semantic-group:payments");
            Assert.Contains(group.Neighbors, node => node.Id.StartsWith("syntax:"));
            Assert.Contains(group.Neighbors, node => node.Id.StartsWith("semantic:"));
            Assert.All(group.Edges, edge => Assert.Equal("HAS_MEMBER", edge.Kind));
            await Assert.ThrowsAsync<InvalidOperationException>(() => store.SearchAsync("semantic:" + indexId,
                "different-model", result.Vectors[0].Values, 2));
            await graphStore.SaveGraphAsync(indexId, graph with { SemanticCreatedAtUtc = semantic.CreatedAtUtc.AddSeconds(1) });
            await Assert.ThrowsAsync<InvalidOperationException>(() => search.SearchAsync(indexId, "Order payment", 10, 1));
            await graphStore.SaveGraphAsync(indexId, graph);
            var replacement = result with { Vectors = result.Vectors.Where(vector => vector.EntityId != "semantic-group:payments").ToArray() };
            await store.SaveVectorsAsync("semantic:" + indexId, replacement);
            var replaced = await search.SearchAsync(indexId, "Order payment", 10, 1);
            Assert.DoesNotContain(replaced, match => match.Node.Id == "semantic-group:payments");
        }
        finally
        {
            var names = await cleanup.ListCollectionsAsync();
            foreach (var name in names.Where(name => name.StartsWith(prefix + "_", StringComparison.Ordinal)))
                await cleanup.DeleteCollectionAsync(name);
        }
    }
}

public sealed class SemanticServicesFactAttribute : FactAttribute
{
    public SemanticServicesFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("CODEINDEXER_TEST_OLLAMA_URI")) ||
            string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("CODEINDEXER_TEST_QDRANT_URI")))
            Skip = "Set CODEINDEXER_TEST_OLLAMA_URI and CODEINDEXER_TEST_QDRANT_URI to run the service test.";
    }
}

public sealed class AgentServicesFactAttribute : FactAttribute
{
    public AgentServicesFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("CODEINDEXER_TEST_OLLAMA_AGENT") != "1" ||
            string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("CODEINDEXER_TEST_QDRANT_URI")))
            Skip = "Set CODEINDEXER_TEST_OLLAMA_AGENT and CODEINDEXER_TEST_QDRANT_URI to run the end-to-end test.";
    }
}
