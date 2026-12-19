namespace CodeIndexer.Semantic.Domain;

/// <summary>A named semantic concept that groups related code and semantic entities.</summary>
/// <param name="Id">Opaque identifier unique among groups in this index.</param>
/// <param name="Name">Human-readable group name.</param>
/// <param name="Description">Optional description of the group's meaning.</param>
/// <param name="Context">Origin, evidence and confidence for the group.</param>
public sealed record SemanticGroup(string Id, string Name, string? Description, SemanticAssertionContext Context);
