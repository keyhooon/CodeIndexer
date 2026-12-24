// MongoDB implementation of the core module store.
// Stores each code index as one document in the core module database, so a save is a single atomic replacement and
// entity tags keep their arbitrary nested shape through BSON without a schema change.

using System.Text.Json.Nodes;
using CodeIndexer.Domain.Abstractions;
using CodeIndexer.Persistence.Abstractions;
using CodeIndexer.Syntax.Domain;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MongoDB.Bson;
using MongoDB.Driver;

namespace CodeIndexer.Persistence.Mongo;

/// <summary>
/// Stores code indexes in a MongoDB database owned by the core module. One document holds one index with its files,
/// entities, relationships and diagnostics nested inside, which makes every save atomic and lets each entity carry
/// a <see cref="CodeTag"/> of arbitrary shape as a nested BSON document.
/// </summary>
public sealed class MongoCodeIndexStore : ICodeIndexStore
{
    private const string CollectionName = "code_indices";
    private const string SchemaVersionField = "schemaVersion";
    private const int SchemaVersion = 1;

    private readonly SemaphoreSlim _initializationGate = new(1, 1);
    private readonly IMongoCollection<BsonDocument> _indices;
    private readonly string _databaseName;
    private readonly ILogger<MongoCodeIndexStore> _logger;
    private volatile bool _initialized;

    /// <summary>
    /// Creates the store for the connection string and database name bound from <see cref="CodeIndexStoreOptions"/>.
    /// </summary>
    /// <param name="options">Options holding the provider identifier, connection string and database name.</param>
    /// <param name="logger">Logger for initialization progress and save summaries.</param>
    /// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the configured provider is not MongoDB or the
    /// connection settings are blank.</exception>
    public MongoCodeIndexStore(IOptions<CodeIndexStoreOptions> options, ILogger<MongoCodeIndexStore> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        var settings = options.Value;
        if (!string.Equals(settings.Provider, CodeIndexStoreProviders.Mongo, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                $"MongoCodeIndexStore cannot serve provider '{settings.Provider}'. Supported values: " +
                $"'{CodeIndexStoreProviders.Mongo}'.");
        if (string.IsNullOrWhiteSpace(settings.ConnectionString))
            throw new InvalidOperationException("The MongoDB connection string must not be blank.");
        if (string.IsNullOrWhiteSpace(settings.DatabaseName))
            throw new InvalidOperationException("The MongoDB database name must not be blank.");

        // The client connects lazily, so constructing it does not require a reachable server and a host that
        // disables persistence never opens a connection.
        var client = new MongoClient(settings.ConnectionString);
        _databaseName = settings.DatabaseName;
        _indices = client.GetDatabase(settings.DatabaseName).GetCollection<BsonDocument>(CollectionName);
    }

    /// <inheritdoc />
    public Task InitializeAsync(CancellationToken cancellationToken = default) =>
        EnsureInitializedAsync(cancellationToken);

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="index"/> is <see langword="null"/>.</exception>
    public async Task<string> SaveIndexAsync(CodeIndex index, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(index);
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);

        var indexId = CodeIndexKeys.ForIndex(index.Repository);
        var storedAt = DateTimeOffset.UtcNow;
        var document = ToDocument(indexId, index, storedAt);

        // Replacing the whole document is atomic in MongoDB, so a reader sees either the previous index or the new
        // one and never a partially written mix of files, entities and relationships.
        await _indices.ReplaceOneAsync(
            Builders<BsonDocument>.Filter.Eq("_id", indexId),
            document,
            new ReplaceOptions { IsUpsert = true },
            cancellationToken).ConfigureAwait(false);

        _logger.LogDebug(
            "Stored index {IndexId} for {RepositoryName} with {FileCount} files and {EntityCount} entities",
            indexId, index.Repository.Name, index.Files.Count, index.EnumerateEntities().Count());
        return indexId;
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentException">Thrown when <paramref name="indexId"/> is blank.</exception>
    public async Task<StoredCodeIndex?> LoadAsync(string indexId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(indexId);
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);

        var document = await _indices
            .Find(Builders<BsonDocument>.Filter.Eq("_id", indexId))
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        return document is null ? null : FromDocument(document);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<StoredCodeIndexSummary>> ListAsync(string? repositoryName = null,
        CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);

        var filter = repositoryName is null
            ? Builders<BsonDocument>.Filter.Empty
            : Builders<BsonDocument>.Filter.Eq("repository.name", repositoryName);
        var projection = Builders<BsonDocument>.Projection
            .Include("_id")
            .Include("repository")
            .Include("createdAtUtc")
            .Include("storedAtUtc")
            .Include("counts");
        var sort = Builders<BsonDocument>.Sort.Descending("storedAtUtc").Ascending("_id");

        // The projection keeps listing cheap: files, entities and their tags are never read for a summary.
        var documents = await _indices
            .Find(filter)
            .Sort(sort)
            .Project(projection)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return documents.Select(ToSummary).ToArray();
    }

    /// <summary>
    /// Creates the lookup indexes once per process and reports progress. The gate keeps concurrent first callers
    /// from racing each other, while the flag makes later calls free.
    /// </summary>
    private async Task EnsureInitializedAsync(CancellationToken cancellationToken)
    {
        if (_initialized)
            return;

        await _initializationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_initialized)
                return;

            var models = new[]
            {
                new CreateIndexModel<BsonDocument>(
                    Builders<BsonDocument>.IndexKeys.Ascending("repository.name").Descending("storedAtUtc")),
                new CreateIndexModel<BsonDocument>(
                    Builders<BsonDocument>.IndexKeys.Descending("storedAtUtc").Ascending("_id"))
            };
            await _indices.Indexes.CreateManyAsync(models, cancellationToken).ConfigureAwait(false);

            _initialized = true;
            _logger.LogInformation("MongoDB code index store initialized in database {DatabaseName}", _databaseName);
        }
        finally
        {
            _initializationGate.Release();
        }
    }

    private static BsonDocument ToDocument(string indexId, CodeIndex index, DateTimeOffset storedAt) =>
        new()
        {
            { "_id", indexId },
            { SchemaVersionField, SchemaVersion },
            { "repository", ToRepositoryDocument(index.Repository) },
            { "createdAtUtc", ToBsonDateTime(index.CreatedAtUtc) },
            { "storedAtUtc", ToBsonDateTime(storedAt) },
            {
                "counts", new BsonDocument
                {
                    { "fileCount", index.Files.Count },
                    { "entityCount", index.EnumerateEntities().Count() },
                    { "relationshipCount", index.Relationships.Count },
                    { "diagnosticCount", index.EnumerateDiagnostics().Count() }
                }
            },
            { "files", new BsonArray(index.Files.Select(ToFileDocument)) },
            { "relationships", new BsonArray(index.Relationships.Select(ToRelationshipDocument)) }
        };

    private static BsonDocument ToRepositoryDocument(RepositoryDescriptor repository) =>
        new()
        {
            { "name", repository.Name },
            { "location", repository.Location },
            { "provider", repository.Provider },
            { "revision", ToBsonValue(repository.Revision) }
        };

    private static BsonDocument ToFileDocument(CodeFile file) =>
        new()
        {
            { "relativePath", file.RelativePath },
            { "language", file.Language },
            { "entities", new BsonArray(file.Entities.Select(ToEntityDocument)) },
            { "relationships", new BsonArray(file.Relationships.Select(ToRelationshipDocument)) },
            { "diagnostics", new BsonArray(file.Diagnostics.Select(ToDiagnosticDocument)) }
        };

    private static BsonDocument ToEntityDocument(CodeEntity entity) =>
        new()
        {
            { "id", entity.Id },
            { "kind", entity.Kind.ToString() },
            { "name", entity.Name },
            { "qualifiedName", ToBsonValue(entity.QualifiedName) },
            { "parentId", ToBsonValue(entity.ParentId) },
            { "signature", entity.Signature },
            { "filePath", entity.FilePath },
            {
                "span", new BsonDocument
                {
                    { "startLine", entity.Span.StartLine },
                    { "startColumn", entity.Span.StartColumn },
                    { "endLine", entity.Span.EndLine },
                    { "endColumn", entity.Span.EndColumn }
                }
            },
            { "modifiers", new BsonArray(entity.Modifiers.Select(modifier => (BsonValue)modifier)) },
            { "tag", ToTagDocument(entity.Tag) }
        };

    private static BsonDocument ToRelationshipDocument(CodeRelationship relationship) =>
        new()
        {
            { "sourceId", relationship.SourceId },
            { "kind", relationship.Kind.ToString() },
            { "targetName", relationship.TargetName },
            { "targetId", ToBsonValue(relationship.TargetId) }
        };

    private static BsonDocument ToDiagnosticDocument(CodeDiagnostic diagnostic) =>
        new()
        {
            { "id", diagnostic.Id },
            { "severity", diagnostic.Severity },
            { "message", diagnostic.Message },
            { "filePath", diagnostic.FilePath },
            { "line", diagnostic.Line },
            { "column", diagnostic.Column }
        };

    /// <summary>
    /// Converts an entity tag into a BSON document. The tag is JSON by contract, so parsing its JSON text keeps
    /// every nested object, array and scalar exactly as the producer wrote it, and an empty tag is stored as an
    /// empty document.
    /// </summary>
    private static BsonDocument ToTagDocument(CodeTag tag) =>
        tag.IsEmpty ? new BsonDocument() : BsonDocument.Parse(tag.ToJsonString());

    private static StoredCodeIndex FromDocument(BsonDocument document)
    {
        var indexId = document["_id"].AsString;
        var repository = FromRepositoryDocument(document["repository"].AsBsonDocument);
        var createdAtUtc = FromBsonDateTime(document["createdAtUtc"]);
        var storedAtUtc = FromBsonDateTime(document["storedAtUtc"]);

        var files = new List<CodeFile>();
        foreach (var fileValue in document["files"].AsBsonArray)
        {
            var fileDocument = fileValue.AsBsonDocument;
            var relativePath = fileDocument["relativePath"].AsString;
            var language = fileDocument["language"].AsString;

            var entities = new List<CodeEntity>();
            foreach (var entityValue in fileDocument["entities"].AsBsonArray)
                entities.Add(FromEntityDocument(entityValue.AsBsonDocument, relativePath));

            var fileRelationships = new List<CodeRelationship>();
            foreach (var relationshipValue in fileDocument["relationships"].AsBsonArray)
                fileRelationships.Add(FromRelationshipDocument(relationshipValue.AsBsonDocument));

            var diagnostics = new List<CodeDiagnostic>();
            foreach (var diagnosticValue in fileDocument["diagnostics"].AsBsonArray)
                diagnostics.Add(FromDiagnosticDocument(diagnosticValue.AsBsonDocument));

            files.Add(new CodeFile(relativePath, language, entities, fileRelationships, diagnostics));
        }

        var relationships = new List<CodeRelationship>();
        foreach (var relationshipValue in document["relationships"].AsBsonArray)
            relationships.Add(FromRelationshipDocument(relationshipValue.AsBsonDocument));

        var index = new CodeIndex(repository, files, relationships, createdAtUtc);
        return new StoredCodeIndex(indexId, index, storedAtUtc);
    }

    private static RepositoryDescriptor FromRepositoryDocument(BsonDocument document) =>
        new(document["name"].AsString,
            document["location"].AsString,
            document["provider"].AsString,
            ReadNullableString(document, "revision"));

    private static CodeEntity FromEntityDocument(BsonDocument document, string filePath)
    {
        var spanDocument = document["span"].AsBsonDocument;
        var span = new CodeSpan(filePath,
            spanDocument["startLine"].ToInt32(),
            spanDocument["startColumn"].ToInt32(),
            spanDocument["endLine"].ToInt32(),
            spanDocument["endColumn"].ToInt32());
        var modifiers = document["modifiers"].AsBsonArray.Select(modifier => modifier.AsString).ToArray();

        return new CodeEntity(
            document["id"].AsString,
            ParseEntityKind(document["kind"].AsString),
            document["name"].AsString,
            ReadNullableString(document, "qualifiedName"),
            ReadNullableString(document, "parentId"),
            document["signature"].AsString,
            document["filePath"].AsString,
            span,
            modifiers,
            ReadTag(document));
    }

    private static CodeRelationship FromRelationshipDocument(BsonDocument document) =>
        new(document["sourceId"].AsString,
            ParseRelationshipKind(document["kind"].AsString),
            document["targetName"].AsString,
            ReadNullableString(document, "targetId"));

    private static CodeDiagnostic FromDiagnosticDocument(BsonDocument document) =>
        new(document["id"].AsString,
            document["severity"].AsString,
            document["message"].AsString,
            document["filePath"].AsString,
            document["line"].ToInt32(),
            document["column"].ToInt32());

    /// <summary>
    /// Reads an entity tag back from its BSON document. A missing or empty tag yields
    /// <see cref="CodeTag.Empty"/>, so entities saved before tags existed still load.
    /// </summary>
    private static CodeTag ReadTag(BsonDocument entityDocument)
    {
        if (!entityDocument.TryGetValue("tag", out var value) || !value.IsBsonDocument)
            return CodeTag.Empty;

        var tagDocument = value.AsBsonDocument;
        if (tagDocument.ElementCount == 0)
            return CodeTag.Empty;

        var node = JsonNode.Parse(tagDocument.ToJson());
        return node is JsonObject values ? new CodeTag(values) : CodeTag.Empty;
    }

    private static StoredCodeIndexSummary ToSummary(BsonDocument document)
    {
        var counts = document["counts"].AsBsonDocument;
        return new StoredCodeIndexSummary(
            document["_id"].AsString,
            FromRepositoryDocument(document["repository"].AsBsonDocument),
            FromBsonDateTime(document["createdAtUtc"]),
            FromBsonDateTime(document["storedAtUtc"]),
            counts["fileCount"].ToInt32(),
            counts["entityCount"].ToInt32(),
            counts["relationshipCount"].ToInt32(),
            counts["diagnosticCount"].ToInt32());
    }

    private static CodeEntityKind ParseEntityKind(string value) =>
        Enum.TryParse<CodeEntityKind>(value, ignoreCase: false, out var kind) ? kind : CodeEntityKind.Unknown;

    private static CodeRelationshipKind ParseRelationshipKind(string value) =>
        Enum.TryParse<CodeRelationshipKind>(value, ignoreCase: false, out var kind) ? kind : default;

    private static BsonValue ToBsonValue(string? value) => value is null ? BsonNull.Value : new BsonString(value);

    private static BsonDateTime ToBsonDateTime(DateTimeOffset value) => new(value.UtcDateTime);

    private static DateTimeOffset FromBsonDateTime(BsonValue value) =>
        new(value.ToUniversalTime(), TimeSpan.Zero);

    private static string? ReadNullableString(BsonDocument document, string name) =>
        document.TryGetValue(name, out var value) && !value.IsBsonNull ? value.AsString : null;
}
