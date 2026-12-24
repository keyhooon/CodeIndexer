// Fluent registration entry point for the repository module store.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CodeRepository.Persistence.Abstractions;

/// <summary>Registers the repository module store abstraction.</summary>
public static class RepositoryStoreRegistrationExtensions
{
    /// <summary>
    /// Registers the repository module's shared store options and returns a builder whose store extension
    /// (for example <c>AddSqlite</c>) registers the concrete store.
    /// </summary>
    /// <param name="services">Service collection to configure.</param>
    /// <param name="configuration">Configuration holding the <c>Persistence:Repository</c> section.</param>
    /// <returns>A builder used to select the concrete store.</returns>
    public static IRepositoryStoreBuilder AddRepositoryStore(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        services.Configure<RepositoryStoreOptions>(configuration.GetSection(RepositoryStoreOptions.SectionName));
        return new RepositoryStoreBuilder(services, configuration);
    }
}
