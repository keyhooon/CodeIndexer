// Projection of a code index into the graph domain model.

using CodeIndexer.Semantic.Domain;
using System.Text.Json;
using System.Security.Cryptography;
using CodeIndexer.Syntax.Domain;

namespace CodeGraph.Domain;

/// <summary>
/// Projects an index into graph nodes and edges. Projection is pure domain logic: it reads the central code model
/// and produces the graph model without touching any storage.
/// </summary>
public static class CodeGraphProjector
{
    /// <summary>Projects syntax and semantic indexes into one graph using explicit source references.</summary>
    public static CodeGraph ToGraph(CodeIndex index, SemanticIndex semanticIndex, string sourceIndexId)
    {
        ArgumentNullException.ThrowIfNull(index);
        ArgumentNullException.ThrowIfNull(semanticIndex);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceIndexId);

        var syntax = ToGraph(index);
        var syntaxIds = syntax.Nodes.Select(node => node.Id).ToHashSet(StringComparer.Ordinal);
        var semanticEntities = semanticIndex.EnumerateEntities().ToArray();
        var semanticIds = semanticEntities.Select(entity => entity.Id).ToHashSet(StringComparer.Ordinal);
        var groups = semanticIndex.Groups ?? [];
        var groupIds = groups.Select(group => group.Id).ToHashSet(StringComparer.Ordinal);
        if (syntaxIds.Count != syntax.Nodes.Count || semanticIds.Count != semanticEntities.Length || groupIds.Count != groups.Count)
            throw new ArgumentException("Entity identifiers must be unique within each index.");

        var sameSource = MatchesSource(index, semanticIndex, sourceIndexId);
        var nodes = syntax.Nodes.Select(node => node with { Id = SyntaxId(node.Id), Domain = "syntax" }).ToList();
        foreach (var file in semanticIndex.Files)
        foreach (var entity in file.Entities)
        {
            var span = entity.Context.Evidence.Select(evidence => evidence.Span).FirstOrDefault(value => value is not null);
            nodes.Add(new CodeGraphNode(SemanticId(entity.Id), entity.Kind.ToString(), entity.Name,
                span?.FilePath ?? file.RelativePath, span?.StartLine, "semantic", JsonSerializer.Serialize(entity)));
        }
        nodes.AddRange(groups.Select(group => new CodeGraphNode(GroupId(group.Id), "SemanticGroup", group.Name,
            null, null, "semantic", JsonSerializer.Serialize(group))));

        if (syntax.Edges.Any(edge => !syntaxIds.Contains(edge.SourceId)))
            throw new ArgumentException("A syntax relationship references an unknown source entity.", nameof(index));
        var edges = syntax.Edges.Select(edge => edge with
        {
            SourceId = SyntaxId(edge.SourceId),
            TargetId = edge.TargetId is not null && syntaxIds.Contains(edge.TargetId) ? SyntaxId(edge.TargetId) : null,
            IsResolved = edge.TargetId is not null && syntaxIds.Contains(edge.TargetId),
            Domain = "syntax"
        }).ToList();
        foreach (var relationship in semanticIndex.Relationships)
        {
            if (!semanticIds.Contains(relationship.SourceId))
                throw new ArgumentException("A semantic relationship references an unknown source entity.", nameof(semanticIndex));
            var resolved = relationship.TargetId is not null && semanticIds.Contains(relationship.TargetId);
            edges.Add(new CodeGraphEdge(SemanticId(relationship.SourceId),
                resolved ? SemanticId(relationship.TargetId!) : null, relationship.TargetName,
                relationship.Kind, resolved, "semantic", JsonSerializer.Serialize(relationship)));
        }
        foreach (var entity in semanticEntities.Where(entity => entity.SourceEntityId is not null))
        {
            var resolved = sameSource && syntaxIds.Contains(entity.SourceEntityId!);
            edges.Add(new CodeGraphEdge(SemanticId(entity.Id), resolved ? SyntaxId(entity.SourceEntityId!) : null,
                entity.SourceEntityId!, "DESCRIBES_CODE", resolved, "link"));
        }
        foreach (var membership in semanticIndex.GroupMembers ?? [])
        {
            if (!groupIds.Contains(membership.GroupId))
                throw new ArgumentException("A group membership references an unknown group.", nameof(semanticIndex));
            var resolved = membership.MemberDomain switch
            {
                SemanticGroupMemberDomain.Semantic => semanticIds.Contains(membership.MemberId),
                SemanticGroupMemberDomain.Syntax => sameSource && syntaxIds.Contains(membership.MemberId),
                _ => throw new ArgumentException("A group membership has an unknown member domain.", nameof(semanticIndex))
            };
            var targetId = !resolved ? null : membership.MemberDomain == SemanticGroupMemberDomain.Syntax
                ? SyntaxId(membership.MemberId) : SemanticId(membership.MemberId);
            edges.Add(new CodeGraphEdge(GroupId(membership.GroupId), targetId, membership.MemberId,
                "HAS_MEMBER", resolved, "semantic", JsonSerializer.Serialize(membership)));
        }
        return new CodeGraph(index.Repository, nodes, edges, index.CreatedAtUtc, semanticIndex.CreatedAtUtc);
    }

    private static string SyntaxId(string id) => "syntax:" + id;
    private static string SemanticId(string id) => "semantic:" + id;
    private static string GroupId(string id) => "semantic-group:" + id;

    /// <summary>Computes a content fingerprint excluding the indexing timestamp.</summary>
    public static string SourceFingerprint(CodeIndex index)
    {
        ArgumentNullException.ThrowIfNull(index);
        var content = JsonSerializer.SerializeToUtf8Bytes(index with { CreatedAtUtc = DateTimeOffset.UnixEpoch });
        return Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant();
    }

    /// <summary>Checks whether semantic assertions identify the exact syntax index content.</summary>
    public static bool MatchesSource(CodeIndex index, SemanticIndex semanticIndex, string sourceIndexId) =>
        string.Equals(semanticIndex.SourceIndexId, sourceIndexId, StringComparison.Ordinal)
        && index.Repository == semanticIndex.Repository
        && string.Equals(semanticIndex.SourceIndexFingerprint, SourceFingerprint(index), StringComparison.Ordinal);

    /// <summary>
    /// Creates a graph from an index. Relationship targets are resolved by simple name only when exactly
    /// one entity in the index carries that name; ambiguous or unknown targets remain unresolved.
    /// </summary>
    /// <param name="index">Index to project.</param>
    /// <returns>The projected graph.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="index"/> is <see langword="null"/>.</exception>
    public static CodeGraph ToGraph(CodeIndex index)
    {
        ArgumentNullException.ThrowIfNull(index);

        var entities = index.EnumerateEntities().ToArray();
        var nodes = entities
            .Select(entity => new CodeGraphNode(entity.Id, entity.Kind.ToString(), entity.DisplayName, entity.FilePath,
                entity.Span.StartLine))
            .ToArray();

        var idsByName = entities
            .GroupBy(entity => entity.Name, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Select(entity => entity.Id).ToArray(),
                StringComparer.Ordinal);

        var edges = index.Relationships
            .Select(relationship =>
            {
                var targetId = relationship.TargetId;
                if (targetId is null && idsByName.TryGetValue(relationship.TargetName, out var candidates) &&
                    candidates.Length == 1)
                    targetId = candidates[0];

                return new CodeGraphEdge(relationship.SourceId, targetId, relationship.TargetName,
                    relationship.Kind.ToString(), targetId is not null);
            })
            .ToArray();

        return new CodeGraph(index.Repository, nodes, edges, index.CreatedAtUtc);
    }
}
