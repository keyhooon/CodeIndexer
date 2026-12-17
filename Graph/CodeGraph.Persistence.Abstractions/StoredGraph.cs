// Full materialized content of a stored graph.

namespace CodeGraph.Persistence.Abstractions;

/// <summary>
/// Graph read back from the graph store together with the moment it was written. The identifier is the key of the
/// index the graph was projected from, which is what a caller uses to join the graph back to its index.
/// </summary>
/// <param name="Id">Identifier of the index the graph was projected from.</param>
/// <param name="Graph">Reconstructed graph.</param>
/// <param name="StoredAtUtc">Time the graph was written to the store, in UTC, or last refreshed.</param>
public sealed record StoredGraph(string Id, CodeGraph.Domain.CodeGraph Graph, DateTimeOffset StoredAtUtc);
