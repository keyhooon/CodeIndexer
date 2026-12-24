using System.Text.Json.Nodes;
using CodeGraph.Domain;
using CodeIndexer.Persistence.Abstractions;
using CodeIndexer.Semantic.Domain;
using CodeIndexer.Syntax.Domain;

namespace CodeGraph.Tests.Support;

internal static class SemanticGraphFixture
{
    internal static SemanticIndex Create(CodeIndex index)
    {
        var source = index.EnumerateEntities().First();
        var context = new SemanticAssertionContext(new SemanticProvenance(SemanticProvenanceKind.Model, "test", "1"),
            [new SemanticEvidence("evidence", source.Id, source.Span)], 0.8);
        var described = new SemanticEntity(source.Id, SemanticEntityKind.CodeElement, "described", source.Id,
            [new SemanticProperty("purpose", JsonNode.Parse("{\"name\":\"validation\"}"), context)], context);
        var concept = new SemanticEntity("concept", SemanticEntityKind.Concept, "rule", "missing", [], context);
        var relationship = new SemanticRelationship(described.Id, "validates", concept.Name, concept.Id, context);
        var unresolved = new SemanticRelationship(concept.Id, "uses", "external", "missing", context);
        return new SemanticIndex(index.Repository, CodeIndexKeys.ForIndex(index.Repository),
            [new SemanticFile(source.FilePath, [described, concept], [relationship, unresolved], [])],
            [relationship, unresolved], DateTimeOffset.UnixEpoch, CodeGraphProjector.SourceFingerprint(index),
            [new SemanticGroup("payments", "Order payment", "Payment processing", context),
             new SemanticGroup("orders", "Orders", null, context)],
            [new SemanticGroupMember("payments", described.Id, SemanticGroupMemberDomain.Semantic, context),
             new SemanticGroupMember("payments", source.Id, SemanticGroupMemberDomain.Syntax, context),
             new SemanticGroupMember("orders", described.Id, SemanticGroupMemberDomain.Semantic, context),
             new SemanticGroupMember("payments", "unknown", SemanticGroupMemberDomain.Syntax, context)]);
    }
}
