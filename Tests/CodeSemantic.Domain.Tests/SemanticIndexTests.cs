using System.Text.Json;
using System.Text.Json.Nodes;
using CodeIndexer.Domain.Abstractions;
using CodeIndexer.Semantic.Domain;
using Xunit;

namespace CodeSemantic.Domain.Tests;

public sealed class SemanticIndexTests
{
    [Fact]
    public void SemanticAssertionsAndSourceEvidenceSurviveJsonRoundTrip()
    {
        var context = new SemanticAssertionContext(
            new SemanticProvenance(SemanticProvenanceKind.Model, "example-model", "1"),
            [new SemanticEvidence("The method checks its input.", "code-1", new CodeSpan("Service.cs", 2, 1, 4, 2))],
            0.8);
        var property = new SemanticProperty("responsibility", JsonNode.Parse("{\"description\":\"validates orders\",\"inputs\":[\"order\"]}"), context);
        var entity = new SemanticEntity("semantic-1", SemanticEntityKind.CodeElement, "Validate", "code-1", [property], context);
        var relationship = new SemanticRelationship("semantic-1", "validates", "Order", null, context);
        var file = new SemanticFile("Service.cs", [entity], [relationship], []);
        var index = new SemanticIndex(new RepositoryDescriptor("repo", "/repo", "git", "abc"),
            "index-1", [file], [relationship], DateTimeOffset.UnixEpoch);

        var restored = JsonSerializer.Deserialize<SemanticIndex>(JsonSerializer.Serialize(index));

        Assert.NotNull(restored);
        Assert.Equal("index-1", restored.SourceIndexId);
        var restoredEntity = Assert.Single(restored.EnumerateEntities());
        Assert.Equal("code-1", restoredEntity.SourceEntityId);
        var restoredProperty = Assert.Single(restoredEntity.Properties);
        Assert.Equal("validates orders", restoredProperty.Value!["description"]!.GetValue<string>());
        Assert.Equal("order", restoredProperty.Value["inputs"]![0]!.GetValue<string>());
        Assert.Equal(SemanticProvenanceKind.Model, restoredProperty.Context.Provenance.Kind);
        Assert.Equal(0.8, restoredProperty.Context.Confidence);
        Assert.Equal("Service.cs", Assert.Single(restoredProperty.Context.Evidence).Span!.FilePath);
        Assert.Null(Assert.Single(restored.Relationships).TargetId);
    }

    [Fact]
    public void EnumeratesEntitiesAndDiagnosticsInFileOrder()
    {
        var context = new SemanticAssertionContext(new SemanticProvenance(SemanticProvenanceKind.Manual, "reviewer"), []);
        var first = new SemanticEntity("first", SemanticEntityKind.Concept, "Order", null, [], context);
        var second = new SemanticEntity("second", SemanticEntityKind.BusinessRule, "Validate order", null, [], context);
        var diagnostic = new CodeDiagnostic("SEM001", "Warning", "Missing evidence", "b.cs", 1, 1);
        var index = new SemanticIndex(new RepositoryDescriptor("repo", "/repo", "filesystem", null), null,
            [new SemanticFile("a.cs", [first], [], []), new SemanticFile("b.cs", [second], [], [diagnostic])],
            [], DateTimeOffset.UnixEpoch);

        Assert.Equal(new[] { "first", "second" }, index.EnumerateEntities().Select(entity => entity.Id));
        Assert.Equal(diagnostic, Assert.Single(index.EnumerateDiagnostics()));
        Assert.Null(first.Context.Confidence);
    }
}
