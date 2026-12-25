// Fluent registration for the agent-driven semantic-graph indexer.

using CodeIndexer.Agent.Abstractions;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OllamaSharp;

namespace CodeGraph.Semantic;

/// <summary>Fluent registration helpers for the agent-driven semantic-graph indexer.</summary>
public static class SemanticGraphIndexingBuilderExtensions
{
    /// <summary>
    /// Registers the Ollama chat client and <see cref="AgentSemanticGraphIndexer"/> as the semantic-graph indexer of
    /// the container.
    /// </summary>
    /// <param name="builder">Semantic-graph builder returned by <c>AddSemanticEdges</c>.</param>
    /// <param name="configuration">Configuration holding the <c>SemanticIndexing</c> section.</param>
    /// <returns>The same builder for chaining.</returns>
    public static ISemanticGraphIndexingBuilder AddAgent(this ISemanticGraphIndexingBuilder builder,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configuration);
        builder.Services.AddSingleton<IChatClient>(provider =>
        {
            var options = provider.GetRequiredService<IOptions<SemanticAgentOptions>>().Value;
            return new OllamaApiClient(new Uri(options.Endpoint), options.Model);
        });
        builder.Services.AddSingleton<ISemanticGraphIndexer, AgentSemanticGraphIndexer>();
        return builder;
    }
}
