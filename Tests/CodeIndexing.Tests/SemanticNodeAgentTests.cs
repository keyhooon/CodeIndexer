using System.Runtime.CompilerServices;
using System.Text.Json;
using CodeGraph.Domain;
using CodeIndexer.Agent.Abstractions;
using CodeIndexer.Semantic.Domain;
using CodeIndexer.Syntax.Domain;
using CodeIndexing.Tests.Support;
using CodeRepository.Abstractions;
using CodeRepository.FileSystem;
using CodeVectorize.Semantic;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace CodeIndexing.Tests;

public sealed class SemanticNodeAgentTests
{
    [Fact]
    public async Task NodeAgentProducesEntitiesWithoutEdgesOrGroups()
    {
        using var workspace = new IndexingWorkspace();
        File.Delete(Path.Combine(workspace.RepositoryPath, "Broken.cs"));
        var location = new RepositoryLocation(workspace.RepositoryPath);
        var syntax = await workspace.FileSystemIndexer().IndexAsync(location);
        var source = syntax.EnumerateEntities().First();
        using var client = new NodeAgentChatClient(source.Id);
        var semantic = await CreateIndexer(client).IndexAsync(location, syntax);

        var entity = Assert.Single(semantic.EnumerateEntities());
        Assert.Equal(source.Id, entity.SourceEntityId);
        Assert.Equal("model-test", entity.Context.Provenance.Producer);
        Assert.Contains(entity.Properties, property => property.Name == "responsibility");
        Assert.Empty(semantic.Relationships);
        Assert.Null(semantic.Groups);
        Assert.Null(semantic.GroupMembers);
        Assert.False(string.IsNullOrWhiteSpace(semantic.SourceContentFingerprint));
        Assert.Equal(CodeGraphProjector.SourceFingerprint(syntax), semantic.SourceIndexFingerprint);
    }

    [Fact]
    public async Task NodeAgentRejectsUnverifiedSourceReferences()
    {
        using var workspace = new IndexingWorkspace();
        File.Delete(Path.Combine(workspace.RepositoryPath, "Broken.cs"));
        var location = new RepositoryLocation(workspace.RepositoryPath);
        var syntax = await workspace.FileSystemIndexer().IndexAsync(location);
        using var client = new NodeAgentChatClient("invented-id");

        await Assert.ThrowsAsync<InvalidDataException>(() => CreateIndexer(client).IndexAsync(location, syntax));
    }

    private static AgentSemanticNodeIndexer CreateIndexer(IChatClient client, string model = "model-test") =>
        new(new FileSystemRepositoryProvider(Options.Create(new RepositoryOptions { ExcludedDirectories = [".git"] })),
            client, Options.Create(new SemanticAgentOptions { Model = model, TimeoutSecondsPerFile = 300 }),
            NullLogger<AgentSemanticNodeIndexer>.Instance);

    private sealed class NodeAgentChatClient(string sourceId) : IChatClient
    {
        private int _calls;

        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            _calls++;
            if (_calls % 2 == 1)
            {
                Assert.Contains(options!.Tools!, tool => tool.Name == "read_source");
                Assert.Contains(options.Tools!, tool => tool.Name == "list_entities");
                Assert.Contains(options.Tools!, tool => tool.Name == "graph_neighbors");
                Assert.Contains(options.Tools!, tool => tool.Name == "search_semantics");
                var read = new FunctionCallContent("call-1", "read_source", new Dictionary<string, object?>
                {
                    ["startLine"] = 1, ["lineCount"] = 50
                });
                return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, [read])));
            }
            var result = JsonSerializer.Serialize(new
            {
                entities = new[]
                {
                    new
                    {
                        id = "one", name = "Worker", sourceEntityId = sourceId,
                        responsibility = "Run work", usage = "Invoke work"
                    }
                }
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
