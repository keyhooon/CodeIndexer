namespace CodeIndexer.Semantic.Domain;

/// <summary>Identifies the producer of a semantic assertion.</summary>
/// <param name="Kind">Kind of producer.</param>
/// <param name="Producer">Producer identifier, such as an analyzer or model name.</param>
/// <param name="Version">Producer or model version, when known.</param>
public sealed record SemanticProvenance(SemanticProvenanceKind Kind, string Producer, string? Version = null);
