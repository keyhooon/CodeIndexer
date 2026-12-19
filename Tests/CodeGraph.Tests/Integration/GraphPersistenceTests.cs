using CodeGraph.Domain;
using CodeGraph.Persistence.Abstractions;
using CodeGraph.Persistence.Neo4j;
using CodeGraph.Persistence.Sqlite;
using CodeIndexing.Tests.Support;
using CodeRepository.Abstractions;
using CodeGraph.Tests.Support;
using CodeIndexer.Persistence.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Neo4j.Driver;
using Xunit;
using GraphModel = CodeGraph.Domain.CodeGraph;

namespace CodeGraph.Tests.Integration;

public sealed class GraphPersistenceTests
{
    [Fact]
    public async Task GitToGraphRoundTripsInSqliteAndReplacesOldData()
    {
        using var workspace = new IndexingWorkspace();
        var graph = await CreateGraphAsync(workspace);
        var store = new SqliteGraphStore(Options.Create(new GraphStoreOptions
        {
            Provider = GraphStoreProviders.Sqlite,
            ConnectionString = $"Data Source={Path.Combine(workspace.Root, "graph.db")};Pooling=False"
        }), NullLogger<SqliteGraphStore>.Instance);

        await VerifyStoreAsync(store, graph, Guid.NewGuid().ToString("N"));
    }

    [Neo4jFact]
    public async Task GitToGraphRoundTripsInNeo4jAndReplacesOldData()
    {
        using var workspace = new IndexingWorkspace();
        var uri = Environment.GetEnvironmentVariable("CODEINDEXER_TEST_NEO4J_URI")!;
        var username = Environment.GetEnvironmentVariable("CODEINDEXER_TEST_NEO4J_USER")!;
        var password = Environment.GetEnvironmentVariable("CODEINDEXER_TEST_NEO4J_PASSWORD")!;
        var database = Environment.GetEnvironmentVariable("CODEINDEXER_TEST_NEO4J_DATABASE") ?? "neo4j";
        var graphId = "test_" + Guid.NewGuid().ToString("N");
        await using var driver = GraphDatabase.Driver(uri, AuthTokens.Basic(username, password));
        try
        {
            var graph = await CreateGraphAsync(workspace);
            await using var store = new Neo4jGraphStore(Options.Create(new GraphStoreOptions
            {
                Provider = GraphStoreProviders.Neo4j,
                ConnectionString = uri,
                Username = username,
                Password = password,
                Database = database
            }), NullLogger<Neo4jGraphStore>.Instance);
            await VerifyStoreAsync(store, graph, graphId);
        }
        finally
        {
            await using var session = driver.AsyncSession(options => options.WithDatabase(database));
            await session.ExecuteWriteAsync(async transaction =>
            {
                var result = await transaction.RunAsync("MATCH (node {graphId: $graphId}) DETACH DELETE node", new { graphId });
                await result.ConsumeAsync();
            });
        }
    }

    private static async Task<GraphModel> CreateGraphAsync(IndexingWorkspace workspace)
    {
        await File.WriteAllTextAsync(Path.Combine(workspace.RepositoryPath, "Unknown.cs"),
            "class Caller { void Go() { Missing(); } }");
        var address = await workspace.InitializeGitAsync();
        var index = await workspace.GitIndexer().IndexAsync(new RepositoryLocation(address, "indexed-version"));
        var graph = CodeGraphProjector.ToGraph(index, SemanticGraphFixture.Create(index), CodeIndexKeys.ForIndex(index.Repository));
        Assert.NotEmpty(graph.Nodes);
        Assert.Contains(graph.Edges, edge => edge.IsResolved);
        Assert.Contains(graph.Edges, edge => !edge.IsResolved && edge.TargetName == "Missing");
        Assert.Contains(graph.Edges, edge => edge.Kind == "DESCRIBES_CODE" && edge.IsResolved);
        Assert.Contains(graph.Edges, edge => edge.Kind == "DESCRIBES_CODE" && !edge.IsResolved);
        Assert.Contains(graph.Edges, edge => edge.Kind == "validates" && edge.IsResolved && edge.MetadataJson != null);
        Assert.Contains(graph.Nodes, node => node.Kind == "SemanticGroup" && node.Label == "Order payment");
        Assert.Contains(graph.Edges, edge => edge.Kind == "HAS_MEMBER" && edge.IsResolved);
        Assert.Contains(graph.Edges, edge => edge.Kind == "HAS_MEMBER" && !edge.IsResolved);
        return graph;
    }

    private static async Task VerifyStoreAsync(IGraphStore store, GraphModel graph, string graphId)
    {
        await store.SaveGraphAsync(graphId, graph);
        var loaded = await store.LoadGraphAsync(graphId);
        Assert.NotNull(loaded);
        Assert.Equal(graph.Repository, loaded.Graph.Repository);
        Assert.Equal(graph.CreatedAtUtc, loaded.Graph.CreatedAtUtc);
        Assert.Equal(graph.SemanticCreatedAtUtc, loaded.Graph.SemanticCreatedAtUtc);
        Assert.Equal(graph.Nodes, loaded.Graph.Nodes);
        Assert.Equal(graph.Edges, loaded.Graph.Edges);
        Assert.Contains(await store.ListGraphsAsync(), summary => summary.Id == graphId);
        Assert.Null(await store.LoadGraphAsync("missing_" + Guid.NewGuid().ToString("N")));

        var replacement = graph with { Nodes = [], Edges = [] };
        await store.SaveGraphAsync(graphId, replacement);
        var reloaded = await store.LoadGraphAsync(graphId);
        Assert.NotNull(reloaded);
        Assert.Empty(reloaded.Graph.Nodes);
        Assert.Empty(reloaded.Graph.Edges);
    }
}

public sealed class Neo4jFactAttribute : FactAttribute
{
    public Neo4jFactAttribute()
    {
        if (new[] { "CODEINDEXER_TEST_NEO4J_URI", "CODEINDEXER_TEST_NEO4J_USER", "CODEINDEXER_TEST_NEO4J_PASSWORD" }
            .Any(name => string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(name))))
            Skip = "Set the Neo4j test connection environment variables to run this test.";
    }
}
