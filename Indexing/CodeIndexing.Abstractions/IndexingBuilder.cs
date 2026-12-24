// Fluent builder returned by the indexing module registration entry point.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CodeIndexing.Abstractions;

/// <summary>
/// Fluent builder returned by <see cref="IndexingRegistrationExtensions.AddIndexing"/>. Analyzer extensions
/// such as <c>AddRoslyn</c> register the concrete indexer on it.
/// </summary>
public interface IIndexingBuilder
{
    /// <summary>Service collection being configured.</summary>
    IServiceCollection Services { get; }

    /// <summary>Configuration the module was registered with.</summary>
    IConfiguration Configuration { get; }
}

internal sealed class IndexingBuilder(IServiceCollection services, IConfiguration configuration) : IIndexingBuilder
{
    public IServiceCollection Services { get; } = services;
    public IConfiguration Configuration { get; } = configuration;
}
