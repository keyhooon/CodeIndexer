// Lightweight description of a stored graph.

namespace CodeGraph.Persistence.Abstractions;

/// <summary>
/// Summary of a stored graph, returned by listing without materializing nodes and edges. It is what a host needs
/// to report which graphs exist and how connected they are.
/// </summary>
/// <param name="Id">Identifier of the index the graph was projected from.</param>
/// <param name="StoredAtUtc">Time the graph was written to the store, in UTC, or last refreshed.</param>
/// <param name="NodeCount">Number of nodes in the graph.</param>
/// <param name="EdgeCount">Number of edges in the graph.</param>
/// <param name="ResolvedEdgeCount">Number of edges whose target was resolved to a node.</param>
public sealed record StoredGraphSummary(
    string Id,
    DateTimeOffset StoredAtUtc,
    int NodeCount,
    int EdgeCount,
    int ResolvedEdgeCount);
