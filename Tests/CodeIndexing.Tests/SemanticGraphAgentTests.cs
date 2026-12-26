using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using CodeGraph.Domain;
using CodeGraph.Semantic;
using CodeIndexer.Agent.Abstractions;
using CodeIndexer.Persistence.Abstractions;
using CodeIndexer.Semantic.Domain;
using CodeIndexer.Syntax.Domain;
using CodeIndexing.Tests.Support;
using CodeRepository.Abstractions;
using CodeRepository.FileSystem;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace CodeIndexing.Tests;

public sealed class SemanticGraphAgentTests
{
    [Fact]
    public async Task GraphAgentAddsRelationshipsGroupsAndMemberships()
    {
        using var workspace = new IndexingWorkspace();
        File.Delete(Path.Combine(workspace.RepositoryPath, "Broken.cs"));
        var location = new RepositoryLocation(workspace.RepositoryPath);
        var syntax = await workspace.FileSystemIndexer().IndexAsync(location);
        var semantic = SemanticWithEntities(syntax);
        using var client = new GraphAgentChatClient();
        var enriched = await CreateIndexer(client).IndexAsync(syntax, semantic);

        var relationship = Assert.Single(enriched.Relationships);
        Assert.Equal("IMPLEMENTS", relationship.Kind);
        Assert.Equal("concept", relationship.TargetId);
        var group = Assert.Single(enriched.Groups!);
        Assert.Equal("Work", group.Name);
        Assert.Equal(2, enriched.GroupMembers!.Count);
        var filePath = syntax.Files.First(file => file.Entities.Count > 0).RelativePath;
        Assert.Equal($"{filePath.Length}:{filePath}:group", group.Id);
        Assert.True(enriched.CreatedAtUtc > semantic.CreatedAtUtc);
    }

    [Fact]
    public async Task GraphAgentRejectsUnknownEntityReferences()
    {
        using var workspace = new IndexingWorkspace();
        File.Delete(Path.Combine(workspace.RepositoryPath, "Broken.cs"));
        var location = new RepositoryLocation(workspace.RepositoryPath);
        var syntax = await workspace.FileSystemIndexer().IndexAsync(location);
        var semantic = SemanticWithEntities(syntax);
        using var client = new GraphAgentChatClient(unknown: true);

        await Assert.ThrowsAsync<InvalidDataException>(() => CreateIndexer(client).IndexAsync(syntax, semantic));
    }

    [Fact]
    public async Task GraphAgentResolvesShortEntityAliases()
    {
        using var workspace = new IndexingWorkspace();
        File.Delete(Path.Combine(workspace.RepositoryPath, "Broken.cs"));
        var location = new RepositoryLocation(workspace.RepositoryPath);
        var syntax = await workspace.FileSystemIndexer().IndexAsync(location);
        var semantic = SemanticWithEntities(syntax);
        using var client = new GraphAgentChatClient(useAliases: true);

        var enriched = await CreateIndexer(client).IndexAsync(syntax, semantic);

        var relationship = Assert.Single(enriched.Relationships);
        Assert.Equal("prior-entity", relationship.SourceId);
        Assert.Equal("concept", relationship.TargetId);
        var group = Assert.Single(enriched.Groups!);
        Assert.Equal(2, enriched.GroupMembers!.Count(member => member.GroupId == group.Id));
    }

    [Fact]
    public async Task GraphAgentMergesExistingGroupsAndKeepsPriorRelationships()
    {
        using var workspace = new IndexingWorkspace();
        File.Delete(Path.Combine(workspace.RepositoryPath, "Broken.cs"));
        var location = new RepositoryLocation(workspace.RepositoryPath);
        var syntax = await workspace.FileSystemIndexer().IndexAsync(location);
        var semantic = SemanticWithEntities(syntax);
        var filePath = syntax.Files.First(file => file.Entities.Count > 0).RelativePath;
        var context = semantic.EnumerateEntities().First().Context;
        var groupId = $"{filePath.Length}:{filePath}:group";
        semantic = semantic with
        {
            Relationships = [new SemanticRelationship("prior-entity", "uses", "workflow", "concept", context)],
            Groups = [new SemanticGroup(groupId, "Work", "Existing", context)],
            GroupMembers = [new SemanticGroupMember(groupId, "prior-entity", SemanticGroupMemberDomain.Semantic, context)]
        };
        using var client = new GraphAgentChatClient();

        var enriched = await CreateIndexer(client).IndexAsync(syntax, semantic);

        Assert.Contains(enriched.Relationships, relationship => relationship.Kind == "USES");
        Assert.Contains(enriched.Relationships, relationship => relationship.Kind == "IMPLEMENTS");
        var group = Assert.Single(enriched.Groups!);
        Assert.Equal(groupId, group.Id);
        Assert.Equal(2, enriched.GroupMembers!.Count(member => member.GroupId == groupId));
    }

    [Fact]
    public async Task GraphAgentNormalizesAndDropsRelationshipKinds()
    {
        using var workspace = new IndexingWorkspace();
        File.Delete(Path.Combine(workspace.RepositoryPath, "Broken.cs"));
        var location = new RepositoryLocation(workspace.RepositoryPath);
        var syntax = await workspace.FileSystemIndexer().IndexAsync(location);
        var semantic = SemanticWithEntities(syntax);
        using var client = new GraphAgentChatClient(
            kinds: ["calls", "usesPolicy", "AUTHENTICATION_VALIDATION", "DESCRIBES_CODE", "WRAPES"]);

        var enriched = await CreateIndexer(client).IndexAsync(syntax, semantic);

        var kinds = enriched.Relationships.Select(relationship => relationship.Kind).OrderBy(kind => kind).ToArray();
        Assert.Equal(new[] { "ENCAPSULATES", "USES_POLICY", "VALIDATES" }, kinds);
    }

    [Fact]
    public async Task GraphAgentDropsSingletonGroups()
    {
        using var workspace = new IndexingWorkspace();
        File.Delete(Path.Combine(workspace.RepositoryPath, "Broken.cs"));
        var location = new RepositoryLocation(workspace.RepositoryPath);
        var syntax = await workspace.FileSystemIndexer().IndexAsync(location);
        var semantic = SemanticWithEntities(syntax);
        using var client = new GraphAgentChatClient(singletonGroup: true);

        var enriched = await CreateIndexer(client).IndexAsync(syntax, semantic);

        Assert.Empty(enriched.Groups!);
        Assert.Empty(enriched.GroupMembers!);
    }

    [Fact]
    public async Task GraphAgentExposesCrossFileNeighbors()
    {
        using var workspace = new IndexingWorkspace();
        File.Delete(Path.Combine(workspace.RepositoryPath, "Broken.cs"));
        File.WriteAllText(Path.Combine(workspace.RepositoryPath, "Caller.cs"), """
            namespace Sample;
            public class Caller
            {
                public void Invoke() { new Worker(); }
            }
            """);
        var location = new RepositoryLocation(workspace.RepositoryPath);
        var syntax = await workspace.FileSystemIndexer().IndexAsync(location);
        var semantic = SemanticWithEveryEntity(syntax);
        using var client = new CrossFileChatClient();

        var enriched = await CreateIndexer(client).IndexAsync(syntax, semantic);

        Assert.Contains(enriched.Relationships, relationship =>
            relationship.Kind == "USES" && relationship.SourceId.Contains("Caller.cs") &&
            relationship.TargetId is not null && relationship.TargetId.Contains("Worker.cs"));
    }

    private static SemanticIndex SemanticWithEntities(CodeIndex syntax)
    {
        var source = syntax.EnumerateEntities().First();
        var context = new SemanticAssertionContext(new SemanticProvenance(SemanticProvenanceKind.Model, "prior"),
            [new SemanticEvidence("prior", source.Id, source.Span)]);
        var described = new SemanticEntity("prior-entity", SemanticEntityKind.CodeElement, "Worker", source.Id,
            [new SemanticProperty("responsibility", JsonValue.Create("Run work"), context)], context);
        var concept = new SemanticEntity("concept", SemanticEntityKind.Concept, "workflow", null, [], context);
        return new SemanticIndex(syntax.Repository, CodeIndexKeys.ForIndex(syntax.Repository),
            [new SemanticFile(source.FilePath, [described, concept], [], [])], [], DateTimeOffset.UnixEpoch,
            CodeGraphProjector.SourceFingerprint(syntax), null, null, "content");
    }

    private static SemanticIndex SemanticWithEveryEntity(CodeIndex syntax)
    {
        var context = new SemanticAssertionContext(new SemanticProvenance(SemanticProvenanceKind.Model, "prior"), []);
        var files = syntax.Files
            .Where(file => file.Entities.Count > 0)
            .Select(file => new SemanticFile(file.RelativePath,
                file.Entities.Select(entity => new SemanticEntity(
                    $"{file.RelativePath.Length}:{file.RelativePath}:{entity.Id}",
                    SemanticEntityKind.CodeElement, entity.Name, entity.Id, [], context)).ToArray(),
                [], []))
            .ToArray();
        return new SemanticIndex(syntax.Repository, CodeIndexKeys.ForIndex(syntax.Repository),
            files, [], DateTimeOffset.UnixEpoch, CodeGraphProjector.SourceFingerprint(syntax), null, null, "content");
    }

    private static AgentSemanticGraphIndexer CreateIndexer(IChatClient client, string model = "model-test") =>
        new(new FileSystemRepositoryProvider(Options.Create(new RepositoryOptions { ExcludedDirectories = [".git"] })),
            client, Options.Create(new SemanticAgentOptions { Model = model, TimeoutSecondsPerFile = 300 }),
            NullLogger<AgentSemanticGraphIndexer>.Instance);

    private sealed class GraphAgentChatClient(bool unknown = false, bool useAliases = false,
        string[]? kinds = null, bool singletonGroup = false) : IChatClient
    {
        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            Assert.Contains(options!.Tools!, tool => tool.Name == "graph_neighbors");
            Assert.Contains(options.Tools!, tool => tool.Name == "search_semantics");
            var source = useAliases ? "e0" : "prior-entity";
            var target = useAliases ? "e1" : "concept";
            var relationships = (kinds ?? ["implements"]).Select(kind => new
            {
                sourceId = source, targetId = unknown ? "invented" : target, kind
            }).ToArray();
            var members = singletonGroup
                ? new[] { source }
                : unknown ? new[] { "invented" } : new[] { source, target };
            var result = JsonSerializer.Serialize(new
            {
                relationships,
                groups = new[]
                {
                    new
                    {
                        id = "group", name = "Work", description = "Work flow",
                        entityIds = members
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

    private sealed class CrossFileChatClient : IChatClient
    {
        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            var prompt = string.Concat(messages.Select(message => message.Text));
            var relationships = prompt.Contains("\"x0\"", StringComparison.Ordinal)
                ? new[] { new { sourceId = "e0", targetId = "x0", kind = "USES" } }
                : [];
            var result = JsonSerializer.Serialize(new { relationships, groups = Array.Empty<object>() });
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
