// Domain model for a directed relationship between two code entities.

namespace CodeIndexer.Syntax.Domain;

/// <summary>
/// Directed relationship reported by an analyzer. <see cref="TargetId"/> is only set when the producer can
/// resolve the target without ambiguity; otherwise consumers resolve it by <see cref="TargetName"/>, for example
/// through a graph projection performed by a downstream module.
/// </summary>
/// <param name="SourceId">Identity of the entity the relationship originates from.</param>
/// <param name="Kind">Kind of the relationship.</param>
/// <param name="TargetName">Target name as written in source, for example a base type or a invoked member.</param>
/// <param name="TargetId">Identity of the target when it is already known.</param>
public sealed record CodeRelationship(
    string SourceId,
    CodeRelationshipKind Kind,
    string TargetName,
    string? TargetId = null);
