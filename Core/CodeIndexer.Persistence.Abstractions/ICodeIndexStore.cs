// Contract for persisting and reloading code indexes.

using CodeIndexer.Domain;

namespace CodeIndexer.Persistence.Abstractions;

/// <summary>
/// Stores code indexes. Implementations own the schema and the transaction boundaries, while callers only decide
/// what to persist and what to read back. Other modules keep their own data in their own stores.
/// </summary>
public interface ICodeIndexStore
{
    /// <summary>
    /// Prepares the store, for example by creating the schema. The call is idempotent, and implementations are
    /// expected to initialize lazily as well so a host that skips this call still works.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task InitializeAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Writes the index, replacing any previously stored snapshot with the same key. Implementations must treat
    /// the operation as atomic so a partially written index is never readable.
    /// </summary>
    /// <param name="index">Index to persist.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The deterministic key the index was stored under.</returns>
    Task<string> SaveIndexAsync(CodeIndex index, CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads a stored index.
    /// </summary>
    /// <param name="indexId">Key returned by <see cref="SaveIndexAsync"/>.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The stored index, or <see langword="null"/> when the key is unknown.</returns>
    Task<StoredCodeIndex?> LoadAsync(string indexId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists stored indexes, newest first, optionally restricted to a repository name.
    /// </summary>
    /// <param name="repositoryName">Repository name filter, or <see langword="null"/> for every repository.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Summaries of stored indexes.</returns>
    Task<IReadOnlyList<StoredCodeIndexSummary>> ListAsync(string? repositoryName = null,
        CancellationToken cancellationToken = default);
}
