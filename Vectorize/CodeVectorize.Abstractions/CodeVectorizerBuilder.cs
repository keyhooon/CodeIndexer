// Fluent builder returned by the code vectorizer registration entry point.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CodeVectorize.Abstractions;

/// <summary>
/// Fluent builder returned by <see cref="CodeVectorizerRegistrationExtensions.AddCodeVectorizer"/>.
/// Vectorizer extensions such as <c>AddSemantic</c> register the concrete implementation on it.
/// </summary>
public interface ICodeVectorizerBuilder
{
    /// <summary>Service collection being configured.</summary>
    IServiceCollection Services { get; }

    /// <summary>Configuration the module was registered with.</summary>
    IConfiguration Configuration { get; }
}

internal sealed class CodeVectorizerBuilder(IServiceCollection services, IConfiguration configuration) : ICodeVectorizerBuilder
{
    public IServiceCollection Services { get; } = services;
    public IConfiguration Configuration { get; } = configuration;
}
