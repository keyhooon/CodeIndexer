// Fluent builder returned by the semantic vectorizer registration entry point.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CodeVectorize.Abstractions;

/// <summary>
/// Fluent builder returned by <see cref="SemanticVectorizerRegistrationExtensions.AddSemanticVectorizer"/>.
/// Implementation extensions such as <c>AddOllama</c> register the concrete semantic vectorizer on it.
/// </summary>
public interface ISemanticVectorizerBuilder
{
    /// <summary>Service collection being configured.</summary>
    IServiceCollection Services { get; }

    /// <summary>Configuration the module was registered with.</summary>
    IConfiguration Configuration { get; }
}

internal sealed class SemanticVectorizerBuilder(IServiceCollection services, IConfiguration configuration) : ISemanticVectorizerBuilder
{
    public IServiceCollection Services { get; } = services;
    public IConfiguration Configuration { get; } = configuration;
}
