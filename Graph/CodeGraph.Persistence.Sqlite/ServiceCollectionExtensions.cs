// Dependency injection entry point for the SQLite graph store.

using CodeGraph.Persistence.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace CodeGraph.Persistence.Sqlite;

/// <summary>
/// Registration helpers for <see cref="SqliteGraphStore"/>.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers the SQLite graph store as the <see cref="IGraphStore"/> of the container.
    /// </summary>
    /// <param name="services">Service collection to configure.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddSqliteGraphStore(this IServiceCollection services)
    {
        services.AddOptions<GraphStoreOptions>();

        // The store keeps its schema flag and connection string, so one instance serves the whole process.
        services.AddSingleton<IGraphStore, SqliteGraphStore>();
        return services;
    }
}
