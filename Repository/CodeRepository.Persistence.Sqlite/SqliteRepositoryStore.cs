// SQLite implementation of the repository module store.
// Writes repository snapshots into their own file database with explicit SQL and one transaction per save,
// so a partially written snapshot is never readable and reloading reproduces the snapshot as it was saved.

using System.Globalization;
using CodeRepository.Domain;
using CodeRepository.Persistence.Abstractions;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CodeRepository.Persistence.Sqlite;

/// <summary>
/// Stores repository snapshots in a SQLite database file owned by the repository module. Every write runs in one
/// transaction and reads rebuild the snapshot, including the provider kind, revision kind and file inventory.
/// </summary>
public sealed class SqliteRepositoryStore : IRepositoryStore
{
    private readonly SemaphoreSlim _initializationGate = new(1, 1);
    private readonly string _connectionString;
    private readonly ILogger<SqliteRepositoryStore> _logger;
    private volatile bool _initialized;

    /// <summary>
    /// Creates the store for the connection string bound from <see cref="RepositoryStoreOptions"/>.
    /// </summary>
    /// <param name="options">Options holding the provider identifier and connection string.</param>
    /// <param name="logger">Logger for initialization progress and save summaries.</param>
    /// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the configured provider is not SQLite.</exception>
    public SqliteRepositoryStore(IOptions<RepositoryStoreOptions> options, ILogger<SqliteRepositoryStore> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _connectionString = ResolveConnectionString(options.Value);
    }

    /// <inheritdoc />
    public Task InitializeAsync(CancellationToken cancellationToken = default) =>
        EnsureInitializedAsync(cancellationToken);

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="snapshot"/> is <see langword="null"/>.</exception>
    public async Task<string> SaveSnapshotAsync(RepositorySnapshot snapshot,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);

        var repositoryId = RepositorySnapshotKeys.ForRepository(snapshot.Identity);
        var snapshotId = RepositorySnapshotKeys.ForSnapshot(snapshot.Identity, snapshot.Revision);
        var storedAt = DateTimeOffset.UtcNow;

        // The total is computed before the snapshot row so the row can be written in one statement, and files
        // whose size the provider could not report simply contribute nothing.
        var totalSizeInBytes = snapshot.Files.Sum(file => file.SizeInBytes ?? 0L);

        await using var connection = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = (SqliteTransaction)
            await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        // The repository row outlives the snapshot and keeps the first time the location was ever captured.
        await UpsertRepositoryAsync(connection, transaction, repositoryId, snapshot.Identity, storedAt,
            cancellationToken).ConfigureAwait(false);
        await DeleteSnapshotRowsAsync(connection, transaction, snapshotId, cancellationToken).ConfigureAwait(false);
        await InsertSnapshotRowAsync(connection, transaction, snapshotId, repositoryId, snapshot, totalSizeInBytes,
            storedAt, cancellationToken).ConfigureAwait(false);
        await InsertFilesAsync(connection, transaction, snapshotId, snapshot, cancellationToken).ConfigureAwait(false);

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

        _logger.LogDebug("Stored repository snapshot {SnapshotId} for {RepositoryName} with {FileCount} files",
            snapshotId, snapshot.Identity.Name, snapshot.Files.Count);
        return snapshotId;
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentException">Thrown when <paramref name="snapshotId"/> is blank.</exception>
    public async Task<StoredRepositorySnapshot?> LoadSnapshotAsync(string snapshotId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(snapshotId);
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);

        await using var connection = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        await using var headerCommand = connection.CreateCommand();
        headerCommand.CommandText =
            """
            SELECT repository_id, revision_value, revision_kind, captured_at, stored_at
            FROM repository_snapshots
            WHERE id = @id
            """;
        headerCommand.Parameters.AddWithValue("@id", snapshotId);

        string repositoryId;
        string revisionValue;
        string revisionKind;
        DateTimeOffset capturedAt;
        DateTimeOffset storedAt;

        await using (var reader = await headerCommand.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
        {
            if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                return null;

            repositoryId = reader.GetString(0);
            revisionValue = reader.GetString(1);
            revisionKind = reader.GetString(2);
            capturedAt = ParseTimestamp(reader.GetString(3));
            storedAt = ParseTimestamp(reader.GetString(4));
        }

        await using var repositoryCommand = connection.CreateCommand();
        repositoryCommand.CommandText =
            "SELECT name, location, provider, default_branch FROM repositories WHERE id = @id";
        repositoryCommand.Parameters.AddWithValue("@id", repositoryId);

        RepositoryIdentity identity;
        await using (var reader = await repositoryCommand.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
        {
            if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                throw new InvalidDataException(
                    $"Repository '{repositoryId}' is missing while its snapshot row exists.");

            identity = new RepositoryIdentity(reader.GetString(0), reader.GetString(1),
                ParseProviderKind(reader.GetString(2)), ReadNullableString(reader, 3));
        }

        await using var filesCommand = connection.CreateCommand();
        filesCommand.CommandText =
            """
            SELECT relative_path, language, size_in_bytes
            FROM repository_files
            WHERE snapshot_id = @id
            ORDER BY ordinal
            """;
        filesCommand.Parameters.AddWithValue("@id", snapshotId);

        var files = new List<RepositoryFileEntry>();
        await using (var reader = await filesCommand.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
        {
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                files.Add(new RepositoryFileEntry(reader.GetString(0), reader.GetString(1),
                    reader.IsDBNull(2) ? null : reader.GetInt64(2)));
            }
        }

        var revision = new RepositoryRevision(revisionValue, ParseRevisionKind(revisionKind));
        var snapshot = new RepositorySnapshot(identity, revision, files, capturedAt);
        return new StoredRepositorySnapshot(snapshotId, snapshot, storedAt);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<StoredRepositorySnapshotSummary>> ListSnapshotsAsync(
        string? repositoryName = null, CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);

        await using var connection = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT s.id, s.captured_at, s.stored_at, s.file_count, s.total_size_bytes, s.revision_value,
                   s.revision_kind, r.name, r.location, r.provider, r.default_branch
            FROM repository_snapshots s
            INNER JOIN repositories r ON r.id = s.repository_id
            WHERE (@name IS NULL OR r.name = @name)
            ORDER BY s.stored_at DESC, s.id
            """;
        command.Parameters.AddWithValue("@name", (object?)repositoryName ?? DBNull.Value);

        var summaries = new List<StoredRepositorySnapshotSummary>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var identity = new RepositoryIdentity(reader.GetString(7), reader.GetString(8),
                ParseProviderKind(reader.GetString(9)), ReadNullableString(reader, 10));
            var revision = new RepositoryRevision(reader.GetString(5), ParseRevisionKind(reader.GetString(6)));
            summaries.Add(new StoredRepositorySnapshotSummary(
                reader.GetString(0),
                identity,
                revision,
                ParseTimestamp(reader.GetString(1)),
                ParseTimestamp(reader.GetString(2)),
                reader.GetInt32(3),
                reader.GetInt64(4)));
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

            _initialized = true;
            _logger.LogInformation("SQLite repository store initialized at {DataSource}", _connectionString);
        }
        finally
        {
            _initializationGate.Release();
        }
    }

    /// <summary>
    /// Validates the provider and resolves a relative database path against the process working directory, so a
    /// configured value like <c>repositories.db</c> lands next to whatever directory the host was started in.
    /// </summary>
    private static string ResolveConnectionString(RepositoryStoreOptions options)
    {
        if (options is null)
            throw new ArgumentNullException(nameof(options));

        if (!string.Equals(options.Provider, RepositoryStoreProviders.Sqlite, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                $"SqliteRepositoryStore cannot serve provider '{options.Provider}'. Supported values: " +
                $"'{RepositoryStoreProviders.Sqlite}'.");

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

    private static async Task UpsertRepositoryAsync(SqliteConnection connection, SqliteTransaction transaction,
        string repositoryId, RepositoryIdentity identity, DateTimeOffset capturedAt,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        // first_captured_at is only written on insert: the upsert refreshes the descriptive columns and the last
        // seen timestamp, while the original discovery time is preserved for reporting.
        command.CommandText =
            """
            INSERT INTO repositories (id, name, location, provider, default_branch, first_captured_at, last_captured_at)
            VALUES (@id, @name, @location, @provider, @default_branch, @captured_at, @captured_at)
            ON CONFLICT (id) DO UPDATE SET
                name = excluded.name,
                location = excluded.location,
                provider = excluded.provider,
                default_branch = excluded.default_branch,
                last_captured_at = excluded.last_captured_at
            """;
        command.Parameters.AddWithValue("@id", repositoryId);
        command.Parameters.AddWithValue("@name", identity.Name);
        command.Parameters.AddWithValue("@location", identity.Location);
        command.Parameters.AddWithValue("@provider", identity.Provider.ToString());
        command.Parameters.AddWithValue("@default_branch", ToDatabaseValue(identity.DefaultBranch));
        command.Parameters.AddWithValue("@captured_at", FormatTimestamp(capturedAt));

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task DeleteSnapshotRowsAsync(SqliteConnection connection, SqliteTransaction transaction,
        string snapshotId, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        // Files are removed explicitly as well as by cascade, so replacement never depends on the engine
        // enforcing foreign keys and can never leave orphaned rows behind.
        command.CommandText =
            """
            DELETE FROM repository_files WHERE snapshot_id = @id;
            DELETE FROM repository_snapshots WHERE id = @id;
            """;
        command.Parameters.AddWithValue("@id", snapshotId);

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task InsertSnapshotRowAsync(SqliteConnection connection, SqliteTransaction transaction,
        string snapshotId, string repositoryId, RepositorySnapshot snapshot, long totalSizeInBytes,
        DateTimeOffset storedAt, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            """
            INSERT INTO repository_snapshots (id, repository_id, revision_value, revision_kind, captured_at,
                stored_at, file_count, total_size_bytes)
            VALUES (@id, @repository_id, @revision_value, @revision_kind, @captured_at, @stored_at, @file_count,
                @total_size_bytes)
            """;
        command.Parameters.AddWithValue("@id", snapshotId);
        command.Parameters.AddWithValue("@repository_id", repositoryId);
        command.Parameters.AddWithValue("@revision_value", snapshot.Revision.Value);
        command.Parameters.AddWithValue("@revision_kind", snapshot.Revision.Kind.ToString());
        command.Parameters.AddWithValue("@captured_at", FormatTimestamp(snapshot.CapturedAtUtc));
        command.Parameters.AddWithValue("@stored_at", FormatTimestamp(storedAt));
        command.Parameters.AddWithValue("@file_count", snapshot.Files.Count);
        command.Parameters.AddWithValue("@total_size_bytes", totalSizeInBytes);

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task InsertFilesAsync(SqliteConnection connection, SqliteTransaction transaction,
        string snapshotId, RepositorySnapshot snapshot, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            """
            INSERT INTO repository_files (snapshot_id, relative_path, language, size_in_bytes, ordinal)
            VALUES (@snapshot_id, @relative_path, @language, @size_in_bytes, @ordinal)
            """;
        var snapshotParameter = command.Parameters.Add("@snapshot_id", SqliteType.Text);
        var pathParameter = command.Parameters.Add("@relative_path", SqliteType.Text);
        var languageParameter = command.Parameters.Add("@language", SqliteType.Text);
        var sizeParameter = command.Parameters.Add("@size_in_bytes", SqliteType.Integer);
        var ordinalParameter = command.Parameters.Add("@ordinal", SqliteType.Integer);
        snapshotParameter.Value = snapshotId;

        for (var ordinal = 0; ordinal < snapshot.Files.Count; ordinal++)
        {
            var file = snapshot.Files[ordinal];
            pathParameter.Value = file.RelativePath;
            languageParameter.Value = file.Language;
            sizeParameter.Value = file.SizeInBytes is long size ? size : DBNull.Value;
            ordinalParameter.Value = ordinal;
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Parses a provider kind, falling back to the first declared member so an unrecognized value from an older
    /// schema does not fail a read.
    /// </summary>
    private static RepositoryProviderKind ParseProviderKind(string value) =>
        Enum.TryParse<RepositoryProviderKind>(value, ignoreCase: false, out var kind) ? kind : default;

    /// <summary>
    /// Parses a revision kind, falling back to <see cref="RepositoryRevisionKind.Unknown"/> so an unrecognized
    /// value from an older schema does not fail a read.
    /// </summary>
    private static RepositoryRevisionKind ParseRevisionKind(string value) =>
        Enum.TryParse<RepositoryRevisionKind>(value, ignoreCase: false, out var kind)
            ? kind
            : RepositoryRevisionKind.Unknown;

    private static object ToDatabaseValue(string? value) => value is null ? DBNull.Value : value;

    private static string? ReadNullableString(SqliteDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);

    /// <summary>
    /// Formats a timestamp as round trippable ISO 8601 UTC text, which sorts lexicographically and stores without
    /// depending on the machine culture.
    /// </summary>
    private static string FormatTimestamp(DateTimeOffset value) =>
        value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    private static DateTimeOffset ParseTimestamp(string value) =>
        DateTimeOffset.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
}
