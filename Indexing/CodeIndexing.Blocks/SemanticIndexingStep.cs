// Block step that produces the semantic index for the context's syntax index.

using CodeIndexer.Blocks.Abstractions;

namespace CodeIndexing.Blocks;

/// <summary>
/// Runs the semantic indexing pass of <see cref="IIndexingBlock"/> against a <see cref="BlockContext"/>. The step
/// reads <see cref="BlockContext.Syntax"/> and <see cref="BlockContext.IndexId"/> and writes the result back to
/// <see cref="BlockContext.Semantic"/>.
/// </summary>
/// <param name="block">Indexing block that produces the semantic index.</param>
public sealed class SemanticIndexingStep(IIndexingBlock block) : IBlockStep
{
    /// <inheritdoc />
    public string Name => "semantic-indexing";

    /// <inheritdoc />
    public async Task<BlockContext> ExecuteAsync(BlockContext context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.Syntax is null || context.IndexId is null)
            return context;
        context.Semantic = await block.IndexSemanticAsync(context.Location, context.Syntax, context.IndexId,
            cancellationToken).ConfigureAwait(false);
        return context;
    }
}

/// <summary>Adds the semantic indexing step to a <see cref="BlockPipeline"/>.</summary>
public static class BlockPipelineIndexingExtensions
{
    /// <summary>
    /// Appends the semantic indexing pass of <paramref name="block"/> to the pipeline, so the following graph step
    /// projects the combined syntax and semantic graph.
    /// </summary>
    /// <param name="pipeline">Pipeline to configure.</param>
    /// <param name="block">Indexing block that produces the semantic index.</param>
    /// <returns>The same pipeline, for chaining.</returns>
    public static BlockPipeline AddSemanticIndexing(this BlockPipeline pipeline, IIndexingBlock block)
    {
        ArgumentNullException.ThrowIfNull(pipeline);
        ArgumentNullException.ThrowIfNull(block);
        return pipeline.Add(new SemanticIndexingStep(block));
    }
}
