// Contract for persisting and reloading code indexes.

using CodeIndexer.Syntax.Domain;

namespace CodeIndexer.Persistence.Abstractions;

/// <summary>
/// Stores code indexes. Implementations own the schema and the transaction boundaries, while callers only decide
/// what to persist and what to read back. Other modules keep their own data in their own stores.
/// </summary>
public interface ICodeIndexStore : IIndexStore<CodeIndex, StoredCodeIndex, StoredCodeIndexSummary>
{
}
