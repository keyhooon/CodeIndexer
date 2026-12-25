using CodeGraph.Domain;
using CodeGraph.Persistence.Abstractions;
using CodeIndexer.Agent.Abstractions;
using CodeIndexer.Persistence.Abstractions;
using CodeIndexer.Semantic.Domain;
using CodeIndexer.Syntax.Domain;
using CodeIndexing.Abstractions;
using CodeRepository.Abstractions;
using CodeRepository.Domain;
using CodeRepository.Persistence.Abstractions;
using CodeVectorize.Abstractions;
using CodeVectorize.Domain;
using CodeVectorize.Persistence.Abstractions;
using GraphModel = CodeGraph.Domain.CodeGraph;

namespace CodeIndexer.Blocks.Tests.Support;

internal sealed class FakeRepositoryProvider(RepositorySnapshot snapshot) : IRepositoryProvider
{
    public string Provider => "filesystem";

    public Task<IRepository> OpenAsync(RepositoryLocation location, CancellationToken cancellationToken = default) =>
        Task.FromResult<IRepository>(new FakeRepository(snapshot));
}

internal sealed class FakeRepository(RepositorySnapshot snapshot) : IRepository
{
    public RepositorySnapshot Snapshot { get; } = snapshot;

    public Task<string> ReadFileAsync(RepositoryFileEntry file, CancellationToken cancellationToken = default) =>
        Task.FromResult(string.Empty);
}

internal sealed class RecordingRepositoryStore : IRepositoryStore
{
    public List<RepositorySnapshot> Saved { get; } = [];

    public Task InitializeAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task<string> SaveSnapshotAsync(RepositorySnapshot snapshot, CancellationToken cancellationToken = default)
    {
        Saved.Add(snapshot);
        return Task.FromResult("snap-1");
    }

    public Task<StoredRepositorySnapshot?> LoadSnapshotAsync(string snapshotId,
        CancellationToken cancellationToken = default) => Task.FromResult<StoredRepositorySnapshot?>(null);

    public Task<IReadOnlyList<StoredRepositorySnapshotSummary>> ListSnapshotsAsync(string? repositoryName = null,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<StoredRepositorySnapshotSummary>>([]);
}

internal sealed class FakeCodeIndexer(CodeIndex index) : ICodeIndexer
{
    public int Calls { get; private set; }

    public Task<CodeIndex> IndexAsync(RepositoryLocation location, CancellationToken cancellationToken = default)
    {
        Calls++;
        return Task.FromResult(index);
    }
}

internal sealed class RecordingCodeIndexStore : ICodeIndexStore
{
    public List<CodeIndex> Saved { get; } = [];
    public StoredCodeIndex? Stored { get; set; }

    public Task InitializeAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task<string> SaveIndexAsync(CodeIndex index, CancellationToken cancellationToken = default)
    {
        Saved.Add(index);
        return Task.FromResult("index-1");
    }

    public Task<StoredCodeIndex?> LoadAsync(string indexId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Stored is not null && Stored.Id == indexId ? Stored : null);

    public Task<IReadOnlyList<StoredCodeIndexSummary>> ListAsync(string? repositoryName = null,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<StoredCodeIndexSummary>>([]);
}

internal sealed class FakeSemanticCodeIndexer(SemanticIndex semantic) : ISemanticCodeIndexer
{
    public Task<SemanticIndex> IndexAsync(RepositoryLocation location, CodeIndex syntaxIndex,
        CancellationToken cancellationToken = default) => Task.FromResult(semantic);
}

internal sealed class FakeSemanticNodeIndexer(SemanticIndex semantic) : ISemanticNodeIndexer
{
    public Task<SemanticIndex> IndexAsync(RepositoryLocation location, CodeIndex syntaxIndex,
        CancellationToken cancellationToken = default) => Task.FromResult(semantic);
}

internal sealed class FakeSemanticGraphIndexer(SemanticIndex semantic) : ISemanticGraphIndexer
{
    public Task<SemanticIndex> IndexAsync(CodeIndex syntaxIndex, SemanticIndex semanticIndex,
        CancellationToken cancellationToken = default) => Task.FromResult(semantic);
}

internal sealed class RecordingSemanticIndexStore : ISemanticIndexStore
{
    public List<SemanticIndex> Saved { get; } = [];

    public Task InitializeAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task<string> SaveIndexAsync(SemanticIndex index, CancellationToken cancellationToken = default)
    {
        Saved.Add(index);
        return Task.FromResult("semantic-index-1");
    }

    public Task<StoredSemanticIndex?> LoadAsync(string indexId, CancellationToken cancellationToken = default) =>
        Task.FromResult<StoredSemanticIndex?>(null);

    public Task<IReadOnlyList<StoredSemanticIndexSummary>> ListAsync(string? repositoryName = null,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<StoredSemanticIndexSummary>>([]);
}

internal sealed class RecordingGraphStore : IGraphStore
{
    public string? SavedGraphId { get; private set; }
    public GraphModel? SavedGraph { get; private set; }
    public StoredGraph? Stored { get; set; }

    public Task InitializeAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task SaveGraphAsync(string graphId, GraphModel graph, CancellationToken cancellationToken = default)
    {
        SavedGraphId = graphId;
        SavedGraph = graph;
        return Task.CompletedTask;
    }

    public Task<StoredGraph?> LoadGraphAsync(string graphId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Stored is not null && Stored.Id == graphId ? Stored : null);

    public Task<IReadOnlyList<StoredGraphSummary>> ListGraphsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<StoredGraphSummary>>([]);
}

internal sealed class FakeSemanticVectorizer(VectorizeResult result) : ISemanticVectorizer
{
    public Task<VectorizeResult> VectorizeAsync(SemanticIndex index, CancellationToken cancellationToken = default) =>
        Task.FromResult(result);

    public Task<IReadOnlyList<float>> EmbedQueryAsync(string query, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<float>>([]);
}

internal sealed class RecordingVectorStore : IVectorStore
{
    public string? SavedKey { get; private set; }
    public VectorizeResult? SavedResult { get; private set; }

    public Task InitializeAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task SaveVectorsAsync(string indexId, VectorizeResult result, CancellationToken cancellationToken = default)
    {
        SavedKey = indexId;
        SavedResult = result;
        return Task.CompletedTask;
    }

    public Task<StoredVectorSet?> LoadVectorsAsync(string indexId, CancellationToken cancellationToken = default) =>
        Task.FromResult<StoredVectorSet?>(null);

    public Task<IReadOnlyList<StoredVectorSetSummary>> ListVectorSetsAsync(
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<StoredVectorSetSummary>>([]);
}
