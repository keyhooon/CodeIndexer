// Dependency injection entry point for the SQLite repository store.

using CodeRepository.Persistence.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace CodeRepository.Persistence.Sqlite;

/// <summary>
/// Registration helpers for <see cref="SqliteRepositoryStore"/>.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers the SQLite repository store as the <see cref="IRepositoryStore"/> of the container.
    /// </summary>
    /// <param name="services">Service collection to configure.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddSqliteRepositoryStore(this IServiceCollection services)
    {
        services.AddOptions<RepositoryStoreOptions>();

        // The store keeps its schema flag and connection string, so one instance serves the whole process.
        services.AddSingleton<IRepositoryStore, SqliteRepositoryStore>();
        return services;
    }
}
