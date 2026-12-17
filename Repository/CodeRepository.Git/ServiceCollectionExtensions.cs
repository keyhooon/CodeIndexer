// Dependency injection entry point for the git repository provider.

using CodeRepository.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace CodeRepository.Git;

/// <summary>
/// Registration helpers for <see cref="GitRepositoryProvider"/>.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers the git provider as the <see cref="IRepositoryProvider"/> of the container.
    /// </summary>
    /// <param name="services">Service collection to configure.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddGitRepositoryProvider(this IServiceCollection services)
    {
        services.AddOptions<RepositoryOptions>();

        // The provider is stateless, so a singleton avoids re-resolving options for every indexing run.
        services.AddSingleton<IRepositoryProvider, GitRepositoryProvider>();
        return services;
    }
}
