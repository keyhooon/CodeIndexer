// Fluent registration for the agent-driven semantic-node indexer.

using CodeIndexer.Agent.Abstractions;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OllamaSharp;

namespace CodeVectorize.Semantic;

/// <summary>Fluent registration helpers for the agent-driven semantic-node indexer.</summary>
public static class SemanticNodeIndexingBuilderExtensions
{
    /// <summary>
    /// Registers the Ollama chat client and <see cref="AgentSemanticNodeIndexer"/> as the semantic-node indexer of
    /// the container.
    /// </summary>
    /// <param name="builder">Semantic-node builder returned by <c>AddSemanticNodes</c>.</param>
    /// <param name="configuration">Configuration holding the <c>SemanticIndexing</c> section.</param>
    /// <returns>The same builder for chaining.</returns>
    public static ISemanticNodeIndexingBuilder AddAgent(this ISemanticNodeIndexingBuilder builder,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configuration);
        builder.Services.AddSingleton<IChatClient>(provider =>
        {
            var options = provider.GetRequiredService<IOptions<SemanticAgentOptions>>().Value;
            return new OllamaApiClient(new Uri(options.Endpoint), options.Model);
        });
        builder.Services.AddSingleton<ISemanticNodeIndexer, AgentSemanticNodeIndexer>();
        return builder;
    }
}
