// Result shapes returned by the module block facades.

using CodeIndexer.Syntax.Domain;
using CodeRepository.Domain;
using CodeVectorize.Domain;
using GraphModel = CodeGraph.Domain.CodeGraph;

namespace CodeIndexer.Blocks.Abstractions;

/// <summary>
/// A repository snapshot captured by <see cref="IRepositoryBlock"/>, together with the key it was stored under
/// when the repository store is registered.
/// </summary>
/// <param name="Snapshot">Captured repository snapshot.</param>
/// <param name="SnapshotId">Store key of the snapshot, or <see langword="null"/> when nothing was persisted.</param>
public sealed record RepositoryCapture(RepositorySnapshot Snapshot, string? SnapshotId);

/// <summary>
/// A code index produced by <see cref="IIndexingBlock"/>, together with the key the other modules join it on.
/// </summary>
/// <param name="Index">Produced code index.</param>
/// <param name="IndexId">Key of the index, either returned by the core store or derived deterministically.</param>
public sealed record IndexedCode(CodeIndex Index, string IndexId);

/// <summary>
/// A graph projected by <see cref="IGraphBlock"/>, together with the key it is stored under.
/// </summary>
/// <param name="Graph">Projected graph.</param>
/// <param name="GraphId">Key of the index the graph was projected from.</param>
public sealed record ProjectedGraph(GraphModel Graph, string GraphId);

/// <summary>
/// Vectors produced by <see cref="IVectorizeBlock"/>, together with the key they are stored under.
/// </summary>
/// <param name="Result">Produced vectorization result.</param>
/// <param name="VectorSetId">Key of the vector set, derived from the index key.</param>
public sealed record VectorizedSemantic(VectorizeResult Result, string VectorSetId);
