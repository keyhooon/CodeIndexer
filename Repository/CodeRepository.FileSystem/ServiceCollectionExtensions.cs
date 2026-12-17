// Dependency injection entry point for the file system repository provider.

using CodeRepository.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace CodeRepository.FileSystem;

/// <summary>
/// Registration helpers for <see cref="FileSystemRepositoryProvider"/>.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers the file system provider as the <see cref="IRepositoryProvider"/> of the container.
    /// </summary>
    /// <param name="services">Service collection to configure.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddFileSystemRepositoryProvider(this IServiceCollection services)
    {
        services.AddOptions<RepositoryOptions>();

        // The provider is stateless, so a singleton avoids re-resolving options for every indexing run.
        services.AddSingleton<IRepositoryProvider, FileSystemRepositoryProvider>();
        return services;
    }
}
