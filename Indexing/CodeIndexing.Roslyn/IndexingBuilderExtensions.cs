// Fluent registration for the Roslyn analyzer and indexer.

using CodeIndexing.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CodeIndexing.Roslyn;

/// <summary>Fluent registration helpers for the Roslyn analyzer and indexer.</summary>
public static class IndexingBuilderExtensions
{
    /// <summary>
    /// Registers <see cref="CodeAnalysis.RoslynCodeAnalyzer"/> and <see cref="RoslynCodeIndexer"/> as the indexing
    /// implementation of the container.
    /// </summary>
    /// <param name="builder">Indexing builder returned by <c>AddIndexing</c>.</param>
    /// <param name="configuration">Application configuration.</param>
    /// <returns>The same builder for chaining.</returns>
    public static IIndexingBuilder AddRoslyn(this IIndexingBuilder builder, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configuration);
        builder.Services.AddRoslynCodeIndexing();
        return builder;
    }
}
