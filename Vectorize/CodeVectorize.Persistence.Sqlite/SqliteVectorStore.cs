// SQLite implementation of the vectorization module store.
// Writes vector sets into their own file database with explicit SQL and one transaction per save, so a partially
// written set is never readable and reloading reproduces the vectors as they were saved.

using System.Globalization;
using System.Runtime.InteropServices;
using CodeIndexer.Domain.Abstractions;
using CodeVectorize.Domain;
using CodeVectorize.Persistence.Abstractions;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CodeVectorize.Persistence.Sqlite;

/// <summary>
/// Stores vector sets in a SQLite database file owned by the vectorization module. Every write runs in one
/// transaction and reads rebuild the vectorization result, including entity identity, model and vector order.
/// </summary>
public sealed class SqliteVectorStore : IVectorStore
{
    private readonly SemaphoreSlim _initializationGate = new(1, 1);
    private readonly string _connectionString;
    private readonly ILogger<SqliteVectorStore> _logger;
    private volatile bool _initialized;

    /// <summary>
    /// Creates the store for the connection string bound from <see cref="VectorStoreOptions"/>.
    /// </summary>
    /// <param name="options">Options holding the provider identifier and connection string.</param>
    /// <param name="logger">Logger for initialization progress and save summaries.</param>
    /// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the configured provider is not SQLite.</exception>
    public SqliteVectorStore(IOptions<VectorStoreOptions> options, ILogger<SqliteVectorStore> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _connectionString = ResolveConnectionString(options.Value);
    }

    /// <inheritdoc />
    public Task InitializeAsync(CancellationToken cancellationToken = default) =>
        EnsureInitializedAsync(cancellationToken);

    /// <inheritdoc />
    /// <exception cref="ArgumentException">Thrown when <paramref name="indexId"/> is blank.</exception>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="result"/> is <see langword="null"/>.</exception>
    public async Task SaveVectorsAsync(string indexId, VectorizeResult result,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(indexId);
        ArgumentNullException.ThrowIfNull(result);
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);

        var storedAt = DateTimeOffset.UtcNow;

        await using var connection = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = (SqliteTransaction)
            await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        await DeleteSetRowsAsync(connection, transaction, indexId, cancellationToken).ConfigureAwait(false);
        await InsertSetRowAsync(connection, transaction, indexId, result, storedAt, cancellationToken)
            .ConfigureAwait(false);
        await InsertVectorsAsync(connection, transaction, indexId, result, cancellationToken).ConfigureAwait(false);

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

        _logger.LogDebug("Stored {VectorCount} vectors for index {IndexId} using model {Model}",
            result.Vectors.Count, indexId, result.Model);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentException">Thrown when <paramref name="indexId"/> is blank.</exception>
    public async Task<StoredVectorSet?> LoadVectorsAsync(string indexId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(indexId);
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);

        await using var connection = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        string model;
        DateTimeOffset storedAt;
        string repositoryName;
        string repositoryLocation;
        string repositoryProvider;
        string? repositoryRevision;
        DateTimeOffset createdAt;
        await using (var headerCommand = connection.CreateCommand())
        {
            headerCommand.CommandText =
                """
                SELECT model, stored_at, repository_name, repository_location, repository_provider,
                       repository_revision, created_at
                FROM vector_sets
                WHERE index_id = @id
                """;
            headerCommand.Parameters.AddWithValue("@id", indexId);

            await using var reader = await headerCommand.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                return null;

            model = reader.GetString(0);
            storedAt = ParseTimestamp(reader.GetString(1));
            repositoryName = reader.GetString(2);
            repositoryLocation = reader.GetString(3);
            repositoryProvider = reader.GetString(4);
            repositoryRevision = reader.IsDBNull(5) ? null : reader.GetString(5);
            var createdAtText = reader.GetString(6);
            createdAt = string.IsNullOrWhiteSpace(createdAtText) ? storedAt : ParseTimestamp(createdAtText);
        }

        var vectors = new List<CodeVector>();
        await using (var vectorsCommand = connection.CreateCommand())
        {
            vectorsCommand.CommandText =
                """
                SELECT entity_id, entity_name, file_path, model, embedding
                FROM vectors
                WHERE index_id = @id
                ORDER BY ordinal
                """;
            vectorsCommand.Parameters.AddWithValue("@id", indexId);

            await using var reader = await vectorsCommand.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                vectors.Add(new CodeVector(
                    reader.GetString(0),
                    reader.GetString(1),
                    reader.GetString(2),
                    DecodeVector(reader.GetFieldValue<byte[]>(4)),
                    reader.GetString(3)));
            }
        }

        var result = new VectorizeResult(
            new RepositoryDescriptor(repositoryName, repositoryLocation, repositoryProvider, repositoryRevision),
            model,
            vectors,
            createdAt);
        return new StoredVectorSet(indexId, result, storedAt);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<StoredVectorSetSummary>> ListVectorSetsAsync(
        CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);

        await using var connection = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT index_id, model, vector_count, dimensions, stored_at
            FROM vector_sets
            ORDER BY stored_at DESC, index_id
            """;

        var summaries = new List<StoredVectorSetSummary>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            summaries.Add(new StoredVectorSetSummary(
                reader.GetString(0),
                reader.GetString(1),
                reader.GetInt32(2),
                reader.GetInt32(3),
                ParseTimestamp(reader.GetString(4))));
        }

        return summaries;
    }

    /// <summary>
    /// Opens a connection with foreign key enforcement on so the cascade rules of the schema are honoured
    /// regardless of the engine defaults.
    /// </summary>
    private async Task<SqliteConnection> OpenConnectionAsync(CancellationToken cancellationToken)
    {
        var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using var pragma = connection.CreateCommand();
        pragma.CommandText = "PRAGMA foreign_keys = ON;";
        await pragma.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        return connection;
    }

    /// <summary>
    /// Creates the schema once per process and reports progress. The gate keeps concurrent first callers from
    /// racing each other, while the flag makes later calls free.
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

            await using var connection = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
            await using var command = connection.CreateCommand();
            command.CommandText = SqliteSchema.CreateSchema;
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            await EnsureMetadataColumnsAsync(connection, cancellationToken).ConfigureAwait(false);

            _initialized = true;
            _logger.LogInformation("SQLite vector store initialized at {DataSource}", _connectionString);
        }
        finally
        {
            _initializationGate.Release();
        }
    }

    /// <summary>
    /// Validates the provider and resolves a relative database path against the process working directory, so a
    /// configured value like <c>vectors.db</c> lands next to whatever directory the host was started in.
    /// </summary>
    private static string ResolveConnectionString(VectorStoreOptions options)
    {
        if (options is null)
            throw new ArgumentNullException(nameof(options));

        if (!string.Equals(options.Provider, VectorStoreProviders.Sqlite, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                $"SqliteVectorStore cannot serve provider '{options.Provider}'. Supported values: " +
                $"'{VectorStoreProviders.Sqlite}'.");

        var builder = new SqliteConnectionStringBuilder(options.ConnectionString);
        var dataSource = builder.DataSource;
        var isSpecial = string.IsNullOrWhiteSpace(dataSource) || IsSpecialDataSource(dataSource);
        if (!isSpecial && !Path.IsPathRooted(dataSource))
            builder.DataSource = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), dataSource));

        // A file database needs its directory to exist before SQLite can create the file. Shared in memory and
        // URI data sources carry no path on disk, so they are left untouched.
        if (!isSpecial)
        {
            var directory = Path.GetDirectoryName(builder.DataSource);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);
        }

        return builder.ToString();
    }

    private static bool IsSpecialDataSource(string dataSource) =>
        dataSource is ":memory:" ||
        dataSource.StartsWith("file:", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Adds metadata columns to databases created by an earlier version of the store. SQLite has no
    /// <c>ADD COLUMN IF NOT EXISTS</c>, so the existing column names are inspected first.
    /// </summary>
    private static async Task EnsureMetadataColumnsAsync(SqliteConnection connection,
        CancellationToken cancellationToken)
    {
        var existingColumns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using (var infoCommand = connection.CreateCommand())
        {
            infoCommand.CommandText = "PRAGMA table_info(vector_sets);";
            await using var reader = await infoCommand.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                existingColumns.Add(reader.GetString(1));
        }

        var requiredColumns = new (string Name, string Definition)[]
        {
            ("repository_name", "TEXT NOT NULL DEFAULT ''"),
            ("repository_location", "TEXT NOT NULL DEFAULT ''"),
            ("repository_provider", "TEXT NOT NULL DEFAULT ''"),
            ("repository_revision", "TEXT"),
            ("created_at", "TEXT NOT NULL DEFAULT ''")
        };

        foreach (var (name, definition) in requiredColumns)
        {
            if (existingColumns.Contains(name))
                continue;

            await using var alterCommand = connection.CreateCommand();
            alterCommand.CommandText = $"ALTER TABLE vector_sets ADD COLUMN {name} {definition};";
            await alterCommand.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task DeleteSetRowsAsync(SqliteConnection connection, SqliteTransaction transaction,
        string indexId, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        // Vectors are removed explicitly as well as by cascade, so replacement never depends on the engine
        // enforcing foreign keys and can never leave orphaned rows behind.
        command.CommandText =
            """
            DELETE FROM vectors WHERE index_id = @id;
            DELETE FROM vector_sets WHERE index_id = @id;
            """;
        command.Parameters.AddWithValue("@id", indexId);

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task InsertSetRowAsync(SqliteConnection connection, SqliteTransaction transaction,
        string indexId, VectorizeResult result, DateTimeOffset storedAt, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            """
            INSERT INTO vector_sets (
                index_id, model, vector_count, dimensions, stored_at,
                repository_name, repository_location, repository_provider, repository_revision, created_at)
            VALUES (
                @index_id, @model, @vector_count, @dimensions, @stored_at,
                @repository_name, @repository_location, @repository_provider, @repository_revision, @created_at)
            """;
        command.Parameters.AddWithValue("@index_id", indexId);
        command.Parameters.AddWithValue("@model", result.Model);
        command.Parameters.AddWithValue("@vector_count", result.Vectors.Count);
        command.Parameters.AddWithValue("@dimensions", result.Dimensions);
        command.Parameters.AddWithValue("@stored_at", FormatTimestamp(storedAt));
        command.Parameters.AddWithValue("@repository_name", result.Repository.Name);
        command.Parameters.AddWithValue("@repository_location", result.Repository.Location);
        command.Parameters.AddWithValue("@repository_provider", result.Repository.Provider);
        command.Parameters.AddWithValue("@repository_revision", (object?)result.Repository.Revision ?? DBNull.Value);
        command.Parameters.AddWithValue("@created_at", FormatTimestamp(result.CreatedAtUtc));

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task InsertVectorsAsync(SqliteConnection connection, SqliteTransaction transaction,
        string indexId, VectorizeResult result, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            """
            INSERT INTO vectors (index_id, entity_id, entity_name, file_path, model, embedding, ordinal)
            VALUES (@index_id, @entity_id, @entity_name, @file_path, @model, @embedding, @ordinal)
            """;
        var indexParameter = command.Parameters.Add("@index_id", SqliteType.Text);
        var entityIdParameter = command.Parameters.Add("@entity_id", SqliteType.Text);
        var entityNameParameter = command.Parameters.Add("@entity_name", SqliteType.Text);
        var filePathParameter = command.Parameters.Add("@file_path", SqliteType.Text);
        var modelParameter = command.Parameters.Add("@model", SqliteType.Text);
        var embeddingParameter = command.Parameters.Add("@embedding", SqliteType.Blob);
        var ordinalParameter = command.Parameters.Add("@ordinal", SqliteType.Integer);
        indexParameter.Value = indexId;

        for (var ordinal = 0; ordinal < result.Vectors.Count; ordinal++)
        {
            var vector = result.Vectors[ordinal];
            entityIdParameter.Value = vector.EntityId;
            entityNameParameter.Value = vector.EntityName;
            filePathParameter.Value = vector.FilePath;
            modelParameter.Value = vector.Model;
            embeddingParameter.Value = EncodeVector(vector.Values);
            ordinalParameter.Value = ordinal;
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Encodes vector values as little endian 32 bit floats. The blob keeps dimensions and precision exact, so a
    /// reload returns the same values the embedding provider produced.
    /// </summary>
    private static byte[] EncodeVector(IReadOnlyList<float> values)
    {
        var buffer = new float[values.Count];
        for (var index = 0; index < values.Count; index++)
            buffer[index] = values[index];
        return MemoryMarshal.AsBytes(buffer.AsSpan()).ToArray();
    }

    private static IReadOnlyList<float> DecodeVector(byte[] bytes)
    {
        if (bytes.Length % sizeof(float) != 0)
            throw new InvalidDataException(
                $"Stored vector length {bytes.Length} is not a multiple of {sizeof(float)} bytes.");
        return MemoryMarshal.Cast<byte, float>(bytes).ToArray();
    }

    /// <summary>
    /// Formats a timestamp as round trippable ISO 8601 UTC text, which sorts lexicographically and stores without
    /// depending on the machine culture.
    /// </summary>
    private static string FormatTimestamp(DateTimeOffset value) =>
        value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    private static DateTimeOffset ParseTimestamp(string value) =>
        DateTimeOffset.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
}
