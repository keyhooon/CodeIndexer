// Fluent registration for the Ollama semantic vectorizer.

using CodeVectorize.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CodeVectorize.Semantic;

/// <summary>Fluent registration helpers for <see cref="OllamaSemanticVectorizer"/>.</summary>
public static class SemanticVectorizerBuilderExtensions
{
    /// <summary>
    /// Registers <see cref="OllamaSemanticVectorizer"/> as the <see cref="ISemanticVectorizer"/> of the container.
    /// </summary>
    /// <param name="builder">Semantic vectorizer builder returned by <c>AddSemanticVectorizer</c>.</param>
    /// <param name="configuration">Configuration holding the <c>CodeVectorize</c> section.</param>
    /// <returns>The same builder for chaining.</returns>
    public static ISemanticVectorizerBuilder AddOllama(this ISemanticVectorizerBuilder builder, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configuration);
        builder.Services.Configure<CodeVectorizeOptions>(configuration.GetSection(CodeVectorizeOptions.SectionName));
        builder.Services.AddSingleton(new HttpClient { Timeout = TimeSpan.FromMinutes(5) });
        builder.Services.AddSingleton<ISemanticVectorizer, OllamaSemanticVectorizer>();
        return builder;
    }
}
