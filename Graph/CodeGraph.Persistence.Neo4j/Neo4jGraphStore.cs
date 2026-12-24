// Neo4j implementation of the graph module store.
// Stores each projected graph as entity nodes, typed relationships and one graph metadata node, all scoped by the
// graph id so several indexes can share one Neo4j database without their entity ids colliding.

using System.Globalization;
using System.Text;
using CodeGraph.Domain;
using CodeGraph.Persistence.Abstractions;
using CodeIndexer.Domain.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Neo4j.Driver;
using GraphModel = CodeGraph.Domain.CodeGraph;

namespace CodeGraph.Persistence.Neo4j;

/// <summary>
/// Stores projected graphs in Neo4j. Each graph is written in one transaction as a <c>:CodeGraph</c> metadata node,
/// one <c>:CodeEntity</c> node per entity labelled with its kind, one relationship per edge typed with its kind,
/// and one <c>:UnresolvedTarget</c> placeholder node per unresolved target name. Every node and relationship carries
/// the graph id, so a save replaces only the graph it belongs to and a load reconstructs the same model.
/// </summary>
public sealed class Neo4jGraphStore : IGraphStore, IAsyncDisposable
{
    private const string GraphLabel = "CodeGraph";
    private const string EntityLabel = "CodeEntity";
    private const string UnresolvedTargetLabel = "UnresolvedTarget";
    private const string DefaultRelationshipType = "RELATED_TO";

    /// <summary>
    /// Schema statements that create the constraints and indexes the store relies on. Every statement uses
    /// <c>IF NOT EXISTS</c>, so initialization is idempotent against an existing database.
    /// </summary>
    private static readonly string[] SchemaStatements =
    [
        "CREATE CONSTRAINT code_graph_id_unique IF NOT EXISTS FOR (g:CodeGraph) REQUIRE g.graphId IS UNIQUE",
        "CREATE CONSTRAINT code_entity_id_unique IF NOT EXISTS FOR (n:CodeEntity) REQUIRE (n.graphId, n.entityId) IS UNIQUE",
        "CREATE CONSTRAINT unresolved_target_name_unique IF NOT EXISTS FOR (n:UnresolvedTarget) REQUIRE (n.graphId, n.name) IS UNIQUE",
        "CREATE INDEX code_entity_label_index IF NOT EXISTS FOR (n:CodeEntity) ON (n.graphId, n.label)",
        "CREATE INDEX code_entity_kind_index IF NOT EXISTS FOR (n:CodeEntity) ON (n.graphId, n.kind)"
    ];

    private readonly SemaphoreSlim _initializationGate = new(1, 1);
    private readonly IDriver _driver;
    private readonly string _database;
    private readonly ILogger<Neo4jGraphStore> _logger;
    private volatile bool _initialized;

    /// <summary>
    /// Creates the store for the connection settings bound from <see cref="GraphStoreOptions"/>.
    /// </summary>
    /// <param name="options">Options holding the provider identifier, Bolt URI, credentials and database name.</param>
    /// <param name="logger">Logger for initialization progress and save summaries.</param>
    /// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the configured provider is not Neo4j or the
    /// connection settings are blank.</exception>
    public Neo4jGraphStore(IOptions<GraphStoreOptions> options, ILogger<Neo4jGraphStore> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        var settings = options.Value;
        if (!string.Equals(settings.Provider, GraphStoreProviders.Neo4j, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                $"Neo4jGraphStore cannot serve provider '{settings.Provider}'. Supported values: " +
                $"'{GraphStoreProviders.Neo4j}'.");
        if (string.IsNullOrWhiteSpace(settings.ConnectionString))
            throw new InvalidOperationException("The Neo4j connection string must not be blank.");
        if (string.IsNullOrWhiteSpace(settings.Database))
            throw new InvalidOperationException("The Neo4j database name must not be blank.");

        _database = settings.Database;

        // The driver connects lazily, so constructing it does not require a reachable server and a host that
        // disables persistence never opens a connection.
        _driver = GraphDatabase.Driver(settings.ConnectionString,
            AuthTokens.Basic(settings.Username, settings.Password));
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
        cancellationToken.ThrowIfCancellationRequested();
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);

        var storedAt = DateTimeOffset.UtcNow;
        var resolvedEdgeCount = graph.Edges.Count(IsResolved);

        await using var session = _driver.AsyncSession(config => config.WithDatabase(_database));
        await session.ExecuteWriteAsync(async transaction =>
        {
            // Remove the previous snapshot of this graph. DETACH DELETE removes the nodes, their relationships and
            // the metadata node together, so a save never leaves stale entities behind.
            await transaction.RunAsync("MATCH (n {graphId: $graphId}) DETACH DELETE n", new { graphId })
                .ConfigureAwait(false);

            await transaction.RunAsync(CreateGraphNodeCypher, new Dictionary<string, object>
            {
                ["graphId"] = graphId,
                ["repositoryName"] = graph.Repository.Name,
                ["repositoryLocation"] = graph.Repository.Location,
                ["repositoryProvider"] = graph.Repository.Provider,
                ["repositoryRevision"] = graph.Repository.Revision is null ? null! : graph.Repository.Revision,
                ["createdAtUtc"] = FormatTimestamp(graph.CreatedAtUtc),
                ["semanticCreatedAtUtc"] = graph.SemanticCreatedAtUtc is { } semanticCreatedAt ? FormatTimestamp(semanticCreatedAt) : null!,
                ["storedAtUtc"] = FormatTimestamp(storedAt),
                ["nodeCount"] = graph.Nodes.Count,
                ["edgeCount"] = graph.Edges.Count,
                ["resolvedEdgeCount"] = resolvedEdgeCount
            }).ConfigureAwait(false);

            await CreateNodesAsync(transaction, graphId, graph).ConfigureAwait(false);
            await CreateUnresolvedTargetsAsync(transaction, graphId, graph).ConfigureAwait(false);
            await CreateEdgesAsync(transaction, graphId, graph).ConfigureAwait(false);
        }).ConfigureAwait(false);

        _logger.LogDebug("Stored graph {GraphId} with {NodeCount} nodes and {EdgeCount} edges",
            graphId, graph.Nodes.Count, graph.Edges.Count);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentException">Thrown when <paramref name="graphId"/> is blank.</exception>
    public async Task<StoredGraph?> LoadGraphAsync(string graphId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(graphId);
        cancellationToken.ThrowIfCancellationRequested();
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);

        await using var session = _driver.AsyncSession(config => config.WithDatabase(_database));
        return await session.ExecuteReadAsync(async transaction =>
        {
            var headerCursor = await transaction.RunAsync(ReadGraphNodeCypher, new { graphId })
                .ConfigureAwait(false);
            var headerRecords = await headerCursor.ToListAsync(cancellationToken).ConfigureAwait(false);
            if (headerRecords.Count == 0)
                return null;

            var header = headerRecords[0];

            var nodeCursor = await transaction.RunAsync(ReadNodesCypher, new { graphId }).ConfigureAwait(false);
            var nodeRecords = await nodeCursor.ToListAsync(cancellationToken).ConfigureAwait(false);
            var nodes = nodeRecords
                .Select(record => new CodeGraphNode(
                    record.Get<string>("id"),
                    record.Get<string>("kind"),
                    record.Get<string>("label"),
                    record.Get<string?>("filePath"),
                    record.Get<int?>("line"), record.Get<string?>("domain"), record.Get<string?>("metadataJson")))
                .ToArray();

            var edgeCursor = await transaction.RunAsync(ReadEdgesCypher, new { graphId }).ConfigureAwait(false);
            var edgeRecords = await edgeCursor.ToListAsync(cancellationToken).ConfigureAwait(false);
            var edges = edgeRecords
                .Select(record => new CodeGraphEdge(
                    record.Get<string>("sourceId"),
                    record.Get<string?>("targetId"),
                    record.Get<string>("targetName"),
                    record.Get<string>("kind"),
                    record.Get<bool>("isResolved"), record.Get<string?>("domain"), record.Get<string?>("metadataJson")))
                .ToArray();

            var repository = new RepositoryDescriptor(
                header.Get<string>("repositoryName"),
                header.Get<string>("repositoryLocation"),
                header.Get<string>("repositoryProvider"),
                header.Get<string?>("repositoryRevision"));
            var createdAt = ParseTimestamp(header.Get<string>("createdAtUtc"));
            var storedAt = ParseTimestamp(header.Get<string>("storedAtUtc"));
            var semanticCreatedAtText = header.Get<string?>("semanticCreatedAtUtc");
            var semanticCreatedAt = semanticCreatedAtText is null ? (DateTimeOffset?)null : ParseTimestamp(semanticCreatedAtText);

            return new StoredGraph(graphId, new GraphModel(repository, nodes, edges, createdAt, semanticCreatedAt), storedAt);
        }).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<StoredGraphSummary>> ListGraphsAsync(
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);

        await using var session = _driver.AsyncSession(config => config.WithDatabase(_database));
        return await session.ExecuteReadAsync(async transaction =>
        {
            var cursor = await transaction.RunAsync(ListGraphsCypher).ConfigureAwait(false);
            var records = await cursor.ToListAsync(cancellationToken).ConfigureAwait(false);
            return records
                .Select(record => new StoredGraphSummary(
                    record.Get<string>("id"),
                    ParseTimestamp(record.Get<string>("storedAtUtc")),
                    record.Get<int>("nodeCount"),
                    record.Get<int>("edgeCount"),
                    record.Get<int>("resolvedEdgeCount")))
                .ToArray();
        }).ConfigureAwait(false);
    }

    /// <summary>
    /// Releases the Neo4j driver and the initialization gate.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        await _driver.DisposeAsync().ConfigureAwait(false);
        _initializationGate.Dispose();
    }

    /// <summary>
    /// Creates the constraints and indexes once per process and reports progress. The gate keeps concurrent first
    /// callers from racing each other, while the flag makes later calls free.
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

            cancellationToken.ThrowIfCancellationRequested();
            await using var session = _driver.AsyncSession(config => config.WithDatabase(_database));
            await session.ExecuteWriteAsync(async transaction =>
            {
                foreach (var statement in SchemaStatements)
                    await transaction.RunAsync(statement).ConfigureAwait(false);
            }).ConfigureAwait(false);

            _initialized = true;
            _logger.LogInformation("Neo4j graph store initialized in database {Database}", _database);
        }
        finally
        {
            _initializationGate.Release();
        }
    }

    /// <summary>
    /// Creates one node per entity, grouped by kind so each node carries its kind as a label in addition to the
    /// shared <c>:CodeEntity</c> label. Labels cannot be parameters in Cypher, so kinds are sanitized first.
    /// </summary>
    private static async Task CreateNodesAsync(IAsyncQueryRunner transaction, string graphId, GraphModel graph)
    {
        var groups = graph.Nodes
            .Select((node, ordinal) => (Node: node, Ordinal: ordinal))
            .GroupBy(item => SanitizeIdentifier(item.Node.Kind, EntityLabel), StringComparer.Ordinal);

        foreach (var group in groups)
        {
            var rows = group
                .Select(item => new Dictionary<string, object>
                {
                    ["entityId"] = item.Node.Id,
                    ["kind"] = item.Node.Kind,
                    ["label"] = item.Node.Label,
                    ["filePath"] = item.Node.FilePath is null ? null! : item.Node.FilePath,
                    ["line"] = item.Node.Line is int line ? line : null!,
                    ["domain"] = item.Node.Domain!,
                    ["metadataJson"] = item.Node.MetadataJson!,
                    ["ordinal"] = item.Ordinal
                })
                .ToList();

            var labels = string.Equals(group.Key, EntityLabel, StringComparison.Ordinal)
                ? EntityLabel
                : $"{EntityLabel}:{group.Key}";
            var cypher =
                $"UNWIND $nodes AS node CREATE (n:{labels} {{graphId: $graphId, entityId: node.entityId, " +
                "kind: node.kind, label: node.label, filePath: node.filePath, line: node.line, domain: node.domain, metadataJson: node.metadataJson, ordinal: node.ordinal})";

            await transaction.RunAsync(cypher, new Dictionary<string, object>
            {
                ["graphId"] = graphId,
                ["nodes"] = rows
            }).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Creates one placeholder node per distinct unresolved target name. Neo4j relationships need two endpoints, so
    /// unresolved edges point at these placeholders; a load turns them back into edges with no target id.
    /// </summary>
    private static async Task CreateUnresolvedTargetsAsync(IAsyncQueryRunner transaction, string graphId,
        GraphModel graph)
    {
        var targets = graph.Edges
            .Where(edge => !IsResolved(edge))
            .Select(edge => edge.TargetName)
            .Distinct(StringComparer.Ordinal)
            .Select(name => new Dictionary<string, object> { ["name"] = name })
            .ToList();
        if (targets.Count == 0)
            return;

        await transaction.RunAsync(
            $"UNWIND $targets AS target MERGE (t:{UnresolvedTargetLabel} {{graphId: $graphId, name: target.name}})",
            new Dictionary<string, object>
            {
                ["graphId"] = graphId,
                ["targets"] = targets
            }).ConfigureAwait(false);
    }

    /// <summary>
    /// Creates one relationship per edge, grouped by kind so each relationship carries its kind as the relationship
    /// type. Resolved edges point at the target entity node; unresolved edges point at the placeholder node.
    /// </summary>
    private static async Task CreateEdgesAsync(IAsyncQueryRunner transaction, string graphId, GraphModel graph)
    {
        var indexedEdges = graph.Edges.Select((edge, ordinal) => (Edge: edge, Ordinal: ordinal)).ToArray();

        foreach (var group in indexedEdges.Where(item => IsResolved(item.Edge))
                     .GroupBy(item => SanitizeRelationshipType(item.Edge.Kind), StringComparer.Ordinal))
        {
            var rows = group
                .Select(item => new Dictionary<string, object>
                {
                    ["sourceId"] = item.Edge.SourceId,
                    ["targetId"] = item.Edge.TargetId!,
                    ["targetName"] = item.Edge.TargetName,
                    ["kind"] = item.Edge.Kind,
                    ["domain"] = item.Edge.Domain!,
                    ["metadataJson"] = item.Edge.MetadataJson!,
                    ["ordinal"] = item.Ordinal
                })
                .ToList();

            var cypher =
                $"UNWIND $edges AS edge MATCH (s:{EntityLabel} {{graphId: $graphId, entityId: edge.sourceId}}) " +
                $"MATCH (t:{EntityLabel} {{graphId: $graphId, entityId: edge.targetId}}) " +
                $"CREATE (s)-[r:{group.Key} {{graphId: $graphId, targetName: edge.targetName, kind: edge.kind, " +
                "isResolved: true, domain: edge.domain, metadataJson: edge.metadataJson, ordinal: edge.ordinal}]->(t)";

            await transaction.RunAsync(cypher, new Dictionary<string, object>
            {
                ["graphId"] = graphId,
                ["edges"] = rows
            }).ConfigureAwait(false);
        }

        foreach (var group in indexedEdges.Where(item => !IsResolved(item.Edge))
                     .GroupBy(item => SanitizeRelationshipType(item.Edge.Kind), StringComparer.Ordinal))
        {
            var rows = group
                .Select(item => new Dictionary<string, object>
                {
                    ["sourceId"] = item.Edge.SourceId,
                    ["targetName"] = item.Edge.TargetName,
                    ["kind"] = item.Edge.Kind,
                    ["domain"] = item.Edge.Domain!,
                    ["metadataJson"] = item.Edge.MetadataJson!,
                    ["ordinal"] = item.Ordinal
                })
                .ToList();

            var cypher =
                $"UNWIND $edges AS edge MATCH (s:{EntityLabel} {{graphId: $graphId, entityId: edge.sourceId}}) " +
                $"MATCH (t:{UnresolvedTargetLabel} {{graphId: $graphId, name: edge.targetName}}) " +
                $"CREATE (s)-[r:{group.Key} {{graphId: $graphId, targetName: edge.targetName, kind: edge.kind, " +
                "isResolved: false, domain: edge.domain, metadataJson: edge.metadataJson, ordinal: edge.ordinal}]->(t)";

            await transaction.RunAsync(cypher, new Dictionary<string, object>
            {
                ["graphId"] = graphId,
                ["edges"] = rows
            }).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// An edge is resolved only when both the flag and the target id are present; anything else is stored as an
    /// unresolved edge so a load returns the same model.
    /// </summary>
    private static bool IsResolved(CodeGraphEdge edge) => edge.IsResolved && edge.TargetId is not null;

    /// <summary>
    /// Turns a kind into a Neo4j label or relationship type. Labels and types cannot be parameters, so characters
    /// outside letters, digits and underscore are replaced and the result is validated as an identifier.
    /// </summary>
    private static string SanitizeIdentifier(string value, string fallback)
    {
        if (string.IsNullOrWhiteSpace(value))
            return fallback;

        var builder = new StringBuilder(value.Length);
        foreach (var character in value)
            builder.Append(char.IsLetterOrDigit(character) || character == '_' ? character : '_');

        if (builder.Length == 0)
            return fallback;
        if (!char.IsLetter(builder[0]) && builder[0] != '_')
            builder.Insert(0, '_');

        return builder.ToString();
    }

    private static string SanitizeRelationshipType(string kind) =>
        SanitizeIdentifier(kind, DefaultRelationshipType).ToUpperInvariant();

    /// <summary>
    /// Formats a timestamp as round trippable ISO 8601 UTC text, which sorts lexicographically in Neo4j and does
    /// not depend on the machine culture.
    /// </summary>
    private static string FormatTimestamp(DateTimeOffset value) =>
        value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    private static DateTimeOffset ParseTimestamp(string value) =>
        DateTimeOffset.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);

    private const string CreateGraphNodeCypher =
        """
        CREATE (:CodeGraph {
            graphId: $graphId,
            repositoryName: $repositoryName,
            repositoryLocation: $repositoryLocation,
            repositoryProvider: $repositoryProvider,
            repositoryRevision: $repositoryRevision,
            createdAtUtc: $createdAtUtc,
            semanticCreatedAtUtc: $semanticCreatedAtUtc,
            storedAtUtc: $storedAtUtc,
            nodeCount: $nodeCount,
            edgeCount: $edgeCount,
            resolvedEdgeCount: $resolvedEdgeCount
        })
        """;

    private const string ReadGraphNodeCypher =
        """
        MATCH (g:CodeGraph {graphId: $graphId})
        RETURN g.repositoryName AS repositoryName,
               g.repositoryLocation AS repositoryLocation,
               g.repositoryProvider AS repositoryProvider,
               g.repositoryRevision AS repositoryRevision,
               g.createdAtUtc AS createdAtUtc,
               g.semanticCreatedAtUtc AS semanticCreatedAtUtc,
               g.storedAtUtc AS storedAtUtc
        """;

    private const string ReadNodesCypher =
        """
        MATCH (n:CodeEntity {graphId: $graphId})
        RETURN n.entityId AS id, n.kind AS kind, n.label AS label, n.filePath AS filePath, n.line AS line,
               n.domain AS domain, n.metadataJson AS metadataJson
        ORDER BY n.ordinal
        """;

    private const string ReadEdgesCypher =
        """
        MATCH (s:CodeEntity {graphId: $graphId})-[r {graphId: $graphId}]->(t)
        RETURN s.entityId AS sourceId,
               CASE WHEN t:UnresolvedTarget THEN null ELSE t.entityId END AS targetId,
               r.targetName AS targetName,
               r.kind AS kind,
               r.isResolved AS isResolved, r.domain AS domain, r.metadataJson AS metadataJson
        ORDER BY r.ordinal
        """;

    private const string ListGraphsCypher =
        """
        MATCH (g:CodeGraph)
        RETURN g.graphId AS id,
               g.storedAtUtc AS storedAtUtc,
               g.nodeCount AS nodeCount,
               g.edgeCount AS edgeCount,
               g.resolvedEdgeCount AS resolvedEdgeCount
        ORDER BY g.storedAtUtc DESC, g.graphId
        """;
}
