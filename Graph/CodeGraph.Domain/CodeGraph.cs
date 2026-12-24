// Graph domain model for a complete projection of a code index.

using CodeIndexer.Domain.Abstractions;
using CodeIndexer.Syntax.Domain;

namespace CodeGraph.Domain;

/// <summary>
/// Graph projection of a <see cref="CodeIndex"/>, ready to be loaded into a graph store.
/// The graph module owns this model; the central domain only describes the code that is projected.
/// </summary>
/// <param name="Repository">Repository the projected index was produced from.</param>
/// <param name="Nodes">Nodes derived from the indexed entities.</param>
/// <param name="Edges">Edges derived from the indexed relationships.</param>
/// <param name="CreatedAtUtc">Time the source index was created, in UTC.</param>
/// <param name="SemanticCreatedAtUtc">Creation time of the semantic index used by this graph, if any.</param>
public sealed record CodeGraph(
    RepositoryDescriptor Repository,
    IReadOnlyList<CodeGraphNode> Nodes,
    IReadOnlyList<CodeGraphEdge> Edges,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? SemanticCreatedAtUtc = null);
