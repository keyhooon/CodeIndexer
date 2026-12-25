// Fluent registration for the deterministic syntax-graph block.

using CodeIndexer.Blocks.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace CodeIndexing.Roslyn.Blocks;

/// <summary>Registers the deterministic syntax-graph block on the block layer builder.</summary>
public static class RoslynGraphBlocksBuilderExtensions
{
    /// <summary>
    /// Registers <see cref="ISyntaxGraphBlock"/> over the Roslyn graph projector and the optional graph store.
    /// </summary>
    /// <param name="builder">Block layer builder to configure.</param>
    /// <returns>The same builder, for chaining.</returns>
    public static IBlocksBuilder AddSyntaxGraph(this IBlocksBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.AddSingleton<ISyntaxGraphBlock, SyntaxGraphBlock>();
        return builder;
    }
}
