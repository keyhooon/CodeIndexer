// Fluent builder returned by the semantic-graph indexing registration entry point.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CodeIndexer.Agent.Abstractions;

/// <summary>
/// Fluent builder returned by <see cref="SemanticGraphIndexingRegistrationExtensions.AddSemanticEdges"/>. An
/// implementation extension such as <c>AddAgent</c> registers the concrete semantic-graph indexer on it.
/// </summary>
public interface ISemanticGraphIndexingBuilder
{
    /// <summary>Service collection being configured.</summary>
    IServiceCollection Services { get; }

    /// <summary>Configuration the indexer was registered with.</summary>
    IConfiguration Configuration { get; }
}

internal sealed class SemanticGraphIndexingBuilder(IServiceCollection services, IConfiguration configuration)
    : ISemanticGraphIndexingBuilder
{
    public IServiceCollection Services { get; } = services;
    public IConfiguration Configuration { get; } = configuration;
}

/// <summary>Registers the semantic-graph indexing abstraction.</summary>
public static class SemanticGraphIndexingRegistrationExtensions
{
    /// <summary>
    /// Binds the shared <see cref="SemanticAgentOptions"/> and returns a builder whose implementation extension
    /// (for example <c>AddAgent</c>) registers the concrete <see cref="ISemanticGraphIndexer"/>.
    /// </summary>
    /// <param name="services">Service collection to configure.</param>
    /// <param name="configuration">Configuration holding the <c>SemanticIndexing</c> section.</param>
    /// <returns>A builder used to select the concrete semantic-graph indexer.</returns>
    public static ISemanticGraphIndexingBuilder AddSemanticEdges(this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        services.Configure<SemanticAgentOptions>(configuration.GetSection(SemanticAgentOptions.SectionName));
        return new SemanticGraphIndexingBuilder(services, configuration);
    }
}
