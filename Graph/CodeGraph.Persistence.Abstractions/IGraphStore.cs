// Contract for persisting and reloading projected graphs.

using CodeGraph.Domain;

namespace CodeGraph.Persistence.Abstractions;

/// <summary>
/// Stores projected graphs. Implementations own the schema and the transaction boundaries, while callers decide
/// what to persist and what to read back. This store is the graph module's own database; code indexes, repository
/// snapshots and vectors are stored by the modules that own them.
/// </summary>
public interface IGraphStore
{
    /// <summary>
    /// Prepares the store, for example by creating the schema. The call is idempotent, and implementations are
    /// expected to initialize lazily as well so a host that skips this call still works.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task InitializeAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Writes the graph under the supplied identifier, replacing any previously stored graph with the same key.
    /// Implementations must treat the operation as atomic so a partially written graph is never readable.
    /// </summary>
    /// <param name="graphId">Identifier to store the graph under, typically the key of the index it was projected from.</param>
    /// <param name="graph">Graph to persist.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task SaveGraphAsync(string graphId, CodeGraph.Domain.CodeGraph graph,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads a stored graph.
    /// </summary>
    /// <param name="graphId">Identifier the graph was stored under.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The stored graph, or <see langword="null"/> when the key is unknown.</returns>
    Task<StoredGraph?> LoadGraphAsync(string graphId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists stored graphs, newest first.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Summaries of stored graphs.</returns>
    Task<IReadOnlyList<StoredGraphSummary>> ListGraphsAsync(CancellationToken cancellationToken = default);
}
