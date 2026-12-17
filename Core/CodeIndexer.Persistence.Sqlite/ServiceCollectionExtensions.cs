// Dependency injection entry point for the SQLite code index store.

using CodeIndexer.Persistence.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace CodeIndexer.Persistence.Sqlite;

/// <summary>
/// Registration helpers for <see cref="SqliteCodeIndexStore"/>.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers the SQLite store as the <see cref="ICodeIndexStore"/> of the container.
    /// </summary>
    /// <param name="services">Service collection to configure.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddSqliteCodeIndexStore(this IServiceCollection services)
    {
        services.AddOptions<CodeIndexStoreOptions>();

        // The store keeps its schema flag and connection factory, so one instance serves the whole process.
        services.AddSingleton<ICodeIndexStore, SqliteCodeIndexStore>();
        return services;
    }
}
