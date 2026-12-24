// Shared state that flows between blocks in a single run.

using CodeIndexer.Semantic.Domain;
using CodeIndexer.Syntax.Domain;
using CodeRepository.Abstractions;
using CodeRepository.Domain;
using CodeVectorize.Domain;
using GraphModel = CodeGraph.Domain.CodeGraph;

namespace CodeIndexer.Blocks.Abstractions;

/// <summary>
/// Shared state that flows between blocks in a run. Each block reads what it needs and writes its result, mirroring
/// the worker's pipeline context but exposed as part of the block layer so a consumer can chain blocks in order.
/// </summary>
public sealed class BlockContext(RepositoryLocation location)
{
    /// <summary>Repository location the run is indexing.</summary>
    public RepositoryLocation Location { get; } = location;

    /// <summary>Repository snapshot captured by <see cref="IRepositoryBlock"/>, when available.</summary>
    public RepositorySnapshot? Snapshot { get; set; }

    /// <summary>Store key of the captured snapshot, or <see langword="null"/> when nothing was persisted.</summary>
    public string? SnapshotId { get; set; }

    /// <summary>Syntax index produced by <see cref="IIndexingBlock"/>, when available.</summary>
    public CodeIndex? Syntax { get; set; }

    /// <summary>Key the syntax index is addressed by, when available.</summary>
    public string? IndexId { get; set; }

    /// <summary>Semantic index produced by <see cref="IIndexingBlock"/>, when available.</summary>
    public SemanticIndex? Semantic { get; set; }

    /// <summary>Vectors produced by <see cref="IVectorizeBlock"/>, when available.</summary>
    public VectorizeResult? Vectors { get; set; }

    /// <summary>Graph produced by <see cref="IGraphBlock"/>, when available.</summary>
    public GraphModel? Graph { get; set; }
}
