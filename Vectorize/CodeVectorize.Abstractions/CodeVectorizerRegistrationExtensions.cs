// Fluent registration entry point for the code vectorizer abstraction.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CodeVectorize.Abstractions;

/// <summary>Registers the code vectorizer abstraction.</summary>
public static class CodeVectorizerRegistrationExtensions
{
    /// <summary>
    /// Registers the vectorization module's shared options and returns a builder whose implementation
    /// extension (for example <c>AddSemantic</c>) registers the concrete vectorizer.
    /// </summary>
    /// <param name="services">Service collection to configure.</param>
    /// <param name="configuration">Configuration holding the <c>CodeVectorize</c> section.</param>
    /// <returns>A builder used to select the concrete vectorizer.</returns>
    public static ICodeVectorizerBuilder AddCodeVectorizer(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        services.Configure<CodeVectorizeOptions>(configuration.GetSection(CodeVectorizeOptions.SectionName));
        return new CodeVectorizerBuilder(services, configuration);
    }
}
