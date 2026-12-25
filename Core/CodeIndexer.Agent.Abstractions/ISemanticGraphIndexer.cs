using CodeIndexer.Semantic.Domain;
using CodeIndexer.Syntax.Domain;

namespace CodeIndexer.Agent.Abstractions;

/// <summary>
/// Enriches a semantic index with inferred semantic edges: relationships between semantic nodes and the groups that
/// connect them. The semantic nodes are expected to already exist in the supplied index.
/// </summary>
public interface ISemanticGraphIndexer
{
    /// <summary>Returns the semantic index with its relationships, groups and group memberships completed.</summary>
    Task<SemanticIndex> IndexAsync(CodeIndex syntaxIndex, SemanticIndex semanticIndex,
        CancellationToken cancellationToken = default);
}
