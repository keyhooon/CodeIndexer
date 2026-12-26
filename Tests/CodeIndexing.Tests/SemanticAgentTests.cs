using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using CodeGraph.Domain;
using CodeIndexer.Agent.Abstractions;
using CodeIndexer.Persistence.Abstractions;
using CodeIndexer.Semantic.Domain;
using CodeIndexer.Syntax.Domain;
using CodeIndexing.Agent;
using CodeIndexing.Tests.Support;
using CodeRepository.Abstractions;
using CodeRepository.FileSystem;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OllamaSharp;
using Xunit;

namespace CodeIndexing.Tests;

public sealed class SemanticAgentTests
{
    [Fact]
    public async Task AgentUsesFrameworkToolsAndProjectsValidatedAssertions()
    {
        using var workspace = new IndexingWorkspace();
        File.Delete(Path.Combine(workspace.RepositoryPath, "Broken.cs"));
        var location = new RepositoryLocation(workspace.RepositoryPath);
        var syntax = await workspace.FileSystemIndexer().IndexAsync(location);
        var source = syntax.EnumerateEntities().First();
        using var client = new TestChatClient(source.Id);
        var context = new TestContextSearch();
        var indexer = CreateIndexer(client, context: context);
        var semantic = await indexer.IndexAsync(location, syntax);
        Assert.True(client.SourceToolCalled);
        Assert.True(context.Called);
        Assert.True(context.LoadCompatibleCalled);
        Assert.False(string.IsNullOrWhiteSpace(semantic.SourceContentFingerprint));
        var entity = Assert.Single(semantic.EnumerateEntities());
        Assert.Equal(source.Id, entity.SourceEntityId);
        Assert.Equal("model-test", entity.Context.Provenance.Producer);
        Assert.NotNull(Assert.Single(entity.Context.Evidence).Span);
        var group = Assert.Single(semantic.Groups!);
        Assert.Single(semantic.GroupMembers!);
        var graph = CodeGraphProjector.ToGraph(syntax, semantic, semantic.SourceIndexId!);
        Assert.Contains(graph.Edges, edge => edge.Kind == "DESCRIBES_CODE" && edge.IsResolved);
        Assert.Contains(graph.Edges, edge => edge.Kind == "HAS_MEMBER" && edge.IsResolved && edge.SourceId.EndsWith(group.Id));
    }

    [Fact]
    public async Task AgentRejectsUnverifiedSourceReferences()
    {
        using var workspace = new IndexingWorkspace();
        File.Delete(Path.Combine(workspace.RepositoryPath, "Broken.cs"));
        var location = new RepositoryLocation(workspace.RepositoryPath);
        var syntax = await workspace.FileSystemIndexer().IndexAsync(location);
        using var client = new TestChatClient("invented-id");
        await Assert.ThrowsAsync<InvalidDataException>(() => CreateIndexer(client).IndexAsync(location, syntax));
    }

    [Fact]
    public async Task AgentAcceptsJsonWrappedInProseAndCodeFence()
    {
        using var workspace = new IndexingWorkspace();
        File.Delete(Path.Combine(workspace.RepositoryPath, "Broken.cs"));
        var location = new RepositoryLocation(workspace.RepositoryPath);
        var syntax = await workspace.FileSystemIndexer().IndexAsync(location);
        var source = syntax.EnumerateEntities().First();
        using var client = new TestChatClient(source.Id, wrapJson: true);
        var semantic = await CreateIndexer(client).IndexAsync(location, syntax);
        Assert.Single(semantic.EnumerateEntities());
    }

    [Fact]
    public async Task AgentRejectsSourceChangesDuringAnalysis()
    {
        using var workspace = new IndexingWorkspace();
        File.Delete(Path.Combine(workspace.RepositoryPath, "Broken.cs"));
        var location = new RepositoryLocation(workspace.RepositoryPath);
        var syntax = await workspace.FileSystemIndexer().IndexAsync(location);
        var sourcePath = Path.Combine(workspace.RepositoryPath, "Worker.cs");
        using var client = new TestChatClient(syntax.EnumerateEntities().First().Id,
            () => File.AppendAllText(sourcePath, "\n// changed"));
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => CreateIndexer(client).IndexAsync(location, syntax));
        Assert.Contains("changed during semantic indexing", exception.Message);
    }

    [Fact]
    public async Task AgentCanLinkEntitiesAcrossFiles()
    {
        using var workspace = new IndexingWorkspace();
        File.Delete(Path.Combine(workspace.RepositoryPath, "Broken.cs"));
        await File.WriteAllTextAsync(Path.Combine(workspace.RepositoryPath, "Second.cs"), "class Second { void Run() {} }");
        var location = new RepositoryLocation(workspace.RepositoryPath);
        var syntax = await workspace.FileSystemIndexer().IndexAsync(location);
        var files = syntax.Files.Where(file => file.Entities.Count > 0).ToArray();
        var firstId = files[0].Entities[0].Id;
        var secondId = files[1].Entities[0].Id;
        var previous = $"{files[0].RelativePath.Length}:{files[0].RelativePath}:one";
        using var client = new TestChatClient(firstId, secondSourceId: secondId, previousId: previous);
        var semantic = await CreateIndexer(client).IndexAsync(location, syntax);
        var graph = CodeGraphProjector.ToGraph(syntax, semantic, semantic.SourceIndexId!);
        Assert.Contains(semantic.Relationships, relation => relation.Kind == "uses" && relation.TargetId == previous);
        Assert.Contains(graph.Edges, edge => edge.Kind == "uses" && edge.IsResolved);
        Assert.Contains(semantic.GroupMembers!, member => member.MemberId == previous);
    }

    [OllamaAgentFact]
    public async Task OllamaAgentAnalyzesRepositorySource()
    {
        using var workspace = new IndexingWorkspace();
        File.Delete(Path.Combine(workspace.RepositoryPath, "Broken.cs"));
        var location = new RepositoryLocation(workspace.RepositoryPath);
        var syntax = await workspace.FileSystemIndexer().IndexAsync(location);
        var model = Environment.GetEnvironmentVariable("CODEINDEXER_TEST_OLLAMA_MODEL") is { Length: > 0 } configured
            ? configured
            : "qwen3.5:4b";
        using var client = new OllamaApiClient(new Uri("http://127.0.0.1:11434"), model);
        var indexer = CreateIndexer(client, model);
        var result = await indexer.IndexAsync(location, syntax);
        Assert.Equal(syntax.Repository, result.Repository);
        Assert.Equal(CodeGraphProjector.SourceFingerprint(syntax), result.SourceIndexFingerprint);
        Assert.NotEmpty(result.EnumerateEntities());
    }

    [Fact]
    public async Task AgentGraphNeighborsReadsPriorSemanticNodesAlongsideSyntax()
    {
        using var workspace = new IndexingWorkspace();
        File.Delete(Path.Combine(workspace.RepositoryPath, "Broken.cs"));
        var location = new RepositoryLocation(workspace.RepositoryPath);
        var syntax = await workspace.FileSystemIndexer().IndexAsync(location);
        var source = syntax.EnumerateEntities().First();
        var prior = PriorSemantic(syntax, source);
        using var client = new TestChatClient(source.Id);
        var context = new TestContextSearch(prior);
        await CreateIndexer(client, context: context).IndexAsync(location, syntax);
        Assert.True(context.LoadCompatibleCalled);
        Assert.NotNull(client.GraphNeighborsResult);
        Assert.Contains("semantic:prior-entity", client.GraphNeighborsResult);
        Assert.Contains("Prior responsibility", client.GraphNeighborsResult);
    }

    private static SemanticIndex PriorSemantic(CodeIndex syntax, CodeEntity source)
    {
        var context = new SemanticAssertionContext(new SemanticProvenance(SemanticProvenanceKind.Model, "prior"),
            [new SemanticEvidence("prior", source.Id, source.Span)]);
        var entity = new SemanticEntity("prior-entity", SemanticEntityKind.CodeElement, "Prior description", source.Id,
            [new SemanticProperty("responsibility", JsonValue.Create("Prior responsibility"), context)], context);
        return new SemanticIndex(syntax.Repository, CodeIndexKeys.ForIndex(syntax.Repository),
            [new SemanticFile(source.FilePath, [entity], [], [])], [], DateTimeOffset.UnixEpoch,
            CodeGraphProjector.SourceFingerprint(syntax), null, null, "content");
    }

    private static AgentSemanticCodeIndexer CreateIndexer(IChatClient client, string model = "model-test", ISemanticContextSearch? context = null) =>
        new(new FileSystemRepositoryProvider(Options.Create(new RepositoryOptions { ExcludedDirectories = [".git"] })),
            client, Options.Create(new SemanticAgentOptions { Model = model, TimeoutSecondsPerFile = 300 }),
            NullLogger<AgentSemanticCodeIndexer>.Instance, context);

    private sealed class TestContextSearch(SemanticIndex? prior = null) : ISemanticContextSearch
    {
        public bool Called { get; private set; }
        public bool LoadCompatibleCalled { get; private set; }
        public Task<string> SearchAsync(CodeIndex syntaxIndex, string sourceContentFingerprint,
            string query, CancellationToken cancellationToken)
        {
            Called = true;
            Assert.False(string.IsNullOrWhiteSpace(sourceContentFingerprint));
            return Task.FromResult("[]");
        }

        public Task<SemanticIndex?> LoadCompatibleAsync(CodeIndex syntaxIndex, string sourceContentFingerprint,
            CancellationToken cancellationToken)
        {
            LoadCompatibleCalled = true;
            Assert.False(string.IsNullOrWhiteSpace(sourceContentFingerprint));
            return Task.FromResult(prior);
        }
    }

    private sealed class TestChatClient(string sourceId, Action? afterRead = null, string? secondSourceId = null,
        string? previousId = null, bool wrapJson = false) : IChatClient
    {
        private int _calls;
        public bool SourceToolCalled { get; private set; }
        public string? GraphNeighborsResult { get; private set; }

        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            _calls++;
            if (_calls % 2 == 1)
            {
                Assert.Contains(options!.Tools!, tool => tool.Name == "read_source");
                Assert.Contains(options.Tools!, tool => tool.Name == "graph_neighbors");
                Assert.Contains(options.Tools!, tool => tool.Name == "search_semantics");
                var call = new FunctionCallContent("call-1", "read_source", new Dictionary<string, object?>
                {
                    ["startLine"] = 1, ["lineCount"] = 50
                });
                var currentId = _calls > 1 && secondSourceId is not null ? secondSourceId : sourceId;
                var graph = new FunctionCallContent("call-2", "graph_neighbors", new Dictionary<string, object?> { ["entityId"] = currentId });
                var search = new FunctionCallContent("call-3", "search_semantics", new Dictionary<string, object?> { ["query"] = "work" });
                var prior = new FunctionCallContent("call-4", "list_prior_semantics", new Dictionary<string, object?> { ["offset"] = 0 });
                return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, [call, graph, search, prior])));
            }
            SourceToolCalled = messages.SelectMany(message => message.Contents).OfType<FunctionResultContent>().Any();
            GraphNeighborsResult = messages.SelectMany(message => message.Contents).OfType<FunctionResultContent>()
                .FirstOrDefault(result => result.CallId == "call-2")?.Result?.ToString();
            afterRead?.Invoke();
            var result = JsonSerializer.Serialize(new
            {
                entities = new[] { new { id = "one", name = "Worker", sourceEntityId = _calls > 2 && secondSourceId is not null ? secondSourceId : sourceId, responsibility = "Run work", usage = "Invoke work" } },
                relationships = _calls > 2 && previousId is not null ? new[] { new { sourceId = "one", targetId = previousId, kind = "uses" } } : [],
                groups = new[] { new { id = "group", name = "Work", description = "Work flow", entityIds = _calls > 2 && previousId is not null ? new[] { "one", previousId } : new[] { "one" } } }
            });
            if (wrapJson)
                result = "Based on my analysis, here is the structured output:\n\n```json\n" + result + "\n```";
            return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, result)));
        }

        public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages,
            ChatOptions? options = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await Task.CompletedTask;
            throw new NotSupportedException();
#pragma warning disable CS0162
            yield break;
#pragma warning restore CS0162
        }

        public object? GetService(Type serviceType, object? serviceKey = null) => null;
        public void Dispose() { }
    }
}

public sealed class OllamaAgentFactAttribute : FactAttribute
{
    public OllamaAgentFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("CODEINDEXER_TEST_OLLAMA_AGENT") != "1")
            Skip = "Set CODEINDEXER_TEST_OLLAMA_AGENT=1 to run the local Ollama agent test.";
    }
}
