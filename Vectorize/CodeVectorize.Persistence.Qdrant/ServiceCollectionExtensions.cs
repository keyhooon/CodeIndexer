// Dependency injection entry point for the Qdrant vector store.

using CodeVectorize.Persistence.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace CodeVectorize.Persistence.Qdrant;

/// <summary>
/// Registration helpers for <see cref="QdrantVectorStore"/>.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers the Qdrant store as the <see cref="IVectorStore"/> of the container.
    /// </summary>
    /// <param name="services">Service collection to configure.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddQdrantVectorStore(this IServiceCollection services)
    {
        services.AddOptions<VectorStoreOptions>();

        // The store owns one Qdrant client and its schema initialization state, so it is shared by the process.
        services.AddSingleton<QdrantVectorStore>();
        services.AddSingleton<IVectorStore>(provider => provider.GetRequiredService<QdrantVectorStore>());
        services.AddSingleton<ISemanticVectorSearch>(provider => provider.GetRequiredService<QdrantVectorStore>());
        return services;
    }
}
