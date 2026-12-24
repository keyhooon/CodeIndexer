// Fluent registration entry point for the semantic indexing module.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CodeIndexing.Abstractions;

/// <summary>Registers the semantic indexing module abstraction.</summary>
public static class SemanticIndexingRegistrationExtensions
{
    /// <summary>
    /// Returns a builder whose implementation extension (for example <c>AddAgent</c>) registers the concrete
    /// semantic indexer.
    /// </summary>
    /// <param name="services">Service collection to configure.</param>
    /// <param name="configuration">Application configuration.</param>
    /// <returns>A builder used to select the concrete semantic indexer.</returns>
    public static ISemanticIndexingBuilder AddSemanticIndexing(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        return new SemanticIndexingBuilder(services, configuration);
    }
}
