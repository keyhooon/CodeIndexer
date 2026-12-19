namespace CodeIndexer.Semantic.Domain;

/// <summary>A code element or concept described by semantic assertions.</summary>
/// <param name="Id">Opaque identifier unique within this semantic index.</param>
/// <param name="Kind">Broad category of the entity.</param>
/// <param name="Name">Human-readable entity name.</param>
/// <param name="SourceEntityId">Identifier of the originating code entity, if one exists.</param>
/// <param name="Properties">Semantic properties attributed to this entity.</param>
/// <param name="Context">Origin and evidence for the entity itself.</param>
public sealed record SemanticEntity(
    string Id,
    SemanticEntityKind Kind,
    string Name,
    string? SourceEntityId,
    IReadOnlyList<SemanticProperty> Properties,
    SemanticAssertionContext Context);
