// Graph domain model for an edge of the projected code graph.

using CodeIndexer.Syntax.Domain;

namespace CodeGraph.Domain;

/// <summary>
/// Edge of the projected graph, one per <see cref="CodeRelationship"/>.
/// Edges whose target could not be resolved are kept, with <see cref="IsResolved"/> set to <see langword="false"/>,
/// so consumers can decide whether to drop, display or resolve them later.
/// </summary>
/// <param name="SourceId">Identity of the entity the relationship originates from.</param>
/// <param name="TargetId">Identity of the target entity when it could be resolved.</param>
/// <param name="TargetName">Target name exactly as reported by the analyzer.</param>
/// <param name="Kind">Relationship kind, serialized as text.</param>
/// <param name="IsResolved"><see langword="true"/> when <see cref="TargetId"/> could be resolved to a node.</param>
/// <param name="Domain">The source domain, if identified.</param>
/// <param name="MetadataJson">Serialized semantic assertion data, if available.</param>
public sealed record CodeGraphEdge(
    string SourceId,
    string? TargetId,
    string TargetName,
    string Kind,
    bool IsResolved,
    string? Domain = null,
    string? MetadataJson = null);
