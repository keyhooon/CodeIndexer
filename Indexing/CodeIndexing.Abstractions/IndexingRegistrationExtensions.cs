// Fluent registration entry point for the indexing module.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CodeIndexing.Abstractions;

/// <summary>Registers the indexing module abstraction.</summary>
public static class IndexingRegistrationExtensions
{
    /// <summary>
    /// Returns a builder whose analyzer extension (for example <c>AddRoslyn</c>) registers the concrete
    /// indexer and analyzer.
    /// </summary>
    /// <param name="services">Service collection to configure.</param>
    /// <param name="configuration">Application configuration.</param>
    /// <returns>A builder used to select the concrete indexer.</returns>
    public static IIndexingBuilder AddIndexing(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        return new IndexingBuilder(services, configuration);
    }
}
