// Dependency injection entry point for the MongoDB code index store.

using CodeIndexer.Persistence.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace CodeIndexer.Persistence.Mongo;

/// <summary>
/// Registration helpers for <see cref="MongoCodeIndexStore"/>.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers the MongoDB store as the <see cref="ICodeIndexStore"/> of the container.
    /// </summary>
    /// <param name="services">Service collection to configure.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddMongoCodeIndexStore(this IServiceCollection services)
    {
        services.AddOptions<CodeIndexStoreOptions>();

        // The store keeps its initialization flag and index handles, so one instance serves the whole process.
        services.AddSingleton<ICodeIndexStore, MongoCodeIndexStore>();
        return services;
    }
}
