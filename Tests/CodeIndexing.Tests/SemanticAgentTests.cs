using System.Runtime.CompilerServices;
using System.Text.Json;
using CodeGraph.Domain;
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
        var indexer = CreateIndexer(client);
        var semantic = await indexer.IndexAsync(location, syntax);
        Assert.True(client.SourceToolCalled);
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

    [OllamaAgentFact]
    public async Task OllamaAgentAnalyzesRepositorySource()
    {
        using var workspace = new IndexingWorkspace();
        File.Delete(Path.Combine(workspace.RepositoryPath, "Broken.cs"));
        var location = new RepositoryLocation(workspace.RepositoryPath);
        var syntax = await workspace.FileSystemIndexer().IndexAsync(location);
        using var client = new OllamaApiClient(new Uri("http://127.0.0.1:11434"), "qwen3.5:4b");
        var indexer = CreateIndexer(client, "qwen3.5:4b");
        var result = await indexer.IndexAsync(location, syntax);
        Assert.Equal(syntax.Repository, result.Repository);
        Assert.Equal(CodeGraphProjector.SourceFingerprint(syntax), result.SourceIndexFingerprint);
        Assert.NotEmpty(result.EnumerateEntities());
    }

    private static AgentSemanticCodeIndexer CreateIndexer(IChatClient client, string model = "model-test") =>
        new(new FileSystemRepositoryProvider(Options.Create(new RepositoryOptions { ExcludedDirectories = [".git"] })),
            client, Options.Create(new SemanticAgentOptions { Model = model, TimeoutSecondsPerFile = 300 }),
            NullLogger<AgentSemanticCodeIndexer>.Instance);

    private sealed class TestChatClient(string sourceId) : IChatClient
    {
        private int _calls;
        public bool SourceToolCalled { get; private set; }

        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            _calls++;
            if (_calls == 1)
            {
                Assert.Contains(options!.Tools!, tool => tool.Name == "read_source");
                Assert.Contains(options.Tools!, tool => tool.Name == "graph_neighbors");
                Assert.Contains(options.Tools!, tool => tool.Name == "search_semantics");
                var call = new FunctionCallContent("call-1", "read_source", new Dictionary<string, object?>
                {
                    ["startLine"] = 1, ["lineCount"] = 50
                });
                return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, [call])));
            }
            SourceToolCalled = messages.SelectMany(message => message.Contents).OfType<FunctionResultContent>().Any();
            var result = JsonSerializer.Serialize(new
            {
                entities = new[] { new { id = "one", name = "Worker", sourceEntityId = sourceId, responsibility = "Run work", usage = "Invoke work" } },
                relationships = Array.Empty<object>(),
                groups = new[] { new { id = "group", name = "Work", description = "Work flow", entityIds = new[] { "one" } } }
            });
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
