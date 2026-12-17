// Contract for persisting and reloading vector sets.

using CodeVectorize.Domain;

namespace CodeVectorize.Persistence.Abstractions;

/// <summary>
/// Stores vector sets. Implementations own the schema and the transaction boundaries, while callers only decide
/// what to persist and what to read back. This store is the vectorization module's own database; code indexes,
/// repository snapshots and graphs are stored by the modules that own them.
/// </summary>
public interface IVectorStore
{
    /// <summary>
    /// Prepares the store, for example by creating the schema. The call is idempotent, and implementations are
    /// expected to initialize lazily as well so a host that skips this call still works.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task InitializeAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Writes the vectors of one index under the supplied index key, replacing any previously stored vectors for
    /// that key. Implementations must treat the operation as atomic so a partially written set is never readable.
    /// </summary>
    /// <param name="indexId">Key of the index the vectors were produced from.</param>
    /// <param name="result">Vectorization result to persist.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task SaveVectorsAsync(string indexId, VectorizeResult result, CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads the vector set stored for an index.
    /// </summary>
    /// <param name="indexId">Key the vectors were stored under.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The stored vector set, or <see langword="null"/> when the key is unknown.</returns>
    Task<StoredVectorSet?> LoadVectorsAsync(string indexId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists stored vector sets, newest first.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Summaries of stored vector sets.</returns>
    Task<IReadOnlyList<StoredVectorSetSummary>> ListVectorSetsAsync(CancellationToken cancellationToken = default);
}
