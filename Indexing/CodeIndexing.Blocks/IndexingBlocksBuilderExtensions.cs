// Fluent registration for the indexing module block.

using CodeIndexer.Blocks.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace CodeIndexing.Blocks;

/// <summary>Registers the indexing module block on the block layer builder.</summary>
public static class IndexingBlocksBuilderExtensions
{
    /// <summary>
    /// Registers <see cref="IIndexingBlock"/> over the code indexer registered by the indexing module.
    /// </summary>
    /// <param name="builder">Block layer builder to configure.</param>
    /// <returns>The same builder, for chaining.</returns>
    public static IBlocksBuilder AddIndexing(this IBlocksBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.AddSingleton<IIndexingBlock, IndexingBlock>();
        return builder;
    }
}
