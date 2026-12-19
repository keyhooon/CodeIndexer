// Host entry point.
// Binds each module's options, selects the repository provider and registers the indexing pipeline plus the
// optional stores of the core, repository, graph and vector modules. Provider selection is explicit so the
// composition stays visible in the host.

using CodeGraph.Persistence.Abstractions;
using CodeGraph.Persistence.Neo4j;
using CodeGraph.Persistence.Sqlite;
using CodeIndexer.Persistence.Abstractions;
using CodeIndexer.Persistence.Mongo;
using CodeIndexer.Persistence.Sqlite;
using CodeIndexer.Worker;
using CodeIndexing.Roslyn;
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
using Microsoft.Extensions.AI;
using OllamaSharp;
using CodeIndexer.Pipeline;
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

// Options are bound once so both the container and the selection logic below read the same values.
builder.Services.Configure<RepositoryOptions>(builder.Configuration.GetSection(RepositoryOptions.SectionName));
builder.Services.Configure<CodeVectorizeOptions>(builder.Configuration.GetSection(CodeVectorizeOptions.SectionName));
builder.Services.Configure<SemanticAgentOptions>(builder.Configuration.GetSection(SemanticAgentOptions.SectionName));
builder.Services.Configure<IndexPipelineOptions>(builder.Configuration.GetSection(IndexPipelineOptions.SectionName));
builder.Services.Configure<CodeIndexStoreOptions>(
    builder.Configuration.GetSection(CodeIndexStoreOptions.SectionName));
builder.Services.Configure<RepositoryStoreOptions>(
    builder.Configuration.GetSection(RepositoryStoreOptions.SectionName));
builder.Services.Configure<GraphStoreOptions>(builder.Configuration.GetSection(GraphStoreOptions.SectionName));
builder.Services.Configure<VectorStoreOptions>(builder.Configuration.GetSection(VectorStoreOptions.SectionName));

var repositoryOptions = builder.Configuration.GetSection(RepositoryOptions.SectionName).Get<RepositoryOptions>()
    ?? new RepositoryOptions();

// The provider is chosen from configuration instead of registering every implementation, which keeps
// IRepositoryProvider unambiguous and gives a clear error for unsupported names.
switch (repositoryOptions.Provider.ToLowerInvariant())
{
    case RepositoryProviders.Git:
        builder.Services.AddGitRepositoryProvider();
        break;
    case RepositoryProviders.FileSystem:
        builder.Services.AddFileSystemRepositoryProvider();
        break;
    default:
        throw new InvalidOperationException(
            $"Unsupported repository provider '{repositoryOptions.Provider}'. Supported values: " +
            $"'{RepositoryProviders.FileSystem}' and '{RepositoryProviders.Git}'.");
}

builder.Services.AddRoslynCodeIndexing();

var semanticAgentOptions = builder.Configuration.GetSection(SemanticAgentOptions.SectionName).Get<SemanticAgentOptions>()
    ?? new SemanticAgentOptions();
if (semanticAgentOptions.Enabled)
{
    builder.Services.AddSingleton<IChatClient>(_ => new OllamaApiClient(new Uri(semanticAgentOptions.Endpoint), semanticAgentOptions.Model));
    builder.Services.AddSingleton<ISemanticContextSearch, StoredSemanticContextSearch>();
    builder.Services.AddSingleton<ISemanticCodeIndexer, AgentSemanticCodeIndexer>();
    builder.Services.AddSingleton<ISemanticGroupRefiner, SemanticGroupRefiner>();
}

var vectorizeOptions = builder.Configuration.GetSection(CodeVectorizeOptions.SectionName).Get<CodeVectorizeOptions>()
    ?? new CodeVectorizeOptions();

// Vectorization stays out of the container unless it is enabled, because the Semantic vectorizer requires
// an embedding service that only a configured host can supply.
if (vectorizeOptions.Enabled)
{
    builder.Services.AddSingleton(new HttpClient { Timeout = TimeSpan.FromMinutes(5) });
    builder.Services.AddSingleton<ISemanticVectorizer, OllamaSemanticVectorizer>();
    builder.Services.AddSingleton<SemanticGraphSearch>();
}

// Each module owns its store and its own database. A store stays out of the container unless its own section
// enables it, so a run that only needs in-memory results never creates a database file or opens a connection.
var codeIndexStoreOptions = builder.Configuration.GetSection(CodeIndexStoreOptions.SectionName)
    .Get<CodeIndexStoreOptions>() ?? new CodeIndexStoreOptions();
if (codeIndexStoreOptions.Enabled)
{
    switch (codeIndexStoreOptions.Provider.ToLowerInvariant())
    {
        case CodeIndexStoreProviders.Mongo:
            builder.Services.AddMongoCodeIndexStore();
            builder.Services.AddMongoSemanticIndexStore();
            break;
        case CodeIndexStoreProviders.Sqlite:
            builder.Services.AddSqliteCodeIndexStore();
            builder.Services.AddSqliteSemanticIndexStore();
            break;
        default:
            throw new InvalidOperationException(
                $"Unsupported code index store provider '{codeIndexStoreOptions.Provider}'. Supported values: " +
                $"'{CodeIndexStoreProviders.Mongo}' and '{CodeIndexStoreProviders.Sqlite}'.");
    }
}

var repositoryStoreOptions = builder.Configuration.GetSection(RepositoryStoreOptions.SectionName)
    .Get<RepositoryStoreOptions>() ?? new RepositoryStoreOptions();
if (repositoryStoreOptions.Enabled)
{
    switch (repositoryStoreOptions.Provider.ToLowerInvariant())
    {
        case RepositoryStoreProviders.Sqlite:
            builder.Services.AddSqliteRepositoryStore();
            break;
        default:
            throw new InvalidOperationException(
                $"Unsupported repository store provider '{repositoryStoreOptions.Provider}'. Supported values: " +
                $"'{RepositoryStoreProviders.Sqlite}'.");
    }
}

var graphStoreOptions = builder.Configuration.GetSection(GraphStoreOptions.SectionName)
    .Get<GraphStoreOptions>() ?? new GraphStoreOptions();
if (graphStoreOptions.Enabled)
{
    switch (graphStoreOptions.Provider.ToLowerInvariant())
    {
        case GraphStoreProviders.Sqlite:
            builder.Services.AddSqliteGraphStore();
            break;
        case GraphStoreProviders.Neo4j:
            builder.Services.AddNeo4jGraphStore();
            break;
        default:
            throw new InvalidOperationException(
                $"Unsupported graph store provider '{graphStoreOptions.Provider}'. Supported values: " +
                $"'{GraphStoreProviders.Sqlite}' and '{GraphStoreProviders.Neo4j}'.");
    }
}

var vectorStoreOptions = builder.Configuration.GetSection(VectorStoreOptions.SectionName)
    .Get<VectorStoreOptions>() ?? new VectorStoreOptions();
if (vectorStoreOptions.Enabled)
{
    switch (vectorStoreOptions.Provider.ToLowerInvariant())
    {
        case VectorStoreProviders.Sqlite:
            builder.Services.AddSqliteVectorStore();
            break;
        case VectorStoreProviders.Qdrant:
            builder.Services.AddQdrantVectorStore();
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
builder.Services.AddHostedService<IndexWorker>();
await builder.Build().RunAsync();
