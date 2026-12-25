// Fluent builder returned by the semantic-node indexing registration entry point.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CodeIndexer.Agent.Abstractions;

/// <summary>
/// Fluent builder returned by <see cref="SemanticNodeIndexingRegistrationExtensions.AddSemanticNodes"/>. An
/// implementation extension such as <c>AddAgent</c> registers the concrete semantic-node indexer on it.
/// </summary>
public interface ISemanticNodeIndexingBuilder
{
    /// <summary>Service collection being configured.</summary>
    IServiceCollection Services { get; }

    /// <summary>Configuration the indexer was registered with.</summary>
    IConfiguration Configuration { get; }
}

internal sealed class SemanticNodeIndexingBuilder(IServiceCollection services, IConfiguration configuration)
    : ISemanticNodeIndexingBuilder
{
    public IServiceCollection Services { get; } = services;
    public IConfiguration Configuration { get; } = configuration;
}

/// <summary>Registers the semantic-node indexing abstraction.</summary>
public static class SemanticNodeIndexingRegistrationExtensions
{
    /// <summary>
    /// Binds the shared <see cref="SemanticAgentOptions"/> and returns a builder whose implementation extension
    /// (for example <c>AddAgent</c>) registers the concrete <see cref="ISemanticNodeIndexer"/>.
    /// </summary>
    /// <param name="services">Service collection to configure.</param>
    /// <param name="configuration">Configuration holding the <c>SemanticIndexing</c> section.</param>
    /// <returns>A builder used to select the concrete semantic-node indexer.</returns>
    public static ISemanticNodeIndexingBuilder AddSemanticNodes(this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        services.Configure<SemanticAgentOptions>(configuration.GetSection(SemanticAgentOptions.SectionName));
        return new SemanticNodeIndexingBuilder(services, configuration);
    }
}
