// Fluent registration for the agentic semantic-edge block.

using CodeIndexer.Blocks.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace CodeGraph.Blocks;

/// <summary>Registers the agentic semantic-edge block on the block layer builder.</summary>
public static class SemanticEdgeBlocksBuilderExtensions
{
    /// <summary>
    /// Registers <see cref="ISemanticEdgeBlock"/> over the semantic-graph indexer, the optional stores and the
    /// optional semantic vectorizer.
    /// </summary>
    /// <param name="builder">Block layer builder to configure.</param>
    /// <returns>The same builder, for chaining.</returns>
    public static IBlocksBuilder AddSemanticEdges(this IBlocksBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.AddSingleton<ISemanticEdgeBlock, SemanticEdgeBlock>();
        return builder;
    }
}
