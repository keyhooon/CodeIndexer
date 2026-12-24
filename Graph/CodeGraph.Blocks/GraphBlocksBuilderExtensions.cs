// Fluent registration for the graph module block.

using CodeIndexer.Blocks.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace CodeGraph.Blocks;

/// <summary>Registers the graph module block on the block layer builder.</summary>
public static class GraphBlocksBuilderExtensions
{
    /// <summary>
    /// Registers <see cref="IGraphBlock"/> over the graph projector and the optional graph store.
    /// </summary>
    /// <param name="builder">Block layer builder to configure.</param>
    /// <returns>The same builder, for chaining.</returns>
    public static IBlocksBuilder AddGraph(this IBlocksBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.AddSingleton<IGraphBlock, GraphBlock>();
        return builder;
    }
}
