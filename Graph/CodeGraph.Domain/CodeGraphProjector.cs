// Projection of a code index into the graph domain model.

using CodeIndexer.Domain;

namespace CodeGraph.Domain;

/// <summary>
/// Projects an index into graph nodes and edges. Projection is pure domain logic: it reads the central code model
/// and produces the graph model without touching any storage.
/// </summary>
public static class CodeGraphProjector
{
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
