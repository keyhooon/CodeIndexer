using System.Runtime.CompilerServices;
using System.Text.Json;
using CodeGraph.Domain;
using CodeGraph.Tests.Support;
using CodeIndexer.Agent.Abstractions;
using CodeIndexer.Pipeline;
using CodeIndexing.Agent;
using CodeIndexing.Tests.Support;
using CodeRepository.Abstractions;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using OllamaSharp;
using Xunit;

namespace CodeGraph.Tests;

public sealed class PipelineTests
{
    [Fact]
    public async Task PipelineRunsStagesInOrderAndStopsOnError()
    {
        var steps = new List<string>();
        var pipeline = new PipelineEngine<int>()
            .Add("syntax", (value, _) => { steps.Add("syntax"); return Task.FromResult(value + 1); })
            .Add("graph", (value, _) => { steps.Add("graph"); return Task.FromResult(value + 1); })
            .Add("failure", (_, _) => throw new InvalidOperationException("failure"))
            .Add("unreachable", (value, _) => { steps.Add("unreachable"); return Task.FromResult(value); });
        await Assert.ThrowsAsync<InvalidOperationException>(() => pipeline.RunAsync(0));
        Assert.Equal(["syntax", "graph"], steps);
    }

    [Fact]
    public async Task AgentRefinementCreatesGroupsAndRelationsWithoutDuplicates()
    {
        using var workspace = new IndexingWorkspace();
        var syntax = await workspace.FileSystemIndexer().IndexAsync(new RepositoryLocation(workspace.RepositoryPath));
        var semantic = SemanticGraphFixture.Create(syntax);
        var ids = semantic.EnumerateEntities().Select(entity => entity.Id).ToArray();
        using var client = new RefinementClient(ids);
        var refiner = new SemanticGroupRefiner(client, Options.Create(new SemanticAgentOptions { Model = "test" }));
        var once = await refiner.RefineAsync(semantic, ids);
        var twice = await refiner.RefineAsync(once, ids);
        var group = Assert.Single(twice.Groups!, item => item.Id.StartsWith("similarity:"));
        Assert.Equal(2, twice.GroupMembers!.Count(item => item.GroupId == group.Id));
        Assert.Single(twice.Relationships, item => item.Kind == "coordinates");
        Assert.Contains(twice.EnumerateEntities().First().Properties, item => item.Name == "refinement");
        var graph = CodeGraphProjector.ToGraph(syntax, twice, twice.SourceIndexId!);
        Assert.Contains(graph.Edges, edge => edge.Kind == "coordinates" && edge.IsResolved);
        Assert.Equal(2, graph.Edges.Count(edge => edge.SourceId == "semantic-group:" + group.Id && edge.Kind == "HAS_MEMBER"));
    }

    [Fact]
    public async Task AgentRefinementRejectsInventedGroupMembers()
    {
        using var workspace = new IndexingWorkspace();
        var syntax = await workspace.FileSystemIndexer().IndexAsync(new RepositoryLocation(workspace.RepositoryPath));
        var semantic = SemanticGraphFixture.Create(syntax);
        var ids = semantic.EnumerateEntities().Select(entity => entity.Id).ToArray();
        using var client = new RefinementClient(ids, invalid: true);
        var refiner = new SemanticGroupRefiner(client, Options.Create(new SemanticAgentOptions { Model = "test" }));
        await Assert.ThrowsAsync<InvalidDataException>(() => refiner.RefineAsync(semantic, ids));
    }

    [OllamaRefinementFact]
    public async Task OllamaRefinesCandidateGroup()
    {
        using var workspace = new IndexingWorkspace();
        var syntax = await workspace.FileSystemIndexer().IndexAsync(new RepositoryLocation(workspace.RepositoryPath));
        var semantic = SemanticGraphFixture.Create(syntax);
        var ids = semantic.EnumerateEntities().Select(entity => entity.Id).ToArray();
        using var client = new OllamaApiClient(new Uri("http://127.0.0.1:11434"), "qwen3.5:4b");
        var refiner = new SemanticGroupRefiner(client, Options.Create(new SemanticAgentOptions { Model = "qwen3.5:4b" }));
        var result = await refiner.RefineAsync(semantic, ids);
        Assert.Equal(semantic.Repository, result.Repository);
        CodeGraphProjector.ToGraph(syntax, result, result.SourceIndexId!);
    }

    private sealed class RefinementClient(string[] ids, bool invalid = false) : IChatClient
    {
        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            var result = JsonSerializer.Serialize(new
            {
                group = new { name = "Coordination", description = "Related work", entityIds = new[] { ids[0], invalid ? "unknown" : ids[1] } },
                updates = new[] { new { entityId = ids[0], description = "Coordinates work" } },
                relationships = new[] { new { sourceId = ids[0], targetId = ids[1], kind = "coordinates" } }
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

public sealed class OllamaRefinementFactAttribute : FactAttribute
{
    public OllamaRefinementFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("CODEINDEXER_TEST_OLLAMA_AGENT") != "1")
            Skip = "Set CODEINDEXER_TEST_OLLAMA_AGENT=1 to run the local Ollama refinement test.";
    }
}
