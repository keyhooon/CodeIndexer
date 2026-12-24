// SQLite implementation of the graph module store.
// Writes projected graphs into their own file database with explicit SQL and one transaction per save, so a
// partially written graph is never readable and reloading reproduces the graph as it was saved.

using System.Globalization;
using CodeGraph.Domain;
using CodeGraph.Persistence.Abstractions;
using CodeIndexer.Domain.Abstractions;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using GraphModel = CodeGraph.Domain.CodeGraph;

namespace CodeGraph.Persistence.Sqlite;

/// <summary>
/// Stores projected graphs in a SQLite database file owned by the graph module. Every write runs in one transaction
/// and reads rebuild the graph, including node order, edge order and resolution state.
/// </summary>
public sealed class SqliteGraphStore : IGraphStore
{
    private readonly SemaphoreSlim _initializationGate = new(1, 1);
    private readonly string _connectionString;
    private readonly ILogger<SqliteGraphStore> _logger;
    private volatile bool _initialized;

    /// <summary>
    /// Creates the store for the connection string bound from <see cref="GraphStoreOptions"/>.
    /// </summary>
    /// <param name="options">Options holding the provider identifier and connection string.</param>
    /// <param name="logger">Logger for initialization progress and save summaries.</param>
    /// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the configured provider is not SQLite.</exception>
    public SqliteGraphStore(IOptions<GraphStoreOptions> options, ILogger<SqliteGraphStore> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _connectionString = ResolveConnectionString(options.Value);
    }

    /// <inheritdoc />
    public Task InitializeAsync(CancellationToken cancellationToken = default) =>
        EnsureInitializedAsync(cancellationToken);

    /// <inheritdoc />
    /// <exception cref="ArgumentException">Thrown when <paramref name="graphId"/> is blank.</exception>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="graph"/> is <see langword="null"/>.</exception>
    public async Task SaveGraphAsync(string graphId, GraphModel graph, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(graphId);
        ArgumentNullException.ThrowIfNull(graph);
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);

        var storedAt = DateTimeOffset.UtcNow;
        var resolvedEdgeCount = graph.Edges.Count(edge => edge.IsResolved);

        await using var connection = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = (SqliteTransaction)
            await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        await DeleteGraphRowsAsync(connection, transaction, graphId, cancellationToken).ConfigureAwait(false);
        await InsertGraphRowAsync(connection, transaction, graphId, graph, resolvedEdgeCount, storedAt,
            cancellationToken).ConfigureAwait(false);
        if (graph.SemanticCreatedAtUtc is { } semanticCreatedAt)
        {
            await using var semanticCommand = connection.CreateCommand();
            semanticCommand.Transaction = transaction;
            semanticCommand.CommandText = "INSERT INTO graph_semantic_metadata (graph_id, semantic_created_at) VALUES (@id, @created)";
            semanticCommand.Parameters.AddWithValue("@id", graphId);
            semanticCommand.Parameters.AddWithValue("@created", FormatTimestamp(semanticCreatedAt));
            await semanticCommand.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
        await InsertNodesAsync(connection, transaction, graphId, graph, cancellationToken).ConfigureAwait(false);
        await InsertEdgesAsync(connection, transaction, graphId, graph, cancellationToken).ConfigureAwait(false);
        await InsertMetadataAsync(connection, transaction, graphId, graph, cancellationToken).ConfigureAwait(false);

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

        _logger.LogDebug("Stored graph {GraphId} with {NodeCount} nodes and {EdgeCount} edges",
            graphId, graph.Nodes.Count, graph.Edges.Count);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentException">Thrown when <paramref name="graphId"/> is blank.</exception>
    public async Task<StoredGraph?> LoadGraphAsync(string graphId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(graphId);
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);

        await using var connection = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        RepositoryDescriptor repository;
        DateTimeOffset createdAt;
        DateTimeOffset storedAt;
        DateTimeOffset? semanticCreatedAt = null;
        await using (var headerCommand = connection.CreateCommand())
        {
            headerCommand.CommandText =
                """
                SELECT g.repository_name, g.repository_location, g.repository_provider, g.repository_revision, g.created_at,
                       g.stored_at, m.semantic_created_at
                FROM graphs g LEFT JOIN graph_semantic_metadata m ON m.graph_id = g.id
                WHERE g.id = @id
                """;
            headerCommand.Parameters.AddWithValue("@id", graphId);

            await using var reader = await headerCommand.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                return null;

            repository = new RepositoryDescriptor(reader.GetString(0), reader.GetString(1), reader.GetString(2),
                ReadNullableString(reader, 3));
            createdAt = ParseTimestamp(reader.GetString(4));
            storedAt = ParseTimestamp(reader.GetString(5));
            semanticCreatedAt = reader.IsDBNull(6) ? null : ParseTimestamp(reader.GetString(6));
        }

        var nodes = new List<CodeGraphNode>();
        await using (var nodesCommand = connection.CreateCommand())
        {
            nodesCommand.CommandText =
                """
                SELECT n.node_id, n.kind, n.label, n.file_path, n.line, m.domain, m.metadata_json
                FROM graph_nodes n LEFT JOIN graph_item_metadata m
                    ON m.graph_id = n.graph_id AND m.item_type = 'node' AND m.ordinal = n.ordinal
                WHERE n.graph_id = @id
                ORDER BY n.ordinal
                """;
            nodesCommand.Parameters.AddWithValue("@id", graphId);

            await using var reader = await nodesCommand.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                nodes.Add(new CodeGraphNode(reader.GetString(0), reader.GetString(1), reader.GetString(2),
                    ReadNullableString(reader, 3), reader.IsDBNull(4) ? null : reader.GetInt32(4),
                    ReadNullableString(reader, 5), ReadNullableString(reader, 6)));
            }
        }

        var edges = new List<CodeGraphEdge>();
        await using (var edgesCommand = connection.CreateCommand())
        {
            edgesCommand.CommandText =
                """
                SELECT e.source_id, e.target_id, e.target_name, e.kind, e.is_resolved, m.domain, m.metadata_json
                FROM graph_edges e LEFT JOIN graph_item_metadata m
                    ON m.graph_id = e.graph_id AND m.item_type = 'edge' AND m.ordinal = e.ordinal
                WHERE e.graph_id = @id
                ORDER BY e.ordinal
                """;
            edgesCommand.Parameters.AddWithValue("@id", graphId);

            await using var reader = await edgesCommand.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                edges.Add(new CodeGraphEdge(reader.GetString(0), ReadNullableString(reader, 1), reader.GetString(2),
                    reader.GetString(3), reader.GetInt32(4) != 0, ReadNullableString(reader, 5), ReadNullableString(reader, 6)));
            }
        }

        return new StoredGraph(graphId, new GraphModel(repository, nodes, edges, createdAt, semanticCreatedAt), storedAt);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<StoredGraphSummary>> ListGraphsAsync(
        CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);

        await using var connection = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT id, stored_at, node_count, edge_count, resolved_edge_count
            FROM graphs
            ORDER BY stored_at DESC, id
            """;

        var summaries = new List<StoredGraphSummary>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            summaries.Add(new StoredGraphSummary(
                reader.GetString(0),
                ParseTimestamp(reader.GetString(1)),
                reader.GetInt32(2),
                reader.GetInt32(3),
                reader.GetInt32(4)));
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
            _logger.LogInformation("SQLite graph store initialized at {DataSource}", _connectionString);
        }
        finally
        {
            _initializationGate.Release();
        }
    }

    /// <summary>
    /// Validates the provider and resolves a relative database path against the process working directory, so a
    /// configured value like <c>graphs.db</c> lands next to whatever directory the host was started in.
    /// </summary>
    private static string ResolveConnectionString(GraphStoreOptions options)
    {
        if (options is null)
            throw new ArgumentNullException(nameof(options));

        if (!string.Equals(options.Provider, GraphStoreProviders.Sqlite, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                $"SqliteGraphStore cannot serve provider '{options.Provider}'. Supported values: " +
                $"'{GraphStoreProviders.Sqlite}'.");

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

    private static async Task DeleteGraphRowsAsync(SqliteConnection connection, SqliteTransaction transaction,
        string graphId, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        // Children are removed explicitly as well as by cascade, so replacement never depends on the engine
        // enforcing foreign keys and can never leave orphaned rows behind.
        command.CommandText =
            """
            DELETE FROM graph_edges WHERE graph_id = @id;
            DELETE FROM graph_nodes WHERE graph_id = @id;
            DELETE FROM graph_item_metadata WHERE graph_id = @id;
            DELETE FROM graph_semantic_metadata WHERE graph_id = @id;
            DELETE FROM graphs WHERE id = @id;
            """;
        command.Parameters.AddWithValue("@id", graphId);

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task InsertGraphRowAsync(SqliteConnection connection, SqliteTransaction transaction,
        string graphId, GraphModel graph, int resolvedEdgeCount, DateTimeOffset storedAt,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            """
            INSERT INTO graphs (id, repository_name, repository_location, repository_provider, repository_revision,
                created_at, stored_at, node_count, edge_count, resolved_edge_count)
            VALUES (@id, @repository_name, @repository_location, @repository_provider, @repository_revision,
                @created_at, @stored_at, @node_count, @edge_count, @resolved_edge_count)
            """;
        command.Parameters.AddWithValue("@id", graphId);
        command.Parameters.AddWithValue("@repository_name", graph.Repository.Name);
        command.Parameters.AddWithValue("@repository_location", graph.Repository.Location);
        command.Parameters.AddWithValue("@repository_provider", graph.Repository.Provider);
        command.Parameters.AddWithValue("@repository_revision", ToDatabaseValue(graph.Repository.Revision));
        command.Parameters.AddWithValue("@created_at", FormatTimestamp(graph.CreatedAtUtc));
        command.Parameters.AddWithValue("@stored_at", FormatTimestamp(storedAt));
        command.Parameters.AddWithValue("@node_count", graph.Nodes.Count);
        command.Parameters.AddWithValue("@edge_count", graph.Edges.Count);
        command.Parameters.AddWithValue("@resolved_edge_count", resolvedEdgeCount);

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task InsertNodesAsync(SqliteConnection connection, SqliteTransaction transaction,
        string graphId, GraphModel graph, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            """
            INSERT INTO graph_nodes (graph_id, node_id, kind, label, file_path, line, ordinal)
            VALUES (@graph_id, @node_id, @kind, @label, @file_path, @line, @ordinal)
            """;
        var graphParameter = command.Parameters.Add("@graph_id", SqliteType.Text);
        var idParameter = command.Parameters.Add("@node_id", SqliteType.Text);
        var kindParameter = command.Parameters.Add("@kind", SqliteType.Text);
        var labelParameter = command.Parameters.Add("@label", SqliteType.Text);
        var filePathParameter = command.Parameters.Add("@file_path", SqliteType.Text);
        var lineParameter = command.Parameters.Add("@line", SqliteType.Integer);
        var ordinalParameter = command.Parameters.Add("@ordinal", SqliteType.Integer);
        graphParameter.Value = graphId;

        for (var ordinal = 0; ordinal < graph.Nodes.Count; ordinal++)
        {
            var node = graph.Nodes[ordinal];
            idParameter.Value = node.Id;
            kindParameter.Value = node.Kind;
            labelParameter.Value = node.Label;
            filePathParameter.Value = ToDatabaseValue(node.FilePath);
            lineParameter.Value = node.Line is int line ? line : DBNull.Value;
            ordinalParameter.Value = ordinal;
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task InsertEdgesAsync(SqliteConnection connection, SqliteTransaction transaction,
        string graphId, GraphModel graph, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            """
            INSERT INTO graph_edges (graph_id, source_id, target_id, target_name, kind, is_resolved, ordinal)
            VALUES (@graph_id, @source_id, @target_id, @target_name, @kind, @is_resolved, @ordinal)
            """;
        var graphParameter = command.Parameters.Add("@graph_id", SqliteType.Text);
        var sourceParameter = command.Parameters.Add("@source_id", SqliteType.Text);
        var targetIdParameter = command.Parameters.Add("@target_id", SqliteType.Text);
        var targetNameParameter = command.Parameters.Add("@target_name", SqliteType.Text);
        var kindParameter = command.Parameters.Add("@kind", SqliteType.Text);
        var isResolvedParameter = command.Parameters.Add("@is_resolved", SqliteType.Integer);
        var ordinalParameter = command.Parameters.Add("@ordinal", SqliteType.Integer);
        graphParameter.Value = graphId;

        for (var ordinal = 0; ordinal < graph.Edges.Count; ordinal++)
        {
            var edge = graph.Edges[ordinal];
            sourceParameter.Value = edge.SourceId;
            targetIdParameter.Value = ToDatabaseValue(edge.TargetId);
            targetNameParameter.Value = edge.TargetName;
            kindParameter.Value = edge.Kind;
            isResolvedParameter.Value = edge.IsResolved ? 1 : 0;
            ordinalParameter.Value = ordinal;
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task InsertMetadataAsync(SqliteConnection connection, SqliteTransaction transaction,
        string graphId, GraphModel graph, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "INSERT INTO graph_item_metadata (graph_id, item_type, ordinal, domain, metadata_json) VALUES (@graph, @type, @ordinal, @domain, @metadata)";
        command.Parameters.AddWithValue("@graph", graphId);
        var type = command.Parameters.Add("@type", SqliteType.Text);
        var ordinal = command.Parameters.Add("@ordinal", SqliteType.Integer);
        var domain = command.Parameters.Add("@domain", SqliteType.Text);
        var metadata = command.Parameters.Add("@metadata", SqliteType.Text);
        var items = graph.Nodes.Select((node, index) => (Type: "node", Index: index, node.Domain, node.MetadataJson))
            .Concat(graph.Edges.Select((edge, index) => (Type: "edge", Index: index, edge.Domain, edge.MetadataJson)));
        foreach (var item in items.Where(item => item.Domain is not null || item.MetadataJson is not null))
        {
            type.Value = item.Type;
            ordinal.Value = item.Index;
            domain.Value = ToDatabaseValue(item.Domain);
            metadata.Value = ToDatabaseValue(item.MetadataJson);
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
    }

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
