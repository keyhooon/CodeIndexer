// Host entry point.
// Binds each module's options, selects the repository provider and registers the indexing pipeline plus the
// optional stores of the core, repository, graph and vector modules. Provider selection is explicit so the
// composition stays visible in the host.

using CodeGraph.Persistence.Abstractions;
using CodeGraph.Persistence.Neo4j;
using CodeGraph.Persistence.Sqlite;
using CodeGraph.Semantic;
using CodeIndexer.Agent.Abstractions;
using CodeIndexer.Persistence.Abstractions;
using CodeIndexer.Persistence.Mongo;
using CodeIndexer.Persistence.Sqlite;
using CodeIndexer.Worker;
using CodeIndexing.Roslyn;
using CodeIndexing.Roslyn.Blocks;
using CodeIndexing.Abstractions;
using CodeIndexing.Agent;
using CodeRepository.Abstractions;
using CodeRepository.FileSystem;
using CodeRepository.Git;
using CodeRepository.Persistence.Abstractions;
using CodeRepository.Persistence.Sqlite;
using CodeVectorize.Abstractions;
using CodeVectorize.Persistence.Abstractions;
using CodeVectorize.Persistence.Qdrant;
using CodeVectorize.Persistence.Sqlite;
using CodeVectorize.Semantic;
using CodeIndexer.Pipeline;
using CodeIndexer.Blocks.Abstractions;
using CodeRepository.Blocks;
using CodeIndexing.Blocks;
using CodeGraph.Blocks;
using CodeVectorize.Blocks;
using OpenTelemetry.Exporter;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Serilog;

var builder = Host.CreateApplicationBuilder(args);
builder.Configuration.AddJsonFile(Path.Combine(AppContext.BaseDirectory, "appsettings.Local.json"), optional: true, reloadOnChange: true)
    .AddEnvironmentVariables()
    .AddCommandLine(args);

var seqEnabled = builder.Configuration.GetValue("Seq:Enabled", true);
var seqUrl = builder.Configuration["Seq:ServerUrl"] ?? "http://127.0.0.1:5341";
var seqApiKey = builder.Configuration["Seq:ApiKey"];
builder.Services.AddSerilog((_, configuration) =>
{
    configuration.MinimumLevel.Information().Enrich.FromLogContext().WriteTo.Console();
    if (seqEnabled)
        configuration.WriteTo.Seq(seqUrl, apiKey: string.IsNullOrWhiteSpace(seqApiKey) ? null : seqApiKey);
});
if (seqEnabled)
{
    var traceEndpoint = new Uri(new Uri(seqUrl.TrimEnd('/') + "/"), "ingest/otlp/v1/traces");
    builder.Services.AddOpenTelemetry()
        .ConfigureResource(resource => resource.AddService("CodeIndexer.Worker"))
        .WithTracing(tracing => tracing.AddSource(PipelineTelemetry.SourceName, SemanticAgentTelemetry.SourceName)
            .AddOtlpExporter(exporter =>
            {
                exporter.Endpoint = traceEndpoint;
                exporter.Protocol = OtlpExportProtocol.HttpProtobuf;
                if (!string.IsNullOrWhiteSpace(seqApiKey))
                    exporter.Headers = "X-Seq-ApiKey=" + seqApiKey;
            }));
}

// Each module's abstraction entry point binds its own shared options, so the container and the selection logic
// below read the same values. The host-specific pipeline options are bound directly.
builder.Services.Configure<IndexPipelineOptions>(builder.Configuration.GetSection(IndexPipelineOptions.SectionName));

var repositoryOptions = builder.Configuration.GetSection(RepositoryOptions.SectionName).Get<RepositoryOptions>()
    ?? new RepositoryOptions();

// The provider is chosen from configuration instead of registering every implementation, which keeps
// IRepositoryProvider unambiguous and gives a clear error for unsupported names.
var repositoryBuilder = builder.Services.AddRepository(builder.Configuration);
switch (repositoryOptions.Provider.ToLowerInvariant())
{
    case RepositoryProviders.Git:
        repositoryBuilder.AddGit(builder.Configuration);
        break;
    case RepositoryProviders.FileSystem:
        repositoryBuilder.AddFileSystem(builder.Configuration);
        break;
    default:
        throw new InvalidOperationException(
            $"Unsupported repository provider '{repositoryOptions.Provider}'. Supported values: " +
            $"'{RepositoryProviders.FileSystem}' and '{RepositoryProviders.Git}'.");
}

builder.Services.AddIndexing(builder.Configuration).AddRoslyn(builder.Configuration);

var semanticAgentOptions = builder.Configuration.GetSection(SemanticAgentOptions.SectionName).Get<SemanticAgentOptions>()
    ?? new SemanticAgentOptions();
var semanticIndexingBuilder = builder.Services.AddSemanticIndexing(builder.Configuration);
if (semanticAgentOptions.Enabled)
{
    semanticIndexingBuilder.AddAgent(builder.Configuration);
    builder.Services.AddSemanticNodes(builder.Configuration).AddAgent(builder.Configuration);
    builder.Services.AddSemanticEdges(builder.Configuration).AddAgent(builder.Configuration);
    builder.Services.AddSingleton<ISemanticContextSearch, StoredSemanticContextSearch>();
}

var vectorizeOptions = builder.Configuration.GetSection(CodeVectorizeOptions.SectionName).Get<CodeVectorizeOptions>()
    ?? new CodeVectorizeOptions();

// Vectorization stays out of the container unless it is enabled, because the Semantic vectorizer requires
// an embedding service that only a configured host can supply.
var semanticVectorizerBuilder = builder.Services.AddSemanticVectorizer(builder.Configuration);
if (vectorizeOptions.Enabled)
{
    semanticVectorizerBuilder.AddOllama(builder.Configuration);
    builder.Services.AddSingleton<SemanticGraphSearch>();
}

// Each module owns its store and its own database. A store stays out of the container unless its own section
// enables it, so a run that only needs in-memory results never creates a database file or opens a connection.
var codeIndexStoreOptions = builder.Configuration.GetSection(CodeIndexStoreOptions.SectionName)
    .Get<CodeIndexStoreOptions>() ?? new CodeIndexStoreOptions();
var codeIndexStoreBuilder = builder.Services.AddCodeIndexStore(builder.Configuration);
if (codeIndexStoreOptions.Enabled)
{
    switch (codeIndexStoreOptions.Provider.ToLowerInvariant())
    {
        case CodeIndexStoreProviders.Mongo:
            codeIndexStoreBuilder.AddMongo(builder.Configuration);
            break;
        case CodeIndexStoreProviders.Sqlite:
            codeIndexStoreBuilder.AddSqlite(builder.Configuration);
            break;
        default:
            throw new InvalidOperationException(
                $"Unsupported code index store provider '{codeIndexStoreOptions.Provider}'. Supported values: " +
                $"'{CodeIndexStoreProviders.Mongo}' and '{CodeIndexStoreProviders.Sqlite}'.");
    }
}

var repositoryStoreOptions = builder.Configuration.GetSection(RepositoryStoreOptions.SectionName)
    .Get<RepositoryStoreOptions>() ?? new RepositoryStoreOptions();
var repositoryStoreBuilder = builder.Services.AddRepositoryStore(builder.Configuration);
if (repositoryStoreOptions.Enabled)
{
    switch (repositoryStoreOptions.Provider.ToLowerInvariant())
    {
        case RepositoryStoreProviders.Sqlite:
            repositoryStoreBuilder.AddSqlite(builder.Configuration);
            break;
        default:
            throw new InvalidOperationException(
                $"Unsupported repository store provider '{repositoryStoreOptions.Provider}'. Supported values: " +
                $"'{RepositoryStoreProviders.Sqlite}'.");
    }
}

var graphStoreOptions = builder.Configuration.GetSection(GraphStoreOptions.SectionName)
    .Get<GraphStoreOptions>() ?? new GraphStoreOptions();
var graphStoreBuilder = builder.Services.AddGraph(builder.Configuration);
if (graphStoreOptions.Enabled)
{
    switch (graphStoreOptions.Provider.ToLowerInvariant())
    {
        case GraphStoreProviders.Sqlite:
            graphStoreBuilder.AddSqlite(builder.Configuration);
            break;
        case GraphStoreProviders.Neo4j:
            graphStoreBuilder.AddNeo4j(builder.Configuration);
            break;
        default:
            throw new InvalidOperationException(
                $"Unsupported graph store provider '{graphStoreOptions.Provider}'. Supported values: " +
                $"'{GraphStoreProviders.Sqlite}' and '{GraphStoreProviders.Neo4j}'.");
    }
}

var vectorStoreOptions = builder.Configuration.GetSection(VectorStoreOptions.SectionName)
    .Get<VectorStoreOptions>() ?? new VectorStoreOptions();
var vectorStoreBuilder = builder.Services.AddVectorize(builder.Configuration);
if (vectorStoreOptions.Enabled)
{
    switch (vectorStoreOptions.Provider.ToLowerInvariant())
    {
        case VectorStoreProviders.Sqlite:
            vectorStoreBuilder.AddSqlite(builder.Configuration);
            break;
        case VectorStoreProviders.Qdrant:
            vectorStoreBuilder.AddQdrant(builder.Configuration);
            break;
        default:
            throw new InvalidOperationException(
                $"Unsupported vector store provider '{vectorStoreOptions.Provider}'. Supported values: " +
                $"'{VectorStoreProviders.Sqlite}' and '{VectorStoreProviders.Qdrant}'.");
    }
}

if (builder.Configuration.GetValue<bool>("Dashboard:ControlEnabled"))
{
    builder.Services.AddSingleton<DashboardProgress>();
    builder.Services.AddHostedService<DashboardControlService>();
}

// The block layer is an optional higher layer over the modules. Each block facade is registered over the module
// services above; the vectorize block is only registered when the semantic vectorizer is enabled.
var blocksBuilder = builder.Services.AddBlocks(builder.Configuration)
    .AddRepository()
    .AddIndexing()
    .AddSyntaxGraph()
    .AddGraph();
if (semanticAgentOptions.Enabled)
    blocksBuilder.AddSemanticNodes().AddSemanticEdges();
if (vectorizeOptions.Enabled)
    blocksBuilder.AddVectorize();

var workerOptions = builder.Configuration.GetSection(WorkerOptions.SectionName).Get<WorkerOptions>()
    ?? new WorkerOptions();
if (string.Equals(workerOptions.Mode, WorkerOptions.BlocksMode, StringComparison.OrdinalIgnoreCase))
    builder.Services.AddHostedService<BlockIndexWorker>();
else
    builder.Services.AddHostedService<IndexWorker>();
await builder.Build().RunAsync();
