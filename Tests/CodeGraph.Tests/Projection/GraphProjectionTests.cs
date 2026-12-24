using CodeGraph.Domain;
using CodeIndexing.Tests.Support;
using CodeRepository.Abstractions;
using Xunit;
using CodeGraph.Tests.Support;
using CodeIndexer.Persistence.Abstractions;
using CodeIndexer.Syntax.Domain;

namespace CodeGraph.Tests.Projection;

public sealed class GraphProjectionTests
{
    [Fact]
    public async Task SemanticLinksRequireMatchingSourceAndEntity()
    {
        using var workspace = new IndexingWorkspace();
        var index = await workspace.FileSystemIndexer().IndexAsync(new RepositoryLocation(workspace.RepositoryPath));
        var semantic = SemanticGraphFixture.Create(index);
        var indexId = CodeIndexKeys.ForIndex(index.Repository);
        Assert.Equal(CodeGraphProjector.SourceFingerprint(index),
            CodeGraphProjector.SourceFingerprint(index with { CreatedAtUtc = DateTimeOffset.UtcNow }));
        Assert.NotEqual(CodeGraphProjector.SourceFingerprint(index),
            CodeGraphProjector.SourceFingerprint(index with { Files = [] }));
        var graph = CodeGraphProjector.ToGraph(index, semantic, indexId);
        var source = index.EnumerateEntities().First();
        Assert.Contains(graph.Nodes, node => node.Id == "syntax:" + source.Id && node.Domain == "syntax");
        Assert.Contains(graph.Nodes, node => node.Id == "semantic:" + source.Id && node.Domain == "semantic" && node.MetadataJson!.Contains("evidence"));
        Assert.Contains(graph.Edges, edge => edge.SourceId == "semantic:" + source.Id && edge.TargetId == "syntax:" + source.Id && edge.IsResolved);
        Assert.Contains(graph.Edges, edge => edge.Kind == "uses" && !edge.IsResolved);
        Assert.Contains(graph.Nodes, node => node.Id == "semantic-group:payments" && node.Kind == "SemanticGroup" && node.MetadataJson!.Contains("Payment processing"));
        Assert.Contains(graph.Edges, edge => edge.SourceId == "semantic-group:payments" && edge.TargetId == "semantic:" + source.Id && edge.Kind == "HAS_MEMBER" && edge.IsResolved);
        Assert.Contains(graph.Edges, edge => edge.SourceId == "semantic-group:payments" && edge.TargetId == "syntax:" + source.Id && edge.IsResolved && edge.MetadataJson!.Contains("evidence"));
        Assert.Contains(graph.Edges, edge => edge.SourceId == "semantic-group:orders" && edge.TargetId == "semantic:" + source.Id && edge.IsResolved);
        Assert.Contains(graph.Edges, edge => edge.Kind == "HAS_MEMBER" && edge.TargetName == "unknown" && !edge.IsResolved);
        var mismatched = CodeGraphProjector.ToGraph(index, semantic with { SourceIndexId = "other" }, indexId);
        Assert.All(mismatched.Edges.Where(edge => edge.Kind == "DESCRIBES_CODE"), edge => Assert.False(edge.IsResolved));
        Assert.Contains(mismatched.Edges, edge => edge.SourceId == "semantic-group:payments" && edge.Kind == "HAS_MEMBER" && edge.TargetName == source.Id && !edge.IsResolved);
        Assert.Contains(mismatched.Edges, edge => edge.SourceId == "semantic-group:payments" && edge.TargetId == "semantic:" + source.Id && edge.IsResolved);
        var wrongRevision = CodeGraphProjector.ToGraph(index, semantic with { Repository = semantic.Repository with { Revision = "other" } }, indexId);
        Assert.All(wrongRevision.Edges.Where(edge => edge.Kind == "DESCRIBES_CODE"), edge => Assert.False(edge.IsResolved));
        var wrongContent = CodeGraphProjector.ToGraph(index, semantic with { SourceIndexFingerprint = "other" }, indexId);
        Assert.All(wrongContent.Edges.Where(edge => edge.Kind == "DESCRIBES_CODE"), edge => Assert.False(edge.IsResolved));
        var missingGroup = semantic with { Groups = [] };
        Assert.Throws<ArgumentException>(() => CodeGraphProjector.ToGraph(index, missingGroup, indexId));
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RepositoryIsIndexedAndProjectedIntoNodesAndEdges(bool useGit)
    {
        using var workspace = new IndexingWorkspace();
        var address = useGit ? await workspace.InitializeGitAsync() : workspace.RepositoryPath;
        var indexer = useGit ? workspace.GitIndexer() : workspace.FileSystemIndexer();
        var index = await indexer.IndexAsync(new RepositoryLocation(address, useGit ? "indexed-version" : null));

        var graph = CodeGraphProjector.ToGraph(index);

        Assert.Equal(index.Repository, graph.Repository);
        Assert.Equal(index.EnumerateEntities().Count(), graph.Nodes.Count);
        Assert.Equal(index.Relationships.Count, graph.Edges.Count);
        Assert.Contains(graph.Nodes, node => node.Kind == nameof(CodeEntityKind.Class) && node.Label.EndsWith("Worker"));
        Assert.Contains(graph.Edges, edge => edge.Kind == nameof(CodeRelationshipKind.Implements) && edge.TargetName == "IWorker" && edge.IsResolved);
        Assert.Contains(graph.Edges, edge => edge.Kind == nameof(CodeRelationshipKind.Calls) && edge.TargetName == "Helper" && edge.IsResolved);
    }

    [Fact]
    public async Task UnresolvedAndAmbiguousTargetsRemainUnresolved()
    {
        using var workspace = new IndexingWorkspace();
        await File.WriteAllTextAsync(Path.Combine(workspace.RepositoryPath, "Other.cs"),
            "class Other { void Helper() {} void Run() { Missing(); } }");
        var index = await workspace.FileSystemIndexer().IndexAsync(new RepositoryLocation(workspace.RepositoryPath));

        var graph = CodeGraphProjector.ToGraph(index);

        Assert.Contains(graph.Edges, edge => edge.Kind == "Calls" && edge.TargetName == "Helper" && !edge.IsResolved && edge.TargetId == null);
        Assert.Contains(graph.Edges, edge => edge.Kind == "Calls" && edge.TargetName == "Missing" && !edge.IsResolved && edge.TargetId == null);
    }
}
