// Fluent registration entry point for the graph module store.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CodeGraph.Persistence.Abstractions;

/// <summary>Registers the graph module store abstraction.</summary>
public static class GraphStoreRegistrationExtensions
{
    /// <summary>
    /// Registers the graph module's shared store options and returns a builder whose store extension
    /// (for example <c>AddSqlite</c>) registers the concrete store.
    /// </summary>
    /// <param name="services">Service collection to configure.</param>
    /// <param name="configuration">Configuration holding the <c>Persistence:Graph</c> section.</param>
    /// <returns>A builder used to select the concrete store.</returns>
    public static IGraphStoreBuilder AddGraph(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        services.Configure<GraphStoreOptions>(configuration.GetSection(GraphStoreOptions.SectionName));
        return new GraphStoreBuilder(services, configuration);
    }
}
