using CodeIndexer.Persistence.Abstractions;
using CodeIndexer.Persistence.Mongo;
using CodeIndexer.Syntax.Domain;
using CodeIndexing.Tests.Support;
using CodeRepository.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using Xunit;

namespace CodeIndexing.Tests.Integration;

public sealed class IndexPersistenceTests
{
    [Fact]
    public async Task GitToDomainToSqliteRoundTripsAndReplacesIndex()
    {
        using var workspace = new IndexingWorkspace();
        var address = await workspace.InitializeGitAsync();
        var index = await workspace.GitIndexer().IndexAsync(new RepositoryLocation(address, "indexed-version"));
        index = AddTag(index);
        var store = workspace.SqliteStore();

        var id = await store.SaveIndexAsync(index);
        var restored = await workspace.SqliteStore().LoadAsync(id);

        Assert.NotNull(restored);
        IndexingWorkspace.AssertRoundTrip(index, restored.Index);
        Assert.Single(await store.ListAsync(index.Repository.Name));
        Assert.Empty(await store.ListAsync("nonexistent"));
        Assert.Null(await store.LoadAsync("nonexistent"));

        var replacement = index with { Files = [], Relationships = [] };
        Assert.Equal(id, await store.SaveIndexAsync(replacement));
        var reloaded = await store.LoadAsync(id);
        Assert.NotNull(reloaded);
        IndexingWorkspace.AssertRoundTrip(replacement, reloaded.Index);
        Assert.Single(await store.ListAsync(index.Repository.Name));
    }

    [Fact]
    public async Task FileSystemToDomainToSqliteRoundTrips()
    {
        using var workspace = new IndexingWorkspace();
        var index = await workspace.FileSystemIndexer().IndexAsync(new RepositoryLocation(workspace.RepositoryPath));
        var store = workspace.SqliteStore();
        var id = await store.SaveIndexAsync(index);
        var restored = await store.LoadAsync(id);

        Assert.NotNull(restored);
        IndexingWorkspace.AssertRoundTrip(index, restored.Index);
    }

    [MongoFact]
    public async Task GitToDomainToMongoRoundTripsAndReplacesIndex()
    {
        using var workspace = new IndexingWorkspace();
        var connectionString = Environment.GetEnvironmentVariable("CODEINDEXER_TEST_MONGODB")!;
        var databaseName = "codeindexer_test_" + Guid.NewGuid().ToString("N");
        var client = new MongoClient(connectionString);
        try
        {
            var address = await workspace.InitializeGitAsync();
            var index = AddTag(await workspace.GitIndexer().IndexAsync(new RepositoryLocation(address, "indexed-version")));
            index = index with { CreatedAtUtc = DateTimeOffset.FromUnixTimeMilliseconds(index.CreatedAtUtc.ToUnixTimeMilliseconds()) };
            var options = Options.Create(new CodeIndexStoreOptions
            {
                Provider = CodeIndexStoreProviders.Mongo,
                ConnectionString = connectionString,
                DatabaseName = databaseName
            });
            var store = new MongoCodeIndexStore(options, NullLogger<MongoCodeIndexStore>.Instance);

            var id = await store.SaveIndexAsync(index);
            var restored = await store.LoadAsync(id);

            Assert.NotNull(restored);
            IndexingWorkspace.AssertRoundTrip(index, restored.Index);
            Assert.Single(await store.ListAsync(index.Repository.Name));
            Assert.Null(await store.LoadAsync("nonexistent"));

            var replacement = index with { Files = [], Relationships = [] };
            Assert.Equal(id, await store.SaveIndexAsync(replacement));
            var reloaded = await store.LoadAsync(id);
            Assert.NotNull(reloaded);
            IndexingWorkspace.AssertRoundTrip(replacement, reloaded.Index);
            Assert.Single(await store.ListAsync(index.Repository.Name));
        }
        finally
        {
            await client.DropDatabaseAsync(databaseName);
        }
    }

    private static CodeIndex AddTag(CodeIndex index)
    {
        var files = index.Files.ToArray();
        var fileIndex = Array.FindIndex(files, file => file.RelativePath == "Worker.cs");
        var entities = files[fileIndex].Entities.ToArray();
        entities[0] = entities[0] with { Tag = CodeTag.Parse("{\"nested\":{\"score\":3},\"labels\":[\"one\",\"two\"]}") };
        files[fileIndex] = files[fileIndex] with { Entities = entities };
        return index with { Files = files };
    }
}

public sealed class MongoFactAttribute : FactAttribute
{
    public MongoFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("CODEINDEXER_TEST_MONGODB")))
            Skip = "Set CODEINDEXER_TEST_MONGODB to run the MongoDB integration test.";
    }
}
