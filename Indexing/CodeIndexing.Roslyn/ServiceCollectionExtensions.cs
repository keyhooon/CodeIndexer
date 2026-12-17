// Dependency injection entry point for the Roslyn indexing pipeline.

using CodeAnalysis;
using CodeIndexing.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace CodeIndexing.Roslyn;

/// <summary>
/// Registration helpers for the Roslyn analyzer and the indexer that composes it.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="RoslynCodeAnalyzer"/> and <see cref="RoslynCodeIndexer"/>.
    /// A repository provider must be registered separately, which keeps the composition explicit in the host.
    /// </summary>
    /// <param name="services">Service collection to configure.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddRoslynCodeIndexing(this IServiceCollection services)
    {
        // The analyzer has no state beyond the current file, and the indexer only depends on injected services,
        // so singletons are sufficient and avoid allocating per request.
        services.AddSingleton<ICodeAnalyzer, RoslynCodeAnalyzer>();
        services.AddSingleton<ICodeIndexer, RoslynCodeIndexer>();
        return services;
    }
}
