using CodeIndexer.Semantic.Domain;
using CodeIndexer.Syntax.Domain;
using CodeRepository.Abstractions;

namespace CodeIndexer.Agent.Abstractions;

/// <summary>
/// Produces the semantic nodes (entities with descriptions) for a syntax index. The nodes are linked back to the
/// syntax entities they describe through <see cref="SemanticEntity.SourceEntityId"/>.
/// </summary>
public interface ISemanticNodeIndexer
{
    /// <summary>Indexes the semantic nodes for the exact repository snapshot described by the syntax index.</summary>
    Task<SemanticIndex> IndexAsync(RepositoryLocation location, CodeIndex syntaxIndex,
        CancellationToken cancellationToken = default);
}
