namespace CodeIndexer.Semantic.Domain;

/// <summary>Domain in which a semantic group member is identified.</summary>
public enum SemanticGroupMemberDomain
{
    /// <summary>A semantic entity in the same semantic index.</summary>
    Semantic,
    /// <summary>A syntax entity in the referenced source index.</summary>
    Syntax
}
