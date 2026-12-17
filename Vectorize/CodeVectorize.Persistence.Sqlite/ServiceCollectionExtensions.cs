// Dependency injection entry point for the SQLite vector store.

using CodeVectorize.Persistence.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace CodeVectorize.Persistence.Sqlite;

/// <summary>
/// Registration helpers for <see cref="SqliteVectorStore"/>.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers the SQLite vector store as the <see cref="IVectorStore"/> of the container.
    /// </summary>
    /// <param name="services">Service collection to configure.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddSqliteVectorStore(this IServiceCollection services)
    {
        services.AddOptions<VectorStoreOptions>();

        // The store keeps its schema flag and connection string, so one instance serves the whole process.
        services.AddSingleton<IVectorStore, SqliteVectorStore>();
        return services;
    }
}
