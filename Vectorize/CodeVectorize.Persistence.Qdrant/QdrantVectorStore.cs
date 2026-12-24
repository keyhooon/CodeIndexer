// Qdrant implementation of the vectorization module store.
// Stores each vector set as points in a dimension-specific collection and keeps the active set metadata in a
// dedicated collection. A new version is written before the metadata pointer moves, which gives callers a
// logical atomic replacement without requiring a cross-collection transaction from Qdrant.

using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using CodeIndexer.Domain.Abstractions;
using CodeVectorize.Domain;
using CodeVectorize.Persistence.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Qdrant.Client;
using Qdrant.Client.Grpc;
using static Qdrant.Client.Grpc.Conditions;

namespace CodeVectorize.Persistence.Qdrant;

/// <summary>
/// Stores vector sets in Qdrant. One collection is kept for each vector dimension because Qdrant requires a
/// fixed vector size per collection, while a small metadata collection tracks the active version of every index.
/// </summary>
public sealed class QdrantVectorStore : IVectorStore, ISemanticVectorSearch, IDisposable
{
    private const int ScrollPageSize = 256;
    private const int UpsertBatchSize = 256;
    private const string MetadataKind = "vector_set";
    private const string DefaultCollectionPrefix = "code_vectors";

    private readonly QdrantClient _client;
    private readonly ILogger<QdrantVectorStore> _logger;
    private readonly SemaphoreSlim _schemaGate = new(1, 1);
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _indexWriteGates =
        new(StringComparer.Ordinal);
    private readonly string _collectionPrefix;
    private readonly string _metadataCollectionName;
    private readonly Distance _distance;
    private volatile bool _metadataInitialized;

    /// <summary>
    /// Creates the store for the Qdrant endpoint and collection settings bound from
    /// <see cref="VectorStoreOptions"/>.
    /// </summary>
    /// <param name="options">Options holding the provider identifier, endpoint and Qdrant settings.</param>
    /// <param name="logger">Logger for initialization and persistence summaries.</param>
    /// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the configured provider is not Qdrant.</exception>
    /// <exception cref="ArgumentException">Thrown when the endpoint or distance is invalid.</exception>
    public QdrantVectorStore(IOptions<VectorStoreOptions> options, ILogger<QdrantVectorStore> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        var settings = options.Value;
        if (!string.Equals(settings.Provider, VectorStoreProviders.Qdrant, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                $"QdrantVectorStore cannot serve provider '{settings.Provider}'. Supported values: " +
                $"'{VectorStoreProviders.Qdrant}'.");

        if (!Uri.TryCreate(settings.ConnectionString, UriKind.Absolute, out var endpoint) ||
            (endpoint.Scheme != Uri.UriSchemeHttp && endpoint.Scheme != Uri.UriSchemeHttps))
            throw new ArgumentException(
                "The Qdrant connection string must be an absolute HTTP or HTTPS gRPC endpoint, such as " +
                "'http://localhost:6334'.",
                nameof(options));

        _collectionPrefix = SanitizeCollectionPrefix(settings.CollectionPrefix);
        _metadataCollectionName = $"{_collectionPrefix}_metadata";
        _distance = ParseDistance(settings.Distance);
        _client = new QdrantClient(endpoint, apiKey: settings.ApiKey, grpcTimeout: TimeSpan.FromSeconds(30));
    }

    /// <inheritdoc />
    public Task InitializeAsync(CancellationToken cancellationToken = default) =>
        EnsureMetadataCollectionAsync(cancellationToken);

    /// <inheritdoc />
    /// <exception cref="ArgumentException">Thrown when <paramref name="indexId"/> is blank or a vector is invalid.</exception>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="result"/> is <see langword="null"/>.</exception>
    public async Task SaveVectorsAsync(string indexId, VectorizeResult result,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(indexId);
        ArgumentNullException.ThrowIfNull(result);
        ValidateResult(result);

        var indexGate = _indexWriteGates.GetOrAdd(indexId, _ => new SemaphoreSlim(1, 1));
        await indexGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await EnsureMetadataCollectionAsync(cancellationToken).ConfigureAwait(false);

            var storedAt = DateTimeOffset.UtcNow;
            var version = Guid.NewGuid().ToString("N");
            var dimensions = result.Dimensions;
            string? vectorCollectionName = null;

            if (result.Vectors.Count > 0)
            {
                vectorCollectionName = GetVectorCollectionName(dimensions);
                await EnsureVectorCollectionAsync(vectorCollectionName, dimensions, cancellationToken)
                    .ConfigureAwait(false);
                await UpsertPointsAsync(vectorCollectionName, BuildVectorPoints(indexId, result, version, storedAt),
                    cancellationToken).ConfigureAwait(false);
            }

            var previous = await TryReadMetadataAsync(indexId, cancellationToken).ConfigureAwait(false);
            var metadataPoint = BuildMetadataPoint(indexId, result, version, storedAt, vectorCollectionName);
            await _client.UpsertAsync(_metadataCollectionName, [metadataPoint], wait: true,
                cancellationToken: cancellationToken).ConfigureAwait(false);

            // The metadata pointer is now the commit point. Failure while removing an old version cannot expose
            // a partial set because reads only accept points matching the active version.
            await DeletePreviousVersionAsync(indexId, version, vectorCollectionName, previous, cancellationToken)
                .ConfigureAwait(false);

            _logger.LogDebug(
                "Stored {VectorCount} vectors for index {IndexId} using model {Model} in Qdrant collection {Collection}",
                result.Vectors.Count, indexId, result.Model, vectorCollectionName ?? "(empty set)");
        }
        finally
        {
            indexGate.Release();
        }
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentException">Thrown when <paramref name="indexId"/> is blank.</exception>
    public async Task<StoredVectorSet?> LoadVectorsAsync(string indexId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(indexId);
        await EnsureMetadataCollectionAsync(cancellationToken).ConfigureAwait(false);

        var metadata = await TryReadMetadataAsync(indexId, cancellationToken).ConfigureAwait(false);
        if (metadata is null)
            return null;

        if (metadata.VectorCount == 0)
        {
            var emptyResult = new VectorizeResult(metadata.Repository, metadata.Model, [], metadata.CreatedAtUtc);
            return new StoredVectorSet(indexId, emptyResult, metadata.StoredAtUtc);
        }

        var collectionName = metadata.CollectionName ?? GetVectorCollectionName(metadata.Dimensions);
        if (string.IsNullOrWhiteSpace(collectionName))
            throw new InvalidDataException(
                $"Qdrant metadata for index '{indexId}' does not identify a vector collection.");

        var filter = new Filter();
        filter.Must.Add(MatchKeyword("indexId", indexId));
        filter.Must.Add(MatchKeyword("version", metadata.ActiveVersion));

        var points = await ScrollAllAsync(collectionName, filter, withVectors: true, cancellationToken)
            .ConfigureAwait(false);
        var vectors = points
            .Select(ToOrderedVector)
            .OrderBy(item => item.Ordinal)
            .Select(item => item.Vector)
            .ToList();

        var result = new VectorizeResult(metadata.Repository, metadata.Model, vectors, metadata.CreatedAtUtc);
        return new StoredVectorSet(indexId, result, metadata.StoredAtUtc);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<StoredVectorSetSummary>> ListVectorSetsAsync(
        CancellationToken cancellationToken = default)
    {
        await EnsureMetadataCollectionAsync(cancellationToken).ConfigureAwait(false);

        var points = await ScrollAllAsync(_metadataCollectionName, filter: null, withVectors: false,
            cancellationToken).ConfigureAwait(false);

        return points
            .Select(ToSummary)
            .OrderByDescending(summary => summary.StoredAtUtc)
            .ThenBy(summary => summary.IndexId, StringComparer.Ordinal)
            .ToList();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SemanticVectorMatch>> SearchAsync(string indexId, string model,
        IReadOnlyList<float> query, int limit, DateTimeOffset? expectedCreatedAtUtc = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(indexId);
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        ArgumentNullException.ThrowIfNull(query);
        if (limit <= 0 || query.Count == 0 || query.Any(value => !float.IsFinite(value)))
            throw new ArgumentException("A nonempty finite query and a positive limit are required.");
        await EnsureMetadataCollectionAsync(cancellationToken).ConfigureAwait(false);
        var metadata = await TryReadMetadataAsync(indexId, cancellationToken).ConfigureAwait(false);
        if (metadata is null || metadata.VectorCount == 0)
            return [];
        if (!string.Equals(metadata.Model, model, StringComparison.Ordinal) || metadata.Dimensions != query.Count)
            throw new InvalidOperationException("Query model and dimensions must match the active vector set.");
        if (expectedCreatedAtUtc is not null && metadata.CreatedAtUtc != expectedCreatedAtUtc)
            throw new InvalidOperationException("The graph and semantic vector set come from different index versions.");
        var filter = new Filter();
        filter.Must.Add(MatchKeyword("indexId", indexId));
        filter.Must.Add(MatchKeyword("version", metadata.ActiveVersion));
        var points = await _client.QueryAsync(metadata.CollectionName ?? GetVectorCollectionName(metadata.Dimensions),
            query.ToArray(), filter: filter, limit: (ulong)limit, payloadSelector: true,
            cancellationToken: cancellationToken).ConfigureAwait(false);
        return points.Select(point => new SemanticVectorMatch(point.Payload["entityId"].StringValue,
            point.Payload["entityName"].StringValue, point.Score)).ToArray();
    }

    /// <summary>
    /// Releases the Qdrant client and the initialization gate owned by this singleton store.
    /// </summary>
    public void Dispose()
    {
        foreach (var gate in _indexWriteGates.Values)
            gate.Dispose();
        _indexWriteGates.Clear();
        _client.Dispose();
        _schemaGate.Dispose();
    }

    /// <summary>
    /// Ensures that the metadata collection exists. Metadata points use a one-element vector because every
    /// Qdrant collection must declare a vector configuration, even when the collection is not searched.
    /// </summary>
    private async Task EnsureMetadataCollectionAsync(CancellationToken cancellationToken)
    {
        if (_metadataInitialized)
            return;

        await _schemaGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_metadataInitialized)
                return;

            await EnsureCollectionAsync(_metadataCollectionName, 1, Distance.Dot, cancellationToken)
                .ConfigureAwait(false);
            _metadataInitialized = true;
            _logger.LogInformation("Qdrant vector store initialized using metadata collection {Collection}",
                _metadataCollectionName);
        }
        finally
        {
            _schemaGate.Release();
        }
    }

    /// <summary>
    /// Creates a dimension-specific vector collection when it does not already exist.
    /// </summary>
    private async Task EnsureVectorCollectionAsync(string collectionName, int dimensions,
        CancellationToken cancellationToken)
    {
        await _schemaGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await EnsureCollectionAsync(collectionName, dimensions, _distance, cancellationToken)
                .ConfigureAwait(false);
        }
        finally
        {
            _schemaGate.Release();
        }
    }

    private async Task EnsureCollectionAsync(string collectionName, int dimensions, Distance distance,
        CancellationToken cancellationToken)
    {
        var collections = await _client.ListCollectionsAsync(cancellationToken).ConfigureAwait(false);
        if (collections.Any(name => string.Equals(name, collectionName, StringComparison.Ordinal)))
            return;

        await _client.CreateCollectionAsync(
            collectionName,
            new VectorParams { Size = (ulong)dimensions, Distance = distance },
            cancellationToken: cancellationToken).ConfigureAwait(false);
        _logger.LogInformation("Created Qdrant collection {Collection} with {Dimensions} dimensions and {Distance}",
            collectionName, dimensions, distance);
    }

    private async Task UpsertPointsAsync(string collectionName, IReadOnlyList<PointStruct> points,
        CancellationToken cancellationToken)
    {
        for (var offset = 0; offset < points.Count; offset += UpsertBatchSize)
        {
            var batch = points.Skip(offset).Take(UpsertBatchSize).ToList();
            await _client.UpsertAsync(collectionName, batch, wait: true, cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }
    }

    private static List<PointStruct> BuildVectorPoints(string indexId, VectorizeResult result, string version,
        DateTimeOffset storedAt)
    {
        var points = new List<PointStruct>(result.Vectors.Count);
        for (var ordinal = 0; ordinal < result.Vectors.Count; ordinal++)
        {
            var vector = result.Vectors[ordinal];
            var point = new PointStruct
            {
                Id = CreateStableGuid($"vector:{indexId}:{version}:{ordinal}"),
                Vectors = vector.Values.ToArray()
            };

            point.Payload["indexId"] = indexId;
            point.Payload["version"] = version;
            point.Payload["ordinal"] = (long)ordinal;
            point.Payload["entityId"] = vector.EntityId;
            point.Payload["entityName"] = vector.EntityName;
            point.Payload["filePath"] = vector.FilePath;
            point.Payload["model"] = vector.Model;
            point.Payload["repositoryName"] = result.Repository.Name;
            point.Payload["repositoryLocation"] = result.Repository.Location;
            point.Payload["repositoryProvider"] = result.Repository.Provider;
            if (result.Repository.Revision is not null)
                point.Payload["repositoryRevision"] = result.Repository.Revision;
            point.Payload["createdAtUtc"] = FormatTimestamp(result.CreatedAtUtc);
            point.Payload["storedAtUtc"] = FormatTimestamp(storedAt);
            points.Add(point);
        }

        return points;
    }

    private static PointStruct BuildMetadataPoint(string indexId, VectorizeResult result, string version,
        DateTimeOffset storedAt, string? collectionName)
    {
        var point = new PointStruct
        {
            Id = CreateStableGuid($"metadata:{indexId}"),
            Vectors = new[] { 1f }
        };

        point.Payload["kind"] = MetadataKind;
        point.Payload["indexId"] = indexId;
        point.Payload["activeVersion"] = version;
        point.Payload["model"] = result.Model;
        point.Payload["vectorCount"] = (long)result.Vectors.Count;
        point.Payload["dimensions"] = (long)result.Dimensions;
        point.Payload["storedAtUtc"] = FormatTimestamp(storedAt);
        point.Payload["createdAtUtc"] = FormatTimestamp(result.CreatedAtUtc);
        point.Payload["repositoryName"] = result.Repository.Name;
        point.Payload["repositoryLocation"] = result.Repository.Location;
        point.Payload["repositoryProvider"] = result.Repository.Provider;
        if (result.Repository.Revision is not null)
            point.Payload["repositoryRevision"] = result.Repository.Revision;
        if (!string.IsNullOrWhiteSpace(collectionName))
            point.Payload["collectionName"] = collectionName;
        return point;
    }

    private async Task<MetadataSnapshot?> TryReadMetadataAsync(string indexId,
        CancellationToken cancellationToken)
    {
        var points = await _client.RetrieveAsync(
            _metadataCollectionName,
            CreateStableGuid($"metadata:{indexId}"),
            withPayload: true,
            withVectors: false,
            cancellationToken: cancellationToken).ConfigureAwait(false);
        if (points.Count == 0)
            return null;

        var point = points[0];
        var repository = new RepositoryDescriptor(
            GetRequiredString(point, "repositoryName"),
            GetRequiredString(point, "repositoryLocation"),
            GetRequiredString(point, "repositoryProvider"),
            GetOptionalString(point, "repositoryRevision"));

        return new MetadataSnapshot(
            GetRequiredString(point, "activeVersion"),
            GetRequiredString(point, "model"),
            GetRequiredInt32(point, "vectorCount"),
            GetRequiredInt32(point, "dimensions"),
            GetRequiredTimestamp(point, "storedAtUtc"),
            GetRequiredTimestamp(point, "createdAtUtc"),
            GetOptionalString(point, "collectionName"),
            repository);
    }

    private async Task DeletePreviousVersionAsync(string indexId, string activeVersion,
        string? activeCollectionName, MetadataSnapshot? previous, CancellationToken cancellationToken)
    {
        if (previous is null || previous.VectorCount == 0)
            return;

        var oldCollectionName = previous.CollectionName ?? GetVectorCollectionName(previous.Dimensions);
        if (string.IsNullOrWhiteSpace(oldCollectionName))
            return;

        try
        {
            var filter = new Filter();
            filter.Must.Add(MatchKeyword("indexId", indexId));
            if (string.Equals(oldCollectionName, activeCollectionName, StringComparison.Ordinal))
                filter.MustNot.Add(MatchKeyword("version", activeVersion));

            await _client.DeleteAsync(oldCollectionName, filter, wait: true,
                cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Old points are already invisible to readers because their version is no longer active. Keeping
            // the cleanup best effort avoids turning a successful save into a false failure.
            _logger.LogWarning(exception,
                "Could not remove inactive Qdrant points for index {IndexId} from collection {Collection}",
                indexId, oldCollectionName);
        }
    }

    private async Task<List<RetrievedPoint>> ScrollAllAsync(string collectionName, Filter? filter,
        bool withVectors, CancellationToken cancellationToken)
    {
        var points = new List<RetrievedPoint>();
        PointId? offset = null;

        do
        {
            var response = await _client.ScrollAsync(
                collectionName,
                filter: filter,
                limit: ScrollPageSize,
                offset: offset,
                payloadSelector: true,
                vectorsSelector: withVectors,
                cancellationToken: cancellationToken).ConfigureAwait(false);
            points.AddRange(response.Result);

            offset = response.NextPageOffset;
            if (offset is null || (!offset.HasNum && !offset.HasUuid))
                break;
        }
        while (true);

        return points;
    }

    private static (int Ordinal, CodeVector Vector) ToOrderedVector(RetrievedPoint point)
    {
        var vector = new CodeVector(
            GetRequiredString(point, "entityId"),
            GetRequiredString(point, "entityName"),
            GetRequiredString(point, "filePath"),
            point.Vectors.Vector.Dense.Data.ToArray(),
            GetRequiredString(point, "model"));
        return (GetRequiredInt32(point, "ordinal"), vector);
    }

    private static StoredVectorSetSummary ToSummary(RetrievedPoint point) =>
        new(
            GetRequiredString(point, "indexId"),
            GetRequiredString(point, "model"),
            GetRequiredInt32(point, "vectorCount"),
            GetRequiredInt32(point, "dimensions"),
            GetRequiredTimestamp(point, "storedAtUtc"));

    private static void ValidateResult(VectorizeResult result)
    {
        if (string.IsNullOrWhiteSpace(result.Model))
            throw new ArgumentException("The vectorization result must contain a model identifier.", nameof(result));

        var dimensions = result.Dimensions;
        if (result.Vectors.Count > 0 && dimensions <= 0)
            throw new ArgumentException("A non-empty vectorization result must contain non-empty vectors.",
                nameof(result));

        for (var index = 0; index < result.Vectors.Count; index++)
        {
            var vector = result.Vectors[index];
            if (vector.Dimensions != dimensions)
                throw new ArgumentException(
                    $"Vector {index} has {vector.Dimensions} dimensions, expected {dimensions}.",
                    nameof(result));
            if (vector.Values.Any(value => !float.IsFinite(value)))
                throw new ArgumentException($"Vector {index} contains a non-finite value.", nameof(result));
        }
    }

    private string GetVectorCollectionName(int dimensions) => $"{_collectionPrefix}_d{dimensions}";

    private static string SanitizeCollectionPrefix(string? value)
    {
        var prefix = string.IsNullOrWhiteSpace(value) ? DefaultCollectionPrefix : value.Trim();
        prefix = Regex.Replace(prefix, "[^A-Za-z0-9_-]", "_");
        return prefix.Length == 0 ? DefaultCollectionPrefix : prefix[..Math.Min(prefix.Length, 80)];
    }

    private static Distance ParseDistance(string? value) =>
        (value ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "cosine" => Distance.Cosine,
            "dot" => Distance.Dot,
            "euclid" or "euclidean" => Distance.Euclid,
            "manhattan" => Distance.Manhattan,
            _ => throw new ArgumentException(
                $"Unsupported Qdrant distance '{value}'. Supported values: Cosine, Dot, Euclid and Manhattan.",
                nameof(value))
        };

    private static Guid CreateStableGuid(string value)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(value));
        return new Guid(hash.AsSpan(0, 16));
    }

    private static string FormatTimestamp(DateTimeOffset value) =>
        value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    private static DateTimeOffset ParseTimestamp(string value) =>
        DateTimeOffset.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);

    private static string GetRequiredString(RetrievedPoint point, string key) =>
        GetOptionalString(point, key) ??
        throw new InvalidDataException($"Qdrant point is missing required string payload '{key}'.");

    private static string? GetOptionalString(RetrievedPoint point, string key) =>
        point.Payload.TryGetValue(key, out var value) &&
        value.KindCase == Value.KindOneofCase.StringValue
            ? value.StringValue
            : null;

    private static int GetRequiredInt32(RetrievedPoint point, string key)
    {
        if (!point.Payload.TryGetValue(key, out var value))
            throw new InvalidDataException($"Qdrant point is missing required integer payload '{key}'.");

        return value.KindCase switch
        {
            Value.KindOneofCase.IntegerValue when value.IntegerValue is >= int.MinValue and <= int.MaxValue =>
                (int)value.IntegerValue,
            Value.KindOneofCase.DoubleValue when value.DoubleValue is >= int.MinValue and <= int.MaxValue =>
                (int)value.DoubleValue,
            _ => throw new InvalidDataException($"Qdrant payload '{key}' is not a valid 32 bit integer.")
        };
    }

    private static DateTimeOffset GetRequiredTimestamp(RetrievedPoint point, string key) =>
        ParseTimestamp(GetRequiredString(point, key));

    private sealed record MetadataSnapshot(
        string ActiveVersion,
        string Model,
        int VectorCount,
        int Dimensions,
        DateTimeOffset StoredAtUtc,
        DateTimeOffset CreatedAtUtc,
        string? CollectionName,
        RepositoryDescriptor Repository);
}
