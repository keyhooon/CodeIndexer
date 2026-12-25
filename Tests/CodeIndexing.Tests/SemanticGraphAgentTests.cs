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
        Assert.Equal("implements", relationship.Kind);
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

    private static AgentSemanticGraphIndexer CreateIndexer(IChatClient client, string model = "model-test") =>
        new(new FileSystemRepositoryProvider(Options.Create(new RepositoryOptions { ExcludedDirectories = [".git"] })),
            client, Options.Create(new SemanticAgentOptions { Model = model, TimeoutSecondsPerFile = 300 }),
            NullLogger<AgentSemanticGraphIndexer>.Instance);

    private sealed class GraphAgentChatClient(bool unknown = false) : IChatClient
    {
        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            Assert.Contains(options!.Tools!, tool => tool.Name == "graph_neighbors");
            Assert.Contains(options.Tools!, tool => tool.Name == "search_semantics");
            var result = JsonSerializer.Serialize(new
            {
                relationships = new[]
                {
                    new { sourceId = "prior-entity", targetId = unknown ? "invented" : "concept", kind = "implements" }
                },
                groups = new[]
                {
                    new
                    {
                        id = "group", name = "Work", description = "Work flow",
                        entityIds = unknown ? new[] { "invented" } : new[] { "prior-entity", "concept" }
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
