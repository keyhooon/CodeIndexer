using CodeIndexer.Semantic.Domain;
using CodeVectorize.Domain;

namespace CodeVectorize.Abstractions;

/// <summary>Embeds semantic entities, groups, and queries using one model.</summary>
public interface ISemanticVectorizer
{
    /// <summary>Creates vectors for semantic entities and groups.</summary>
    Task<VectorizeResult> VectorizeAsync(SemanticIndex index, CancellationToken cancellationToken = default);

    /// <summary>Embeds a query using the same model as the indexed documents.</summary>
    Task<IReadOnlyList<float>> EmbedQueryAsync(string query, CancellationToken cancellationToken = default);
}
