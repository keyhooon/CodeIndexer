// Fluent registration for the agent-driven semantic indexer.

using CodeIndexing.Abstractions;
using CodeIndexer.Agent.Abstractions;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OllamaSharp;

namespace CodeIndexing.Agent;

/// <summary>Fluent registration helpers for the agent-driven semantic indexer.</summary>
public static class SemanticIndexingBuilderExtensions
{
    /// <summary>
    /// Registers the Ollama chat client, the agent semantic indexer and the group refiner as the semantic
    /// indexing implementation of the container.
    /// </summary>
    /// <param name="builder">Semantic indexing builder returned by <c>AddSemanticIndexing</c>.</param>
    /// <param name="configuration">Configuration holding the <c>SemanticIndexing</c> section.</param>
    /// <returns>The same builder for chaining.</returns>
    public static ISemanticIndexingBuilder AddAgent(this ISemanticIndexingBuilder builder, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configuration);
        builder.Services.Configure<SemanticAgentOptions>(configuration.GetSection(SemanticAgentOptions.SectionName));
        builder.Services.AddSingleton<IChatClient>(provider =>
        {
            var options = provider.GetRequiredService<IOptions<SemanticAgentOptions>>().Value;
            return new OllamaApiClient(new Uri(options.Endpoint), options.Model);
        });
        builder.Services.AddSingleton<ISemanticCodeIndexer, AgentSemanticCodeIndexer>();
        builder.Services.AddSingleton<ISemanticGroupRefiner, SemanticGroupRefiner>();
        return builder;
    }
}
