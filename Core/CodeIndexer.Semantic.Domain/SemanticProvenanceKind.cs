namespace CodeIndexer.Semantic.Domain;

/// <summary>Identifies the kind of producer behind a semantic assertion.</summary>
public enum SemanticProvenanceKind
{
    /// <summary>The producer kind was not supplied.</summary>
    Unknown,
    /// <summary>A rule or heuristic produced the assertion.</summary>
    Heuristic,
    /// <summary>A statistical or generative model produced the assertion.</summary>
    Model,
    /// <summary>A person supplied the assertion.</summary>
    Manual,
    /// <summary>A producer not represented by another kind supplied the assertion.</summary>
    Other
}
