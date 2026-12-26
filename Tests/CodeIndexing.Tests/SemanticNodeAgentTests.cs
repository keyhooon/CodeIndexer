using System.Runtime.CompilerServices;
using System.Text.Json;
using CodeGraph.Domain;
using CodeIndexer.Agent.Abstractions;
using CodeIndexer.Persistence.Abstractions;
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

    [Fact]
    public async Task NodeAgentAcceptsBareEntitiesArray()
    {
        using var workspace = new IndexingWorkspace();
        File.Delete(Path.Combine(workspace.RepositoryPath, "Broken.cs"));
        var location = new RepositoryLocation(workspace.RepositoryPath);
        var syntax = await workspace.FileSystemIndexer().IndexAsync(location);
        var source = syntax.EnumerateEntities().First();
        using var client = new NodeAgentChatClient(source.Id, bareArray: true);

        var semantic = await CreateIndexer(client).IndexAsync(location, syntax);

        var entity = Assert.Single(semantic.EnumerateEntities());
        Assert.Equal(source.Id, entity.SourceEntityId);
        Assert.Contains(entity.Properties, property => property.Name == "responsibility");
    }

    [Fact]
    public async Task NodeAgentDisambiguatesDuplicateLocalIds()
    {
        using var workspace = new IndexingWorkspace();
        File.Delete(Path.Combine(workspace.RepositoryPath, "Broken.cs"));
        var location = new RepositoryLocation(workspace.RepositoryPath);
        var syntax = await workspace.FileSystemIndexer().IndexAsync(location);
        var sources = syntax.EnumerateEntities().Take(2).ToArray();
        Assert.Equal(2, sources.Length);
        using var client = new NodeAgentChatClient(sources[0].Id, duplicateLocalId: true,
            secondSourceId: sources[1].Id);

        var semantic = await CreateIndexer(client).IndexAsync(location, syntax);

        var entities = semantic.EnumerateEntities().ToArray();
        Assert.Equal(2, entities.Length);
        Assert.Equal(2, entities.Select(entity => entity.Id).Distinct().Count());
        Assert.Equal(sources[0].Id, entities[0].SourceEntityId);
        Assert.Equal(sources[1].Id, entities[1].SourceEntityId);
    }

    [Fact]
    public async Task NodeAgentCarriesPriorRelationshipsAndGroupsForward()
    {
        using var workspace = new IndexingWorkspace();
        File.Delete(Path.Combine(workspace.RepositoryPath, "Broken.cs"));
        var location = new RepositoryLocation(workspace.RepositoryPath);
        var syntax = await workspace.FileSystemIndexer().IndexAsync(location);
        var source = syntax.EnumerateEntities().First();
        var context = new SemanticAssertionContext(new SemanticProvenance(SemanticProvenanceKind.Model, "prior"),
            [new SemanticEvidence("prior", source.Id, source.Span)]);
        var priorEntity = new SemanticEntity("old-id", SemanticEntityKind.CodeElement, "Worker", source.Id, [], context);
        var relationship = new SemanticRelationship("old-id", "uses", "external", null, context);
        var group = new SemanticGroup("g", "Work", "Work flow", context);
        var member = new SemanticGroupMember("g", "old-id", SemanticGroupMemberDomain.Semantic, context);
        var prior = new SemanticIndex(syntax.Repository, CodeIndexKeys.ForIndex(syntax.Repository),
            [new SemanticFile(source.FilePath, [priorEntity], [], [])], [relationship], DateTimeOffset.UnixEpoch,
            CodeGraphProjector.SourceFingerprint(syntax), [group], [member], "content");
        using var client = new NodeAgentChatClient(source.Id);
        var indexer = new AgentSemanticNodeIndexer(
            new FileSystemRepositoryProvider(Options.Create(new RepositoryOptions { ExcludedDirectories = [".git"] })),
            client, Options.Create(new SemanticAgentOptions { Model = "model-test", TimeoutSecondsPerFile = 300 }),
            NullLogger<AgentSemanticNodeIndexer>.Instance, new FixedContextSearch(prior));

        var semantic = await indexer.IndexAsync(location, syntax);

        var entity = Assert.Single(semantic.EnumerateEntities());
        var carried = Assert.Single(semantic.Relationships);
        Assert.Equal(entity.Id, carried.SourceId);
        Assert.Null(carried.TargetId);
        Assert.Equal("external", carried.TargetName);
        var carriedGroup = Assert.Single(semantic.Groups!);
        Assert.Equal("g", carriedGroup.Id);
        var carriedMember = Assert.Single(semantic.GroupMembers!);
        Assert.Equal(entity.Id, carriedMember.MemberId);
    }

    private static AgentSemanticNodeIndexer CreateIndexer(IChatClient client, string model = "model-test") =>
        new(new FileSystemRepositoryProvider(Options.Create(new RepositoryOptions { ExcludedDirectories = [".git"] })),
            client, Options.Create(new SemanticAgentOptions { Model = model, TimeoutSecondsPerFile = 300 }),
            NullLogger<AgentSemanticNodeIndexer>.Instance);

    private sealed class FixedContextSearch(SemanticIndex prior) : ISemanticContextSearch
    {
        public Task<string> SearchAsync(CodeIndex syntaxIndex, string sourceContentFingerprint, string query,
            CancellationToken cancellationToken) => Task.FromResult("no matches");

        public Task<SemanticIndex?> LoadCompatibleAsync(CodeIndex syntaxIndex, string sourceContentFingerprint,
            CancellationToken cancellationToken) => Task.FromResult<SemanticIndex?>(prior);
    }

    private sealed class NodeAgentChatClient(string sourceId, bool bareArray = false,
        bool duplicateLocalId = false, string secondSourceId = "") : IChatClient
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
            var entities = duplicateLocalId
                ? new[]
                {
                    new
                    {
                        id = "dup", name = "Worker", sourceEntityId = sourceId,
                        responsibility = "Run work", usage = "Invoke work"
                    },
                    new
                    {
                        id = "dup", name = "Worker", sourceEntityId = secondSourceId,
                        responsibility = "Run work", usage = "Invoke work"
                    }
                }
                : new[]
                {
                    new
                    {
                        id = "one", name = "Worker", sourceEntityId = sourceId,
                        responsibility = "Run work", usage = "Invoke work"
                    }
                };
            var result = bareArray
                ? JsonSerializer.Serialize(entities)
                : JsonSerializer.Serialize(new { entities });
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
