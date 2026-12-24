using System.Text.Json;
using System.Text.Json.Nodes;
using CodeIndexer.Domain.Abstractions;
using CodeIndexer.Persistence.Abstractions;
using CodeIndexer.Persistence.Mongo;
using CodeIndexer.Persistence.Sqlite;
using CodeIndexer.Semantic.Domain;
using CodeIndexer.Syntax.Domain;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using Xunit;

namespace CodeSemantic.Domain.Tests;

public sealed class SemanticPersistenceTests
{
    [Fact]
    public async Task SqliteKeepsSyntaxAndSemanticIndexesSeparate()
    {
        var directory = Path.Combine(Path.GetTempPath(), "semantic-store-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var options = Options.Create(new CodeIndexStoreOptions
            {
                Provider = CodeIndexStoreProviders.Sqlite,
                ConnectionString = $"Data Source={Path.Combine(directory, "index.db")};Pooling=False"
            });
            var syntax = new SqliteCodeIndexStore(options, NullLogger<SqliteCodeIndexStore>.Instance);
            var semantic = new SqliteSemanticIndexStore(options);
            await VerifyStoresAsync(syntax, semantic);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [MongoFact]
    public async Task MongoKeepsSyntaxAndSemanticIndexesSeparate()
    {
        var connectionString = Environment.GetEnvironmentVariable("CODEINDEXER_TEST_MONGODB")!;
        var database = "codeindexer_semantic_test_" + Guid.NewGuid().ToString("N");
        var options = Options.Create(new CodeIndexStoreOptions
        {
            Provider = CodeIndexStoreProviders.Mongo,
            ConnectionString = connectionString,
            DatabaseName = database
        });
        var client = new MongoClient(connectionString);
        try
        {
            var syntax = new MongoCodeIndexStore(options, NullLogger<MongoCodeIndexStore>.Instance);
            var semantic = new MongoSemanticIndexStore(options);
            await VerifyStoresAsync(syntax, semantic);
        }
        finally
        {
            await client.DropDatabaseAsync(database);
        }
    }

    private static async Task VerifyStoresAsync(
        IIndexStore<CodeIndex, StoredCodeIndex, StoredCodeIndexSummary> syntax,
        IIndexStore<SemanticIndex, StoredSemanticIndex, StoredSemanticIndexSummary> semantic)
    {
        var repository = new RepositoryDescriptor("repo", "/repo", "git", "revision");
        var codeIndex = new CodeIndex(repository, [], [], DateTimeOffset.UnixEpoch);
        var sourceId = await syntax.SaveIndexAsync(codeIndex);
        var context = new SemanticAssertionContext(new SemanticProvenance(SemanticProvenanceKind.Model, "model", "1"),
            [new SemanticEvidence("source", "entity-1", new CodeSpan("source.cs", 1, 1, 1, 5))], 0.75);
        var property = new SemanticProperty("purpose", JsonNode.Parse("{\"details\":[\"validates orders\"],\"value\":null}"), context);
        var entity = new SemanticEntity("semantic-1", SemanticEntityKind.CodeElement, "Validate", "entity-1", [property], context);
        var relationship = new SemanticRelationship("semantic-1", "validates", "Order", null, context);
        var index = new SemanticIndex(repository, sourceId,
            [new SemanticFile("source.cs", [entity], [relationship], [])], [relationship], DateTimeOffset.UnixEpoch,
            Groups: [new SemanticGroup("payment", "Payment", "Payment workflow", context)],
            GroupMembers: [new SemanticGroupMember("payment", "entity-1", SemanticGroupMemberDomain.Syntax, context),
                new SemanticGroupMember("payment", "semantic-1", SemanticGroupMemberDomain.Semantic, context)]);

        var semanticId = await semantic.SaveIndexAsync(index);
        Assert.Equal(sourceId, semanticId);
        var restored = await semantic.LoadAsync(semanticId);
        Assert.NotNull(restored);
        Assert.Equal(JsonSerializer.Serialize(index), JsonSerializer.Serialize(restored.Index));
        var summary = Assert.Single(await semantic.ListAsync("repo"));
        Assert.Equal(sourceId, summary.SourceIndexId);
        Assert.Equal(1, summary.EntityCount);
        Assert.Equal(1, summary.RelationshipCount);
        Assert.Empty(await semantic.ListAsync("missing"));
        Assert.Null(await semantic.LoadAsync("missing"));

        var updated = index with { Files = [], Relationships = [] };
        Assert.Equal(semanticId, await semantic.SaveIndexAsync(updated));
        var replaced = await semantic.LoadAsync(semanticId);
        Assert.NotNull(replaced);
        Assert.Empty(replaced.Index.Files);
        Assert.Single(await semantic.ListAsync("repo"));
        Assert.NotNull(await syntax.LoadAsync(sourceId));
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
