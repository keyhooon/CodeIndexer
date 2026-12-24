// Fluent registration entry point for the vectorization module store.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CodeVectorize.Persistence.Abstractions;

/// <summary>Registers the vectorization module store abstraction.</summary>
public static class VectorStoreRegistrationExtensions
{
    /// <summary>
    /// Registers the vectorization module's shared store options and returns a builder whose store extension
    /// (for example <c>AddQdrant</c>) registers the concrete store.
    /// </summary>
    /// <param name="services">Service collection to configure.</param>
    /// <param name="configuration">Configuration holding the <c>Persistence:Vectorize</c> section.</param>
    /// <returns>A builder used to select the concrete store.</returns>
    public static IVectorStoreBuilder AddVectorize(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        services.Configure<VectorStoreOptions>(configuration.GetSection(VectorStoreOptions.SectionName));
        return new VectorStoreBuilder(services, configuration);
    }
}
