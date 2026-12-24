using CodeIndexer.Semantic.Domain;
using CodeIndexer.Syntax.Domain;
using CodeRepository.Abstractions;

namespace CodeIndexing.Abstractions;

/// <summary>Produces inferred semantic assertions from a repository and its syntax index.</summary>
public interface ISemanticCodeIndexer
{
    /// <summary>Indexes the exact repository snapshot described by the syntax index.</summary>
    Task<SemanticIndex> IndexAsync(RepositoryLocation location, CodeIndex syntaxIndex,
        CancellationToken cancellationToken = default);
}
