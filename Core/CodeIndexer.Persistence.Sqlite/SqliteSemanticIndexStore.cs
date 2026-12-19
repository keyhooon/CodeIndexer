using System.Globalization;
using System.Text.Json;
using CodeIndexer.Persistence.Abstractions;
using CodeIndexer.Semantic.Domain;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;

namespace CodeIndexer.Persistence.Sqlite;

/// <summary>Stores semantic indexes independently in the core SQLite database.</summary>
public sealed class SqliteSemanticIndexStore : ISemanticIndexStore
{
    private readonly string _connectionString;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private volatile bool _initialized;

    /// <summary>Creates a semantic store using the core index store options.</summary>
    public SqliteSemanticIndexStore(IOptions<CodeIndexStoreOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!string.Equals(options.Value.Provider, CodeIndexStoreProviders.Sqlite, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The semantic SQLite store requires the sqlite provider.");

        var builder = new SqliteConnectionStringBuilder(options.Value.ConnectionString);
        var source = builder.DataSource;
        if (!string.IsNullOrWhiteSpace(source) && source != ":memory:" && !source.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
        {
            builder.DataSource = Path.GetFullPath(source);
            var directory = Path.GetDirectoryName(builder.DataSource);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);
        }
        _connectionString = builder.ToString();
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
            await using var connection = new SqliteConnection(_connectionString);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var command = connection.CreateCommand();
            command.CommandText = """
                CREATE TABLE IF NOT EXISTS semantic_indices (
                    id TEXT PRIMARY KEY,
                    repository_name TEXT NOT NULL,
                    payload TEXT NOT NULL,
                    stored_at TEXT NOT NULL
                );
                CREATE INDEX IF NOT EXISTS ix_semantic_indices_repository ON semantic_indices(repository_name, stored_at DESC);
                """;
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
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
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO semantic_indices(id, repository_name, payload, stored_at)
            VALUES (@id, @name, @payload, @stored)
            ON CONFLICT(id) DO UPDATE SET repository_name = excluded.repository_name,
                payload = excluded.payload, stored_at = excluded.stored_at;
            """;
        command.Parameters.AddWithValue("@id", id);
        command.Parameters.AddWithValue("@name", index.Repository.Name);
        command.Parameters.AddWithValue("@payload", JsonSerializer.Serialize(index));
        command.Parameters.AddWithValue("@stored", DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        return id;
    }

    /// <inheritdoc />
    public async Task<StoredSemanticIndex?> LoadAsync(string indexId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(indexId);
        await InitializeAsync(cancellationToken).ConfigureAwait(false);
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT payload, stored_at FROM semantic_indices WHERE id = @id";
        command.Parameters.AddWithValue("@id", indexId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            return null;
        return new StoredSemanticIndex(indexId, Deserialize(reader.GetString(0)), ParseTimestamp(reader.GetString(1)));
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<StoredSemanticIndexSummary>> ListAsync(string? repositoryName = null, CancellationToken cancellationToken = default)
    {
        await InitializeAsync(cancellationToken).ConfigureAwait(false);
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, payload, stored_at FROM semantic_indices WHERE (@name IS NULL OR repository_name = @name) ORDER BY stored_at DESC, id";
        command.Parameters.AddWithValue("@name", (object?)repositoryName ?? DBNull.Value);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        var results = new List<StoredSemanticIndexSummary>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var index = Deserialize(reader.GetString(1));
            results.Add(new StoredSemanticIndexSummary(reader.GetString(0), index.Repository, index.SourceIndexId,
                index.CreatedAtUtc, ParseTimestamp(reader.GetString(2)), index.Files.Count,
                index.EnumerateEntities().Count(), index.Relationships.Count, index.EnumerateDiagnostics().Count()));
        }
        return results;
    }

    private static SemanticIndex Deserialize(string json) => JsonSerializer.Deserialize<SemanticIndex>(json)
        ?? throw new InvalidDataException("The stored semantic index is null.");

    private static DateTimeOffset ParseTimestamp(string value) =>
        DateTimeOffset.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
}
