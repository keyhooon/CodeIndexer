using CodeIndexer.Semantic.Domain;

namespace CodeIndexer.Persistence.Abstractions;

/// <summary>Persists semantic indexes independently from syntax indexes.</summary>
public interface ISemanticIndexStore : IIndexStore<SemanticIndex, StoredSemanticIndex, StoredSemanticIndexSummary>
{
}
