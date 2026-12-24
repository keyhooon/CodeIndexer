// Fluent registration entry point for the semantic vectorizer abstraction.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CodeVectorize.Abstractions;

/// <summary>Registers the semantic vectorizer abstraction.</summary>
public static class SemanticVectorizerRegistrationExtensions
{
    /// <summary>
    /// Registers the vectorization module's shared options and returns a builder whose implementation
    /// extension (for example <c>AddOllama</c>) registers the concrete semantic vectorizer.
    /// </summary>
    /// <param name="services">Service collection to configure.</param>
    /// <param name="configuration">Configuration holding the <c>CodeVectorize</c> section.</param>
    /// <returns>A builder used to select the concrete semantic vectorizer.</returns>
    public static ISemanticVectorizerBuilder AddSemanticVectorizer(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        services.Configure<CodeVectorizeOptions>(configuration.GetSection(CodeVectorizeOptions.SectionName));
        return new SemanticVectorizerBuilder(services, configuration);
    }
}
