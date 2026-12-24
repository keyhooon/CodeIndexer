// Fluent builder returned by the semantic indexing module registration entry point.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CodeIndexing.Abstractions;

/// <summary>
/// Fluent builder returned by <see cref="SemanticIndexingRegistrationExtensions.AddSemanticIndexing"/>.
/// Implementation extensions such as <c>AddAgent</c> register the concrete semantic indexer on it.
/// </summary>
public interface ISemanticIndexingBuilder
{
    /// <summary>Service collection being configured.</summary>
    IServiceCollection Services { get; }

    /// <summary>Configuration the module was registered with.</summary>
    IConfiguration Configuration { get; }
}

internal sealed class SemanticIndexingBuilder(IServiceCollection services, IConfiguration configuration) : ISemanticIndexingBuilder
{
    public IServiceCollection Services { get; } = services;
    public IConfiguration Configuration { get; } = configuration;
}
