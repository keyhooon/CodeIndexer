// SQLite implementation of the core module store.
// Writes the central code model into its own file database with explicit SQL and one transaction per save,
// so a partially written index is never readable and reloading reproduces the model as it was saved.

using System.Globalization;
using CodeIndexer.Domain.Abstractions;
using CodeIndexer.Persistence.Abstractions;
using CodeIndexer.Syntax.Domain;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CodeIndexer.Persistence.Sqlite;

/// <summary>
/// Stores code indexes in a SQLite database file owned by the core module. Every write runs in one transaction,
/// relationships and diagnostics are attributed to their file so both the file level and the index level survive
/// a round trip, and reads rebuild the core domain model without exposing the schema to callers.
/// </summary>
public sealed class SqliteCodeIndexStore : ICodeIndexStore
{
    // Modifiers are stored as a single column, joined with a unit separator so a modifier can never contain the
    // delimiter by accident and the list survives lossless parsing.
    private const char ModifierSeparator = '\u001f';

    private readonly SemaphoreSlim _initializationGate = new(1, 1);
    private readonly string _connectionString;
    private readonly ILogger<SqliteCodeIndexStore> _logger;
    private volatile bool _initialized;

    /// <summary>
    /// Creates the store for the connection string bound from <see cref="CodeIndexStoreOptions"/>.
    /// </summary>
    /// <param name="options">Options holding the provider identifier and connection string.</param>
    /// <param name="logger">Logger for initialization progress and save summaries.</param>
    /// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the configured provider is not SQLite.</exception>
    public SqliteCodeIndexStore(IOptions<CodeIndexStoreOptions> options, ILogger<SqliteCodeIndexStore> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _connectionString = ResolveConnectionString(options.Value);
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

        var repositoryId = CodeIndexKeys.ForRepository(index.Repository);
        var indexId = CodeIndexKeys.ForIndex(index.Repository);
        var storedAt = DateTimeOffset.UtcNow;

        await using var connection = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = (SqliteTransaction)
            await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        // The repository row outlives the index and keeps the first time the location was ever indexed, while
        // the index rows are replaced wholesale so a re-index never leaves stale children behind.
        await UpsertRepositoryAsync(connection, transaction, repositoryId, index.Repository, storedAt,
            cancellationToken).ConfigureAwait(false);
        await DeleteIndexRowsAsync(connection, transaction, indexId, cancellationToken).ConfigureAwait(false);
        await InsertIndexRowAsync(connection, transaction, indexId, repositoryId, index, storedAt, cancellationToken)
            .ConfigureAwait(false);
        await InsertFilesAsync(connection, transaction, indexId, index, cancellationToken).ConfigureAwait(false);
        await InsertEntitiesAsync(connection, transaction, indexId, index, cancellationToken).ConfigureAwait(false);
        await InsertRelationshipsAsync(connection, transaction, indexId, index, cancellationToken).ConfigureAwait(false);
        await InsertDiagnosticsAsync(connection, transaction, indexId, index, cancellationToken).ConfigureAwait(false);

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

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

        await using var connection = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        var header = await ReadIndexHeaderAsync(connection, indexId, cancellationToken).ConfigureAwait(false);
        if (header is null)
            return null;

        var descriptor = await ReadRepositoryDescriptorAsync(connection, header.Value, cancellationToken)
            .ConfigureAwait(false);

        var fileHeaders = await ReadFileHeadersAsync(connection, indexId, cancellationToken).ConfigureAwait(false);
        var entitiesByFile = await ReadEntitiesAsync(connection, indexId, cancellationToken).ConfigureAwait(false);
        var relationships = await ReadRelationshipsAsync(connection, indexId, cancellationToken).ConfigureAwait(false);
        var diagnosticsByFile = await ReadDiagnosticsAsync(connection, indexId, cancellationToken).ConfigureAwait(false);

        // Files are rebuilt from the stored inventory, so an unsupported file without entities is still reported.
        var files = new List<CodeFile>(fileHeaders.Count);
        foreach (var file in fileHeaders)
        {
            files.Add(new CodeFile(file.Path, file.Language, entitiesByFile.GetValueOrDefault(file.Path, EmptyEntities),
                relationships.ByFile.GetValueOrDefault(file.Path, EmptyRelationships),
                diagnosticsByFile.GetValueOrDefault(file.Path, EmptyDiagnostics)));
        }

        // The index level relationship list is the original order restored from the ordinal column, while the
        // file level lists are the same rows grouped by the file they were attributed to.
        var index = new CodeIndex(descriptor, files, relationships.All, header.Value.CreatedAtUtc);
        return new StoredCodeIndex(indexId, index, header.Value.StoredAtUtc);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
    public async Task<IReadOnlyList<StoredCodeIndexSummary>> ListAsync(string? repositoryName = null,
        CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);

        await using var connection = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT i.id, i.created_at, i.stored_at, i.revision, r.name, r.location, r.provider,
                   i.file_count, i.entity_count, i.relationship_count, i.diagnostic_count
            FROM code_indices i
            INNER JOIN repositories r ON r.id = i.repository_id
            WHERE (@name IS NULL OR r.name = @name)
            ORDER BY i.stored_at DESC, i.id
            """;
        command.Parameters.AddWithValue("@name", (object?)repositoryName ?? DBNull.Value);

        var summaries = new List<StoredCodeIndexSummary>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var descriptor = new RepositoryDescriptor(reader.GetString(4), reader.GetString(5), reader.GetString(6),
                ReadNullableString(reader, 3));
            summaries.Add(new StoredCodeIndexSummary(
                reader.GetString(0),
                descriptor,
                ParseTimestamp(reader.GetString(1)),
                ParseTimestamp(reader.GetString(2)),
                reader.GetInt32(7),
                reader.GetInt32(8),
                reader.GetInt32(9),
                reader.GetInt32(10)));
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
            _logger.LogInformation("SQLite code index store initialized at {DataSource}", _connectionString);
        }
        finally
        {
            _initializationGate.Release();
        }
    }

    /// <summary>
    /// Validates the provider and resolves a relative database path against the process working directory, so a
    /// configured value like <c>code-index.db</c> lands next to whatever directory the host was started in.
    /// </summary>
    private static string ResolveConnectionString(CodeIndexStoreOptions options)
    {
        if (options is null)
            throw new ArgumentNullException(nameof(options));

        if (!string.Equals(options.Provider, CodeIndexStoreProviders.Sqlite, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                $"SqliteCodeIndexStore cannot serve provider '{options.Provider}'. Supported values: " +
                $"'{CodeIndexStoreProviders.Sqlite}'.");

        var builder = new SqliteConnectionStringBuilder(options.ConnectionString);
        var dataSource = builder.DataSource;
        var isSpecial = string.IsNullOrWhiteSpace(dataSource) || IsSpecialDataSource(dataSource);
        if (!isSpecial && !Path.IsPathRooted(dataSource))
        {
            builder.DataSource = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), dataSource));
        }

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
        string repositoryId, RepositoryDescriptor repository, DateTimeOffset storedAt,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        // first_indexed_at is only written on insert: the upsert refreshes the descriptive columns and the last
        // seen timestamp, while the original discovery time is preserved for reporting.
        command.CommandText =
            """
            INSERT INTO repositories (id, name, location, provider, revision, first_indexed_at, last_indexed_at)
            VALUES (@id, @name, @location, @provider, @revision, @stored_at, @stored_at)
            ON CONFLICT (id) DO UPDATE SET
                name = excluded.name,
                location = excluded.location,
                provider = excluded.provider,
                revision = excluded.revision,
                last_indexed_at = excluded.last_indexed_at
            """;
        command.Parameters.AddWithValue("@id", repositoryId);
        command.Parameters.AddWithValue("@name", repository.Name);
        command.Parameters.AddWithValue("@location", repository.Location);
        command.Parameters.AddWithValue("@provider", repository.Provider);
        command.Parameters.AddWithValue("@revision", (object?)repository.Revision ?? DBNull.Value);
        command.Parameters.AddWithValue("@stored_at", FormatTimestamp(storedAt));

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task DeleteIndexRowsAsync(SqliteConnection connection, SqliteTransaction transaction,
        string indexId, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        // Children are removed explicitly as well as by cascade, so replacement never depends on the engine
        // enforcing foreign keys and can never leave orphaned rows behind.
        command.CommandText =
            """
            DELETE FROM code_diagnostics WHERE index_id = @id;
            DELETE FROM code_relationships WHERE index_id = @id;
            DELETE FROM code_entities WHERE index_id = @id;
            DELETE FROM code_files WHERE index_id = @id;
            DELETE FROM code_indices WHERE id = @id;
            """;
        command.Parameters.AddWithValue("@id", indexId);

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task InsertIndexRowAsync(SqliteConnection connection, SqliteTransaction transaction,
        string indexId, string repositoryId, CodeIndex index, DateTimeOffset storedAt,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            """
            INSERT INTO code_indices (id, repository_id, revision, created_at, stored_at, file_count, entity_count,
                relationship_count, diagnostic_count)
            VALUES (@id, @repository_id, @revision, @created_at, @stored_at, @file_count, @entity_count,
                @relationship_count, @diagnostic_count)
            """;
        command.Parameters.AddWithValue("@id", indexId);
        command.Parameters.AddWithValue("@repository_id", repositoryId);
        command.Parameters.AddWithValue("@revision", (object?)index.Repository.Revision ?? DBNull.Value);
        command.Parameters.AddWithValue("@created_at", FormatTimestamp(index.CreatedAtUtc));
        command.Parameters.AddWithValue("@stored_at", FormatTimestamp(storedAt));
        command.Parameters.AddWithValue("@file_count", index.Files.Count);
        command.Parameters.AddWithValue("@entity_count", index.EnumerateEntities().Count());
        command.Parameters.AddWithValue("@relationship_count", index.Relationships.Count);
        command.Parameters.AddWithValue("@diagnostic_count", index.EnumerateDiagnostics().Count());

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task InsertFilesAsync(SqliteConnection connection, SqliteTransaction transaction,
        string indexId, CodeIndex index, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            """
            INSERT INTO code_files (index_id, relative_path, language, entity_count, diagnostic_count, ordinal)
            VALUES (@index_id, @relative_path, @language, @entity_count, @diagnostic_count, @ordinal)
            """;
        var indexParameter = command.Parameters.Add("@index_id", SqliteType.Text);
        var pathParameter = command.Parameters.Add("@relative_path", SqliteType.Text);
        var languageParameter = command.Parameters.Add("@language", SqliteType.Text);
        var entityCountParameter = command.Parameters.Add("@entity_count", SqliteType.Integer);
        var diagnosticCountParameter = command.Parameters.Add("@diagnostic_count", SqliteType.Integer);
        var ordinalParameter = command.Parameters.Add("@ordinal", SqliteType.Integer);
        indexParameter.Value = indexId;

        for (var ordinal = 0; ordinal < index.Files.Count; ordinal++)
        {
            var file = index.Files[ordinal];
            pathParameter.Value = file.RelativePath;
            languageParameter.Value = file.Language;
            entityCountParameter.Value = file.Entities.Count;
            diagnosticCountParameter.Value = file.Diagnostics.Count;
            ordinalParameter.Value = ordinal;
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task InsertEntitiesAsync(SqliteConnection connection, SqliteTransaction transaction,
        string indexId, CodeIndex index, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            """
            INSERT INTO code_entities (index_id, entity_id, kind, name, qualified_name, parent_id, signature,
                file_path, start_line, start_column, end_line, end_column, modifiers, tag, ordinal)
            VALUES (@index_id, @entity_id, @kind, @name, @qualified_name, @parent_id, @signature, @file_path,
                @start_line, @start_column, @end_line, @end_column, @modifiers, @tag, @ordinal)
            """;
        var indexParameter = command.Parameters.Add("@index_id", SqliteType.Text);
        var idParameter = command.Parameters.Add("@entity_id", SqliteType.Text);
        var kindParameter = command.Parameters.Add("@kind", SqliteType.Text);
        var nameParameter = command.Parameters.Add("@name", SqliteType.Text);
        var qualifiedNameParameter = command.Parameters.Add("@qualified_name", SqliteType.Text);
        var parentIdParameter = command.Parameters.Add("@parent_id", SqliteType.Text);
        var signatureParameter = command.Parameters.Add("@signature", SqliteType.Text);
        var filePathParameter = command.Parameters.Add("@file_path", SqliteType.Text);
        var startLineParameter = command.Parameters.Add("@start_line", SqliteType.Integer);
        var startColumnParameter = command.Parameters.Add("@start_column", SqliteType.Integer);
        var endLineParameter = command.Parameters.Add("@end_line", SqliteType.Integer);
        var endColumnParameter = command.Parameters.Add("@end_column", SqliteType.Integer);
        var modifiersParameter = command.Parameters.Add("@modifiers", SqliteType.Text);
        var tagParameter = command.Parameters.Add("@tag", SqliteType.Text);
        var ordinalParameter = command.Parameters.Add("@ordinal", SqliteType.Integer);
        indexParameter.Value = indexId;

        var ordinal = 0;
        foreach (var entity in index.EnumerateEntities())
        {
            idParameter.Value = entity.Id;
            kindParameter.Value = entity.Kind.ToString();
            nameParameter.Value = entity.Name;
            qualifiedNameParameter.Value = ToDatabaseValue(entity.QualifiedName);
            parentIdParameter.Value = ToDatabaseValue(entity.ParentId);
            signatureParameter.Value = entity.Signature;
            filePathParameter.Value = entity.FilePath;
            startLineParameter.Value = entity.Span.StartLine;
            startColumnParameter.Value = entity.Span.StartColumn;
            endLineParameter.Value = entity.Span.EndLine;
            endColumnParameter.Value = entity.Span.EndColumn;
            modifiersParameter.Value = string.Join(ModifierSeparator, entity.Modifiers);
            tagParameter.Value = entity.Tag.ToJsonString();
            ordinalParameter.Value = ordinal++;
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task InsertRelationshipsAsync(SqliteConnection connection, SqliteTransaction transaction,
        string indexId, CodeIndex index, CancellationToken cancellationToken)
    {
        // Relationships are written once, attributed to the file of their source entity, so the file level lists
        // and the index level list are both restored from the same rows and in the same ordinal order.
        var filesByEntityId = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var entity in index.EnumerateEntities())
            filesByEntityId[entity.Id] = entity.FilePath;

        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            """
            INSERT INTO code_relationships (index_id, source_id, kind, target_name, target_id, file_path, ordinal)
            VALUES (@index_id, @source_id, @kind, @target_name, @target_id, @file_path, @ordinal)
            """;
        var indexParameter = command.Parameters.Add("@index_id", SqliteType.Text);
        var sourceParameter = command.Parameters.Add("@source_id", SqliteType.Text);
        var kindParameter = command.Parameters.Add("@kind", SqliteType.Text);
        var targetNameParameter = command.Parameters.Add("@target_name", SqliteType.Text);
        var targetIdParameter = command.Parameters.Add("@target_id", SqliteType.Text);
        var filePathParameter = command.Parameters.Add("@file_path", SqliteType.Text);
        var ordinalParameter = command.Parameters.Add("@ordinal", SqliteType.Integer);
        indexParameter.Value = indexId;

        for (var ordinal = 0; ordinal < index.Relationships.Count; ordinal++)
        {
            var relationship = index.Relationships[ordinal];
            sourceParameter.Value = relationship.SourceId;
            kindParameter.Value = relationship.Kind.ToString();
            targetNameParameter.Value = relationship.TargetName;
            targetIdParameter.Value = ToDatabaseValue(relationship.TargetId);
            filePathParameter.Value = filesByEntityId.GetValueOrDefault(relationship.SourceId, string.Empty);
            ordinalParameter.Value = ordinal;
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task InsertDiagnosticsAsync(SqliteConnection connection, SqliteTransaction transaction,
        string indexId, CodeIndex index, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            """
            INSERT INTO code_diagnostics (index_id, diagnostic_id, severity, message, file_path, line, column, ordinal)
            VALUES (@index_id, @diagnostic_id, @severity, @message, @file_path, @line, @column, @ordinal)
            """;
        var indexParameter = command.Parameters.Add("@index_id", SqliteType.Text);
        var idParameter = command.Parameters.Add("@diagnostic_id", SqliteType.Text);
        var severityParameter = command.Parameters.Add("@severity", SqliteType.Text);
        var messageParameter = command.Parameters.Add("@message", SqliteType.Text);
        var filePathParameter = command.Parameters.Add("@file_path", SqliteType.Text);
        var lineParameter = command.Parameters.Add("@line", SqliteType.Integer);
        var columnParameter = command.Parameters.Add("@column", SqliteType.Integer);
        var ordinalParameter = command.Parameters.Add("@ordinal", SqliteType.Integer);
        indexParameter.Value = indexId;

        var ordinal = 0;
        foreach (var diagnostic in index.EnumerateDiagnostics())
        {
            idParameter.Value = diagnostic.Id;
            severityParameter.Value = diagnostic.Severity;
            messageParameter.Value = diagnostic.Message;
            filePathParameter.Value = diagnostic.FilePath;
            lineParameter.Value = diagnostic.Line;
            columnParameter.Value = diagnostic.Column;
            ordinalParameter.Value = ordinal++;
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task<IndexHeader?> ReadIndexHeaderAsync(SqliteConnection connection, string indexId,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT repository_id, revision, created_at, stored_at FROM code_indices WHERE id = @id";
        command.Parameters.AddWithValue("@id", indexId);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            return null;

        return new IndexHeader(reader.GetString(0), ReadNullableString(reader, 1),
            ParseTimestamp(reader.GetString(2)), ParseTimestamp(reader.GetString(3)));
    }

    private static async Task<RepositoryDescriptor> ReadRepositoryDescriptorAsync(SqliteConnection connection,
        IndexHeader header, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT name, location, provider FROM repositories WHERE id = @id";
        command.Parameters.AddWithValue("@id", header.RepositoryId);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            throw new InvalidDataException(
                $"Repository '{header.RepositoryId}' is missing while its index header exists.");

        return new RepositoryDescriptor(reader.GetString(0), reader.GetString(1), reader.GetString(2), header.Revision);
    }

    private static async Task<IReadOnlyList<FileHeader>> ReadFileHeadersAsync(SqliteConnection connection,
        string indexId, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT relative_path, language FROM code_files WHERE index_id = @id ORDER BY ordinal";
        command.Parameters.AddWithValue("@id", indexId);

        var files = new List<FileHeader>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            files.Add(new FileHeader(reader.GetString(0), reader.GetString(1)));

        return files;
    }

    private static async Task<IReadOnlyDictionary<string, IReadOnlyList<CodeEntity>>> ReadEntitiesAsync(
        SqliteConnection connection, string indexId, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT entity_id, kind, name, qualified_name, parent_id, signature, file_path, start_line, start_column,
                   end_line, end_column, modifiers, tag
            FROM code_entities
            WHERE index_id = @id
            ORDER BY ordinal
            """;
        command.Parameters.AddWithValue("@id", indexId);

        var byFile = new Dictionary<string, List<CodeEntity>>(StringComparer.Ordinal);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var filePath = reader.GetString(6);
            var span = new CodeSpan(filePath, reader.GetInt32(7), reader.GetInt32(8), reader.GetInt32(9),
                reader.GetInt32(10));
            var entity = new CodeEntity(
                reader.GetString(0),
                ParseEntityKind(reader.GetString(1)),
                reader.GetString(2),
                ReadNullableString(reader, 3),
                ReadNullableString(reader, 4),
                reader.GetString(5),
                filePath,
                span,
                ParseModifiers(reader.GetString(11)),
                CodeTag.Parse(reader.GetString(12)));

            byFile.TryAdd(filePath, []);
            byFile[filePath].Add(entity);
        }

        var result = new Dictionary<string, IReadOnlyList<CodeEntity>>(StringComparer.Ordinal);
        foreach (var (filePath, entities) in byFile)
            result[filePath] = entities;

        return result;
    }

    private static async Task<RelationshipSet> ReadRelationshipsAsync(SqliteConnection connection, string indexId,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT source_id, kind, target_name, target_id, file_path
            FROM code_relationships
            WHERE index_id = @id
            ORDER BY ordinal
            """;
        command.Parameters.AddWithValue("@id", indexId);

        var all = new List<CodeRelationship>();
        var byFile = new Dictionary<string, List<CodeRelationship>>(StringComparer.Ordinal);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var relationship = new CodeRelationship(reader.GetString(0), ParseRelationshipKind(reader.GetString(1)),
                reader.GetString(2), ReadNullableString(reader, 3));
            all.Add(relationship);

            var filePath = reader.GetString(4);
            byFile.TryAdd(filePath, []);
            byFile[filePath].Add(relationship);
        }

        var fileLookup = new Dictionary<string, IReadOnlyList<CodeRelationship>>(StringComparer.Ordinal);
        foreach (var (filePath, relationships) in byFile)
            fileLookup[filePath] = relationships;

        return new RelationshipSet(all, fileLookup);
    }

    private static async Task<IReadOnlyDictionary<string, IReadOnlyList<CodeDiagnostic>>> ReadDiagnosticsAsync(
        SqliteConnection connection, string indexId, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT diagnostic_id, severity, message, file_path, line, column
            FROM code_diagnostics
            WHERE index_id = @id
            ORDER BY ordinal
            """;
        command.Parameters.AddWithValue("@id", indexId);

        var byFile = new Dictionary<string, List<CodeDiagnostic>>(StringComparer.Ordinal);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var diagnostic = new CodeDiagnostic(reader.GetString(0), reader.GetString(1), reader.GetString(2),
                reader.GetString(3), reader.GetInt32(4), reader.GetInt32(5));
            var filePath = diagnostic.FilePath;
            byFile.TryAdd(filePath, []);
            byFile[filePath].Add(diagnostic);
        }

        var result = new Dictionary<string, IReadOnlyList<CodeDiagnostic>>(StringComparer.Ordinal);
        foreach (var (filePath, diagnostics) in byFile)
            result[filePath] = diagnostics;

        return result;
    }

    /// <summary>
    /// Parses an entity kind, falling back to <see cref="CodeEntityKind.Unknown"/> so an unrecognized value from
    /// an older schema does not fail a read.
    /// </summary>
    private static CodeEntityKind ParseEntityKind(string value) =>
        Enum.TryParse<CodeEntityKind>(value, ignoreCase: false, out var kind) ? kind : CodeEntityKind.Unknown;

    /// <summary>
    /// Parses a relationship kind. The enum has no unknown member, so an unrecognized value falls back to its
    /// first declared member instead of failing a read.
    /// </summary>
    private static CodeRelationshipKind ParseRelationshipKind(string value) =>
        Enum.TryParse<CodeRelationshipKind>(value, ignoreCase: false, out var kind)
            ? kind
            : default;

    private static IReadOnlyList<string> ParseModifiers(string value) =>
        value.Length == 0 ? [] : value.Split(ModifierSeparator);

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

    private static readonly IReadOnlyList<CodeEntity> EmptyEntities = [];
    private static readonly IReadOnlyList<CodeRelationship> EmptyRelationships = [];
    private static readonly IReadOnlyList<CodeDiagnostic> EmptyDiagnostics = [];

    /// <summary>Header of an index row, needed to build the descriptor and timestamps on load.</summary>
    private readonly record struct IndexHeader(string RepositoryId, string? Revision, DateTimeOffset CreatedAtUtc,
        DateTimeOffset StoredAtUtc);

    /// <summary>Path and detected language of a stored file, needed to rebuild a <see cref="CodeFile"/>.</summary>
    private readonly record struct FileHeader(string Path, string Language);

    /// <summary>Relationships of an index, kept both in original order and grouped by the file they belong to.</summary>
    private readonly record struct RelationshipSet(IReadOnlyList<CodeRelationship> All,
        IReadOnlyDictionary<string, IReadOnlyList<CodeRelationship>> ByFile);
}
