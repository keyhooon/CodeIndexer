using CodeIndexer.Domain.Abstractions;

namespace CodeIndexer.Persistence.Abstractions;

/// <summary>Type-safe persistence operations shared by index stores.</summary>
/// <typeparam name="TIndex">The domain index stored by this implementation.</typeparam>
/// <typeparam name="TStored">The materialized stored index type.</typeparam>
/// <typeparam name="TSummary">The index summary type.</typeparam>
public interface IIndexStore<TIndex, TStored, TSummary> where TIndex : ICodeIndex
{
    /// <summary>Prepares the store for use.</summary>
    Task InitializeAsync(CancellationToken cancellationToken = default);

    /// <summary>Saves or replaces the index and returns its key.</summary>
    Task<string> SaveIndexAsync(TIndex index, CancellationToken cancellationToken = default);

    /// <summary>Loads an index by key, or returns null if it is absent.</summary>
    Task<TStored?> LoadAsync(string indexId, CancellationToken cancellationToken = default);

    /// <summary>Lists stored indexes, optionally filtered by repository name.</summary>
    Task<IReadOnlyList<TSummary>> ListAsync(string? repositoryName = null, CancellationToken cancellationToken = default);
}
