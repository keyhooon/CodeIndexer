namespace CodeIndexer.Semantic.Domain;

/// <summary>A semantic assertion relating entities or an entity to an unresolved target.</summary>
/// <param name="SourceId">Identifier of the source semantic entity in this index.</param>
/// <param name="Kind">Producer-defined relationship kind, such as validates, depends-on or implements.</param>
/// <param name="TargetName">Human-readable target, retained even when the target cannot be resolved.</param>
/// <param name="TargetId">Identifier of the target semantic entity in this index, or null when unresolved.</param>
/// <param name="Context">Origin, evidence and optional confidence of the relationship.</param>
public sealed record SemanticRelationship(
    string SourceId,
    string Kind,
    string TargetName,
    string? TargetId,
    SemanticAssertionContext Context);
