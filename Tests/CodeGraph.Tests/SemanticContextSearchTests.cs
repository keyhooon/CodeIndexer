using System.Text.Json;
using CodeGraph.Domain;
using CodeGraph.Persistence.Abstractions;
using CodeGraph.Tests.Support;
using CodeIndexer.Persistence.Abstractions;
using CodeIndexer.Persistence.Sqlite;
using CodeIndexer.Worker;
using CodeIndexer.Semantic.Domain;
using CodeRepository.Abstractions;
using CodeVectorize.Abstractions;
using CodeVectorize.Domain;
using CodeVectorize.Persistence.Abstractions;
using CodeIndexing.Tests.Support;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace CodeGraph.Tests;

public sealed class SemanticContextSearchTests
{
    [Fact]
    public async Task LoadCompatibleReturnsPriorSemanticIndexWhenSourceMatches()
    {
        using var workspace = new IndexingWorkspace();
        File.Delete(Path.Combine(workspace.RepositoryPath, "Broken.cs"));
        var syntax = await workspace.FileSystemIndexer().IndexAsync(new RepositoryLocation(workspace.RepositoryPath));
        var semantic = SemanticGraphFixture.Create(syntax) with { SourceContentFingerprint = "content" };
        var store = CreateStore(workspace);
        await store.SaveIndexAsync(semantic);
        using var provider = new ServiceCollection().AddSingleton<ISemanticIndexStore>(store).BuildServiceProvider();
        var search = new StoredSemanticContextSearch(provider);

        var prior = await search.LoadCompatibleAsync(syntax, "content", CancellationToken.None);

        Assert.NotNull(prior);
        Assert.Equal(semantic.CreatedAtUtc, prior.CreatedAtUtc);
        Assert.Equal(semantic.SourceContentFingerprint, prior.SourceContentFingerprint);
    }

    [Fact]
    public async Task LoadCompatibleReturnsNullWhenSourceContentDiffers()
    {
        using var workspace = new IndexingWorkspace();
        File.Delete(Path.Combine(workspace.RepositoryPath, "Broken.cs"));
        var syntax = await workspace.FileSystemIndexer().IndexAsync(new RepositoryLocation(workspace.RepositoryPath));
        var semantic = SemanticGraphFixture.Create(syntax) with { SourceContentFingerprint = "content" };
        var store = CreateStore(workspace);
        await store.SaveIndexAsync(semantic);
        using var provider = new ServiceCollection().AddSingleton<ISemanticIndexStore>(store).BuildServiceProvider();
        var search = new StoredSemanticContextSearch(provider);

        var prior = await search.LoadCompatibleAsync(syntax, "changed", CancellationToken.None);

        Assert.Null(prior);
    }

    [Fact]
    public async Task SearchRebuildsSemanticGraphFromPriorIndexInsteadOfGraphStore()
    {
        using var workspace = new IndexingWorkspace();
        File.Delete(Path.Combine(workspace.RepositoryPath, "Broken.cs"));
        var syntax = await workspace.FileSystemIndexer().IndexAsync(new RepositoryLocation(workspace.RepositoryPath));
        var semantic = SemanticGraphFixture.Create(syntax) with { SourceContentFingerprint = "content" };
        var store = CreateStore(workspace);
        await store.SaveIndexAsync(semantic);
        var source = syntax.EnumerateEntities().First();
        using var provider = new ServiceCollection()
            .AddSingleton<ISemanticIndexStore>(store)
            .AddSingleton<ISemanticVectorizer>(new FixedVectorizer())
            .AddSingleton<ISemanticVectorSearch>(new FixedVectorSearch("semantic:" + source.Id))
            .AddSingleton<IGraphStore>(new EmptyGraphStore())
            .AddSingleton(Options.Create(new CodeVectorizeOptions { Model = "test" }))
            .AddSingleton<SemanticGraphSearch>()
            .BuildServiceProvider();
        var search = new StoredSemanticContextSearch(provider);

        var json = await search.SearchAsync(syntax, "content", "validation", CancellationToken.None);

        using var document = JsonDocument.Parse(json);
        var match = Assert.Single(document.RootElement.EnumerateArray());
        Assert.Equal("semantic:" + source.Id, match.GetProperty("Id").GetString());
        Assert.Contains(match.GetProperty("edges").EnumerateArray(),
            edge => edge.GetProperty("Kind").GetString() == "DESCRIBES_CODE");
    }

    private static SqliteSemanticIndexStore CreateStore(IndexingWorkspace workspace) =>
        new(Options.Create(new CodeIndexStoreOptions
        {
            Provider = CodeIndexStoreProviders.Sqlite,
            ConnectionString = $"Data Source={Path.Combine(workspace.Root, "semantic.db")};Pooling=False"
        }));

    private sealed class FixedVectorizer : ISemanticVectorizer
    {
        public Task<VectorizeResult> VectorizeAsync(SemanticIndex index, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<float>> EmbedQueryAsync(string query, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<float>>([1f, 0f]);
    }

    private sealed class FixedVectorSearch(string nodeId) : ISemanticVectorSearch
    {
        public Task<IReadOnlyList<SemanticVectorMatch>> SearchAsync(string indexId, string model,
            IReadOnlyList<float> query, int limit, DateTimeOffset? expectedCreatedAtUtc = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<SemanticVectorMatch>>([new SemanticVectorMatch(nodeId, "described", 1f)]);
    }

    private sealed class EmptyGraphStore : IGraphStore
    {
        public Task InitializeAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task SaveGraphAsync(string graphId, CodeGraph.Domain.CodeGraph graph, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
        public Task<StoredGraph?> LoadGraphAsync(string graphId, CancellationToken cancellationToken = default) =>
            Task.FromResult<StoredGraph?>(null);
        public Task<IReadOnlyList<StoredGraphSummary>> ListGraphsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<StoredGraphSummary>>([]);
    }
}
