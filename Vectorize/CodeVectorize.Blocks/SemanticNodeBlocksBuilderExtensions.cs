// Fluent registration for the agentic semantic-node block.

using CodeIndexer.Blocks.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace CodeVectorize.Blocks;

/// <summary>Registers the agentic semantic-node block on the block layer builder.</summary>
public static class SemanticNodeBlocksBuilderExtensions
{
    /// <summary>
    /// Registers <see cref="ISemanticNodeBlock"/> over the semantic-node indexer, the optional semantic vectorizer
    /// and the optional stores.
    /// </summary>
    /// <param name="builder">Block layer builder to configure.</param>
    /// <returns>The same builder, for chaining.</returns>
    public static IBlocksBuilder AddSemanticNodes(this IBlocksBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.AddSingleton<ISemanticNodeBlock, SemanticNodeBlock>();
        return builder;
    }
}
