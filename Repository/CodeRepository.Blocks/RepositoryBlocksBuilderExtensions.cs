// Fluent registration for the repository module block.

using CodeIndexer.Blocks.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace CodeRepository.Blocks;

/// <summary>Registers the repository module block on the block layer builder.</summary>
public static class RepositoryBlocksBuilderExtensions
{
    /// <summary>
    /// Registers <see cref="IRepositoryBlock"/> over the repository provider registered by the repository module.
    /// </summary>
    /// <param name="builder">Block layer builder to configure.</param>
    /// <returns>The same builder, for chaining.</returns>
    public static IBlocksBuilder AddRepository(this IBlocksBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.AddSingleton<IRepositoryBlock, RepositoryBlock>();
        return builder;
    }
}
