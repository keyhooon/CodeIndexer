namespace CodeIndexer.Semantic.Domain;

/// <summary>Provenance, evidence and optional confidence for a semantic assertion.</summary>
/// <param name="Provenance">The assertion's producer.</param>
/// <param name="Evidence">Evidence supplied by the producer; an empty list means no evidence was supplied.</param>
/// <param name="Confidence">Optional producer-defined confidence from zero through one; null means not reported.</param>
/// <remarks>Confidence values are producer-specific and should not be assumed comparable across producers.</remarks>
public sealed record SemanticAssertionContext(
    SemanticProvenance Provenance,
    IReadOnlyList<SemanticEvidence> Evidence,
    double? Confidence = null);
