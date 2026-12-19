using System.Text.Json;
using CodeIndexer.Persistence.Abstractions;
using CodeIndexer.Semantic.Domain;
using Microsoft.Extensions.Options;
using MongoDB.Bson;
using MongoDB.Driver;

namespace CodeIndexer.Persistence.Mongo;

/// <summary>Stores semantic indexes in a collection separate from syntax indexes.</summary>
public sealed class MongoSemanticIndexStore : ISemanticIndexStore
{
    private readonly IMongoCollection<BsonDocument> _indices;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private volatile bool _initialized;

    /// <summary>Creates a semantic store using the core index store options.</summary>
    public MongoSemanticIndexStore(IOptions<CodeIndexStoreOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var settings = options.Value;
        if (!string.Equals(settings.Provider, CodeIndexStoreProviders.Mongo, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The semantic MongoDB store requires the mongo provider.");
        ArgumentException.ThrowIfNullOrWhiteSpace(settings.ConnectionString);
        ArgumentException.ThrowIfNullOrWhiteSpace(settings.DatabaseName);
        _indices = new MongoClient(settings.ConnectionString).GetDatabase(settings.DatabaseName)
            .GetCollection<BsonDocument>("semantic_indices");
    }

    /// <inheritdoc />
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        if (_initialized)
            return;
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_initialized)
                return;
            var keys = Builders<BsonDocument>.IndexKeys.Ascending("repositoryName").Descending("storedAtUtc");
            await _indices.Indexes.CreateOneAsync(new CreateIndexModel<BsonDocument>(keys), cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            _initialized = true;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <inheritdoc />
    public async Task<string> SaveIndexAsync(SemanticIndex index, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(index);
        await InitializeAsync(cancellationToken).ConfigureAwait(false);
        var id = CodeIndexKeys.ForIndex(index.Repository);
        var document = new BsonDocument
        {
            { "_id", id },
            { "repositoryName", index.Repository.Name },
            { "payload", JsonSerializer.Serialize(index) },
            { "storedAtUtc", DateTime.UtcNow }
        };
        await _indices.ReplaceOneAsync(Builders<BsonDocument>.Filter.Eq("_id", id), document,
            new ReplaceOptions { IsUpsert = true }, cancellationToken).ConfigureAwait(false);
        return id;
    }

    /// <inheritdoc />
    public async Task<StoredSemanticIndex?> LoadAsync(string indexId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(indexId);
        await InitializeAsync(cancellationToken).ConfigureAwait(false);
        var document = await _indices.Find(Builders<BsonDocument>.Filter.Eq("_id", indexId))
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return document is null ? null : new StoredSemanticIndex(indexId, Deserialize(document), Timestamp(document));
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<StoredSemanticIndexSummary>> ListAsync(string? repositoryName = null, CancellationToken cancellationToken = default)
    {
        await InitializeAsync(cancellationToken).ConfigureAwait(false);
        var filter = repositoryName is null ? Builders<BsonDocument>.Filter.Empty :
            Builders<BsonDocument>.Filter.Eq("repositoryName", repositoryName);
        var sort = Builders<BsonDocument>.Sort.Descending("storedAtUtc").Ascending("_id");
        var documents = await _indices.Find(filter).Sort(sort).ToListAsync(cancellationToken).ConfigureAwait(false);
        return documents.Select(document =>
        {
            var index = Deserialize(document);
            return new StoredSemanticIndexSummary(document["_id"].AsString, index.Repository, index.SourceIndexId,
                index.CreatedAtUtc, Timestamp(document), index.Files.Count, index.EnumerateEntities().Count(),
                index.Relationships.Count, index.EnumerateDiagnostics().Count());
        }).ToArray();
    }

    private static SemanticIndex Deserialize(BsonDocument document) =>
        JsonSerializer.Deserialize<SemanticIndex>(document["payload"].AsString)
        ?? throw new InvalidDataException("The stored semantic index is null.");

    private static DateTimeOffset Timestamp(BsonDocument document) => new(document["storedAtUtc"].ToUniversalTime());
}
