namespace CodeIndexer.Semantic.Domain;

/// <summary>Broad categories of semantic entities.</summary>
public enum SemanticEntityKind
{
    /// <summary>The entity category was not supplied.</summary>
    Unknown,
    /// <summary>An entity associated with a source code declaration or symbol.</summary>
    CodeElement,
    /// <summary>A concept inferred or identified from the source.</summary>
    Concept,
    /// <summary>A responsibility attributed to code or a concept.</summary>
    Responsibility,
    /// <summary>A rule expressed by or inferred from code.</summary>
    BusinessRule,
    /// <summary>A sequence or process expressed by or inferred from code.</summary>
    Workflow,
    /// <summary>An entity outside the other broad categories.</summary>
    Other
}
