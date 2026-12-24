// Fluent registration entry point for the core module store.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CodeIndexer.Persistence.Abstractions;

/// <summary>Registers the core module store abstraction.</summary>
public static class CodeIndexStoreRegistrationExtensions
{
    /// <summary>
    /// Registers the core module's shared store options and returns a builder whose store extension
    /// (for example <c>AddMongo</c>) registers the concrete store.
    /// </summary>
    /// <param name="services">Service collection to configure.</param>
    /// <param name="configuration">Configuration holding the <c>Persistence:CodeIndex</c> section.</param>
    /// <returns>A builder used to select the concrete store.</returns>
    public static ICodeIndexStoreBuilder AddCodeIndexStore(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        services.Configure<CodeIndexStoreOptions>(configuration.GetSection(CodeIndexStoreOptions.SectionName));
        return new CodeIndexStoreBuilder(services, configuration);
    }
}
