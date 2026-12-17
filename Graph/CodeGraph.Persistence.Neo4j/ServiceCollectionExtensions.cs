// Dependency injection entry point for the Neo4j graph store.

using CodeGraph.Persistence.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace CodeGraph.Persistence.Neo4j;

/// <summary>
/// Registration helpers for <see cref="Neo4jGraphStore"/>.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers the Neo4j store as the <see cref="IGraphStore"/> of the container.
    /// </summary>
    /// <param name="services">Service collection to configure.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddNeo4jGraphStore(this IServiceCollection services)
    {
        services.AddOptions<GraphStoreOptions>();

        // The store keeps its initialization flag and driver, so one instance serves the whole process.
        services.AddSingleton<IGraphStore, Neo4jGraphStore>();
        return services;
    }
}
