// Fluent registration for the vectorization module block.

using CodeIndexer.Blocks.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace CodeVectorize.Blocks;

/// <summary>Registers the vectorization module block on the block layer builder.</summary>
public static class VectorizeBlocksBuilderExtensions
{
    /// <summary>
    /// Registers <see cref="IVectorizeBlock"/> over the semantic vectorizer and the optional vector store.
    /// </summary>
    /// <param name="builder">Block layer builder to configure.</param>
    /// <returns>The same builder, for chaining.</returns>
    public static IBlocksBuilder AddVectorize(this IBlocksBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.AddSingleton<IVectorizeBlock, VectorizeBlock>();
        return builder;
    }
}
