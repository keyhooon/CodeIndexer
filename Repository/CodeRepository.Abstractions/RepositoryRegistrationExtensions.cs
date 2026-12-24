// Fluent registration entry point for the repository module provider.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CodeRepository.Abstractions;

/// <summary>Registers the repository module provider abstraction.</summary>
public static class RepositoryRegistrationExtensions
{
    /// <summary>
    /// Registers the repository module's shared options and returns a builder whose provider extension
    /// (for example <c>AddGit</c>) registers the concrete provider.
    /// </summary>
    /// <param name="services">Service collection to configure.</param>
    /// <param name="configuration">Configuration holding the <c>Repository</c> section.</param>
    /// <returns>A builder used to select the concrete provider.</returns>
    public static IRepositoryBuilder AddRepository(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        services.Configure<RepositoryOptions>(configuration.GetSection(RepositoryOptions.SectionName));
        return new RepositoryBuilder(services, configuration);
    }
}
